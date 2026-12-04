[CmdletBinding()]
param(
    [string] $RegistryName = $env:REGISTRY_NAME,
    [string] $ImageTag = $env:IMAGE_TAG,
    [string] $ResourceGroup = $env:RESOURCE_GROUP_NAME,
    [string] $JobName = 'caj-myvedicstar-migrate-prod',
    [string] $SubscriptionId = $env:AZURE_SUBSCRIPTION_ID,
    [string] $JobResourceId = $env:MIGRATION_JOB_RESOURCE_ID
)
. "$PSScriptRoot/_common.ps1"

function Get-MigrationJobLogTail {
    # Retrieves the job execution's own logs and prints a bounded tail into the step output.
    # Never throws and never changes the caller's verdict: a log we cannot fetch is reported as unavailable
    # rather than replacing the real failure with a diagnostics error.
    param([string] $SubscriptionId, [string] $ResourceGroup, [string] $JobName, [string] $Execution)

    $container = $env:MIGRATION_JOB_CONTAINER
    if (-not $container) { $container = 'migrator' }
    $tailLines = 100

    Write-Host ''
    Write-Host "---- Migration job log: $Execution (last $tailLines lines) ----"
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $logs = & az containerapp job logs show --subscription $SubscriptionId --name $JobName `
            --resource-group $ResourceGroup --execution $Execution --container $container `
            --tail $tailLines --format text 2>&1
        $logExit = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }

    if ($logExit -eq 0 -and $logs) {
        $logs | ForEach-Object { Write-Host $_ }
        Write-Host '---- end of migration job log ----'
        Write-Host ''
        return
    }

    # Api#214 follow-on: the az error was captured by 2>&1 but only printed on the success path, so a
    # failed fetch reported 'unavailable' and discarded its own reason - the same defect as the discarded
    # EF error, one layer down. Print what the CLI actually said, before anything else.
    Write-Host "Could not read logs for container '$container' (exit $logExit). The Azure CLI said:"
    if ($logs) {
        $logs | ForEach-Object { Write-Host "    $_" }
    }
    else {
        Write-Host '    (no output was captured from the CLI)'
    }

    # The container name belongs to the job template, not to this script, so a wrong guess is possible.
    # Say what the job actually declares. The extension notice ('WARNING: The behavior of this command has
    # been altered by the following extension: containerapp') is prepended to stdout and was being joined
    # with the names, so the list read 'WARNING: ..., migrator' - accurate names, unreadable line. Filter
    # the notice rather than accept a diagnostic that needs decoding.
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        # Api#214: this read is WIDENED, not added. 'job show' is the same call whose container-name answer is
        # printed below, so asking for the template env and the identity costs no permission the step did not
        # already use. That makes the missing-env question answerable from the failure path itself, on every
        # future deploy, instead of needing a one-off investigation from a host with az.
        # Capture ONLY the returned value. Assigning the result of a module function does not always stop the
        # function's own Write-Output from also reaching the pipeline, so the raw JSON - which contains env
        # VALUES, including Key Vault references - could be echoed into the CI log. That is the exact leak the
        # canary test exists for. Pipe through Out-String into a variable and discard the pipeline output.
        $declared = (& az containerapp job show --subscription $SubscriptionId --name $JobName `
            --resource-group $ResourceGroup --output json 2>&1 | Out-String)
        $declaredExit = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }
    # $declared arrives as tsv: possibly ONE string containing every line, not one object per line. Wrapping
    # it in @() therefore yields a single item, and a per-item '^WARNING:' filter then discards the whole
    # block - names included. That is exactly what happened in the first production run of this diagnostic
    # ('WARNING: ..., containerapp' then 'migrator' were one string). Split on newlines first, then filter.
    # The read is now json, which may still carry the extension notice on stderr. Strip any leading WARNING
    # lines before parsing - the same class of bug that produced 'WARNING: ... containerapp, migrator'.
    Write-Host ('TRACE-DECLARED-LEN>>>' + ("$declared").Length + '<<<')
    $declaredText = (@($declared) | ForEach-Object { "$_" }) -join "`n"
    $declaredText = (@($declaredText -split "`r?`n") | Where-Object { $_ -and $_ -notmatch '^WARNING:' }) -join "`n"
    $declaredJob = $null
    if ($declaredExit -eq 0) { try { $declaredJob = $declaredText | ConvertFrom-Json } catch { $declaredJob = $null } }
    $containerNames = @(if ($null -ne $declaredJob) {
            foreach ($c in @($declaredJob.properties.template.containers)) { "$($c.name)" }
        })
    if ($containerNames.Count -gt 0) {
        Write-Host "Containers declared by job '$JobName': $($containerNames -join ', ')"
        # Api#214: the env names the container will actually receive, and whether an identity is attached.
        # A missing required variable explains a ~1s exit-2, which production did not show - so this is
        # recorded as a fact about the template, not as a diagnosis. Names only: no values are printed,
        # because some of these are references to secrets.
        $contract = @('AZURE_CLIENT_ID', 'IDENTITY_ENDPOINT', 'IDENTITY_HEADER',
            'Database__Host', 'Database__Name', 'Database__Username', 'Database__AppRoleName', 'Database__AppRoleObjectId')
        $target = @($declaredJob.properties.template.containers) | Where-Object { "$($_.name)" -eq $container } | Select-Object -First 1
        if ($target) {
            $present = @($target.env | ForEach-Object { "$($_.name)" })
            $absent = @($contract | Where-Object { $present -notcontains $_ })
            Write-Host "Container '$container' env names declared: $($present -join ', ')"
            if ($absent.Count -eq 0) {
                Write-Host '  Every variable migrate.sh requires is named in the template. A startup abort on a'
                Write-Host '  missing variable is therefore not the explanation for this failure.'
            }
            else {
                Write-Host "  NOT declared for '$container': $($absent -join ', ')"
                Write-Host '  Note: identity-provided values (IDENTITY_ENDPOINT, IDENTITY_HEADER) can be injected by'
                Write-Host '  the platform without appearing here, so absence is not proof they are unavailable.'
            }
        }
        # An identity property can be absent, null, or present-but-empty ({}). All three mean 'no identity',
        # but ONLY the first two are null in PowerShell: '$null -ne $o' is TRUE for {} because ConvertFrom-Json
        # produces an object. Testing nullness alone would print 'none attached' for a job that has one, which
        # is the worst version of this bug. Read .type and treat an absent/empty type as no identity.
        $identityProperty = $declaredJob.PSObject.Properties['identity']
        $identityType = ''
        if ($null -ne $identityProperty -and $null -ne $identityProperty.Value) {
            $identityType = "$($identityProperty.Value.type)"
        }
        if ($identityType) {
            Write-Host "Job identity: $identityType"
        }
        else {
            Write-Host 'Job identity: none attached. The workload-identity endpoint cannot be provided to the container,'
            Write-Host '  so a token fetch would fail regardless of RBAC.'
        }
        if ($containerNames -notcontains $container) {
            Write-Host "'$container' is not among them; set MIGRATION_JOB_CONTAINER to one of the names above."
        }
        else {
            # Api#214: the container name is confirmed present, and that is ALL this can say. The sentence that
            # used to follow - 'the failure is the CLI call itself' - was an inference about the cause of a
            # failure whose log we could not read; it appeared next to 'the container is fine', which the same
            # evidence does not support either. Confirming a name is not diagnosing a failure.
            Write-Host "'$container' is a declared container; that confirms the name only, not the cause of the failure."
        }
    }
    # Api#214: THE CENTRAL HONESTY FIX. The previous wording - 'the migration failure itself is unaffected' -
    # asserted the opposite of what is known. When the log cannot be read we have NOT observed the migration
    # failing; we have observed only that the job did not report Succeeded. Saying the failure is 'unaffected'
    # invites the reader to treat a failed migration as fact, which is the inference this issue exists to remove.
    $forbidden = (($logs | ForEach-Object { "$_" }) -join [Environment]::NewLine) -match 'Forbidden|AuthorizationFailed|getAuthToken'
    if ($forbidden) {
        Write-Host ''
        Write-Host 'MIGRATION OUTPUT IS UNKNOWN.'
        Write-Host "  The job execution '$Execution' did not report Succeeded, so it failed or stopped - but its"
        Write-Host '  console log (where the EF error names the migration and the failing statement) could not be read,'
        Write-Host '  because this identity is not authorized for Microsoft.App/jobs/getAuthToken/action on this job.'
        Write-Host '  Nothing here tells us WHICH migration failed or WHY. This is absence of evidence, not evidence'
        Write-Host '  of a clean failure: do not read the verdict below as an observed migration error.'
    }
    else {
        Write-Host 'Diagnostics above are unavailable; the migration failure itself is unaffected.'
    }

    Write-Host "---- end of migration job log ($Execution) ----"
    Write-Host ''
}


function Write-MigrationControlPlaneState {
    # Api#214: what the CONTROL PLANE can tell us without the data-plane getAuthToken permission. Status comes from
    # 'job execution show' (a management-plane read); if that is forbidden too we say so, rather than printing an
    # empty block that reads as 'nothing to report'.
    param([string] $SubscriptionId, [string] $ResourceGroup, [string] $JobName, [string] $Execution)

    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $detail = & az containerapp job execution show --subscription $SubscriptionId --name $JobName `
            --resource-group $ResourceGroup --job-execution-name $Execution `
            --query '{status:properties.status, startTime:properties.startTime, endTime:properties.endTime}' `
            --output json 2>&1
        $detailExit = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previous }

    Write-Host ''
    Write-Host '---- Control plane (readable without getAuthToken) ----'
    if ($detailExit -eq 0 -and $detail) {
        Write-Host 'Execution status detail:'
        $detail | ForEach-Object { Write-Host "    $_" }

        # Api#214: an observation, labelled as one. In the production execution this block was added for, the
        # detail read status=Failed with a valid startTime and endTime=null. That combination is consistent with
        # a container that never reached a started state (image pull, entrypoint, platform start rejection) and
        # with nothing else in this block; it is NOT consistent with a database rejecting a statement, which would
        # normally have produced an endTime. Stated as a hypothesis because it is one: the console log or a
        # started-container record is what would confirm it, and neither is available to this identity.
        $detailJson = $null
        try { $detailJson = ($detail -join "`n") | ConvertFrom-Json } catch { $detailJson = $null }
        # Membership via PSObject.Properties, not dot access: a detail that omits endTime entirely throws on
        # $detailJson.endTime and would kill the rest of this block - including the deep-link below, which is
        # the only route an operator has to the console log. Assert the property EXISTS before reading it.
        $detailHas = { param($n) $null -ne $detailJson -and $null -ne $detailJson.PSObject.Properties[$n] }
        $detailStatus = if (& $detailHas 'status') { $detailJson.status } else { $null }
        $detailStart = if (& $detailHas 'startTime') { $detailJson.startTime } else { $null }
        $detailEnd = if (& $detailHas 'endTime') { $detailJson.endTime } else { $null }
        if ($detailStatus -eq 'Failed' -and $null -eq $detailEnd -and $detailStart) {
            Write-Host ''
            Write-Host 'Observation: status is Failed, startTime is set, and endTime is null.'
            Write-Host '  Hypothesis (not a finding): a null endTime with a recorded start time is consistent with the'
            Write-Host '  container never having started - an image/entrypoint/platform start problem rather than the'
            Write-Host '  database rejecting a statement. This does not establish that the migration did not run.'
        }
    }
    elseif (($detail -join ' ') -match 'Forbidden|AuthorizationFailed') {
        Write-Host 'The control-plane read of the execution state is ALSO forbidden for this identity.'
        Write-Host '  So neither the console log nor the management-plane detail is available here; the execution'
        Write-Host "  name '$Execution' is the only fact this step can state."
    }
    else {
        Write-Host "The control-plane read returned no detail (exit $detailExit). The Azure CLI said:"
        if ($detail) { $detail | ForEach-Object { Write-Host "    $_" } }
    }

    # The console log is reachable in the portal with the operator's own credentials - the whole reason this link
    # is printed INSTEAD of the log we are not permitted to fetch.
    Write-Host ''
    Write-Host 'Console log (open with YOUR credentials, not the deploy identity):'
    Write-Host "    https://portal.azure.com/#resource/subscriptions/$SubscriptionId/resourceGroups/$ResourceGroup/providers/Microsoft.App/jobs/$JobName/executionHistory/$Execution"
    Write-Host '---- end of control plane ----'
    Write-Host ''
}

Assert-Required $RegistryName 'RegistryName'
Initialize-AzCli
if ($JobResourceId) {
    if ($JobResourceId -notmatch '^/subscriptions/([^/]+)/resourceGroups/([^/]+)/providers/Microsoft\.App/jobs/([^/]+)$') {
        throw 'MIGRATION_JOB_RESOURCE_ID must be a full Microsoft.App/jobs resource ID.'
    }
    $SubscriptionId = $Matches[1]
    $ResourceGroup = $Matches[2]
    $JobName = $Matches[3]
}
if (-not $SubscriptionId) { $SubscriptionId = Get-AzSubscriptionId }
Assert-Required $ResourceGroup 'ResourceGroup'
Assert-ImageTag $ImageTag
Write-Host "Migration target: subscription=$SubscriptionId resourceGroup=$ResourceGroup job=$JobName"
& az containerapp job show --subscription $SubscriptionId --name $JobName --resource-group $ResourceGroup --query id --output tsv
if ($LASTEXITCODE) { throw "Cannot read migration job '$JobName' in subscription '$SubscriptionId', resource group '$ResourceGroup'. Check the target and pipeline identity permissions." }
& az containerapp job update --subscription $SubscriptionId --name $JobName --resource-group $ResourceGroup --image "$RegistryName.azurecr.io/myvedicstar-migrator:$ImageTag" --output none
if ($LASTEXITCODE) { throw 'Migration job update failed.' }
$execution = & az containerapp job start --subscription $SubscriptionId --name $JobName --resource-group $ResourceGroup --query name --output tsv
if ($LASTEXITCODE -or -not $execution) { throw 'Migration job start failed.' }
# Api#214: 'the step saw it about 19 seconds later' was DERIVED by subtracting timestamps in a log after the
# fact. Print the script's own wall clock so the elapsed time is an observation in the log, not an inference.
$observedAtStart = [DateTime]::UtcNow
for ($attempt = 0; $attempt -lt 120; $attempt++) {
    $status = & az containerapp job execution show --subscription $SubscriptionId --name $JobName --resource-group $ResourceGroup --job-execution-name $execution --query properties.status --output tsv
    if ($LASTEXITCODE) { throw 'Migration status lookup failed.' }
    if ($status -eq 'Succeeded') { Write-Host "Migration $execution succeeded."; return }
    if ($status -in 'Failed', 'Stopped') {
        $elapsedSeconds = [int][Math]::Round(([DateTime]::UtcNow - $observedAtStart).TotalSeconds, 0)
        $observedAt = $observedAtStart.AddSeconds($elapsedSeconds).ToString('yyyy-MM-ddTHH:mm:ssZ')
        Write-Host "Observed $status at $observedAt UTC, $elapsedSeconds s after 'job start' returned for '$execution'."
        # Api#214: the job's own stdout carries the EF error (migration name, failing statement, SQLSTATE),
        # and nothing in this script previously fetched it. Printing it before the throw is the whole point of
        # this branch: the verdict is unchanged, only the explanation stops being discarded.
        Get-MigrationJobLogTail -SubscriptionId $SubscriptionId -ResourceGroup $ResourceGroup `
            -JobName $JobName -Execution $execution
        Write-MigrationControlPlaneState -SubscriptionId $SubscriptionId -ResourceGroup $ResourceGroup `
            -JobName $JobName -Execution $execution
        throw "Migration $execution $status. API deployment stopped. See the log and control-plane output above, in this step log."
    }
    Start-Sleep -Seconds 5
}
throw "Migration $execution did not succeed within 10 minutes."
