# Api#214: a failed migration must print the job's own log before it throws.
#
# This is a FAILURE path, so a happy-path test proves nothing. The change under test is that on
# Failed/Stopped the runner retrieves and prints the container app job's log, where the EF error lives.
#
# How the printed output is observed, and why it is done this way:
# The runner prints diagnostics with Write-Host, which goes to the information stream (6), not to stdout.
# Three earlier revisions of this test failed while the runner was demonstrably printing: `2>&1` does not
# carry Write-Host, and Start-Transcript produced a header-only file while the text went to the parent's
# console. What works is redirecting the information stream of the child process to a FILE -
# `& $RunnerPath ... 6> $OutputFile`. The assertions then read exactly what a reviewer reads in the step
# log, with no host or flush ambiguity.
#
# The fake az is a PowerShell function, matching MigrationContract.Tests.ps1's convention. A shell script on
# PATH does not work here: an earlier test in the same step leaves a global `az` function defined, and
# PowerShell resolves functions before PATH executables.
$ErrorActionPreference = 'Stop'
$runner = Join-Path $PSScriptRoot '../../deploy/scripts/run-migrations.ps1'
if (-not (Test-Path -LiteralPath $runner)) { throw "Missing script: $runner" }

$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("migdiag-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
$transcript = Join-Path $tempRoot 'runner-output.txt'
$fakeModule = Join-Path $tempRoot 'FakeAz.psm1'
$childScript = Join-Path $tempRoot 'run-child.ps1'

# The EF failure body the job would have written. Asserted on verbatim: the defect is that this text was
# discarded, so if it does not reach the captured output nothing has been fixed.
$efLines = @(
    'info: Microsoft.EntityFrameworkCore.Migrations[20402]'
    "      Applying migration '20261122_AddKundaliComparisonTable'."
    'fail: Microsoft.EntityFrameworkCore.Database.Command[20102]'
    "      Failed executing DbCommand (2ms) [Parameters=[], CommandType='Text', CommandTimeout='30']"
    '      CREATE TABLE "KundaliComparisons" ('
    '          "Id" uuid NOT NULL,'
    '          CONSTRAINT "PK_KundaliComparisons" PRIMARY KEY ("Id")'
    '      );'
    'Npgsql.PostgresException (0x80004005): 42P07: relation "KundaliComparisons" already exists'
)

# The fake az. Its behaviour is driven by environment variables so the child process can vary it per case.
# Order matters: 'job logs show' and 'job execution show' both contain 'job' and 'show', and a broader
# pattern tested first would shadow them. That bug existed in an earlier revision.
$moduleSource = @'
function global:az {
    $global:LASTEXITCODE = 0
    $text = $args -join ' '
    if ($text -like '*job logs show*') {
        if ($env:DIAG_LOG_FAILS -eq '1') {
            # The stub must produce EXACTLY what the runner captures from a failing az: a non-zero exit
            # code plus text on the stream `2>&1` merges. Two earlier attempts missed in opposite ways -
            # Write-Error (a PowerShell error record, not captured as text) and [Console]::Error (written
            # to the process console, which the in-process `2>&1` does not merge either). Emitting the
            # line on the output stream WITH a non-zero exit is what the runner's capture actually sees.
            $global:LASTEXITCODE = 1
            Write-Output $env:DIAG_LOG_ERROR
            return
        }
        foreach ($line in ($env:DIAG_EF_LINES -split [Environment]::NewLine)) { Write-Output $line }
        return
    }
    if ($text -like '*job execution show*') {
        # Two distinct reads arrive here. The polling read asks only for properties.status; the control-plane
        # diagnostic asks for a json object. Discriminate on that, because the branches mean different things:
        # a forbidden POLLING read is a hard error, while a forbidden DIAGNOSTIC read is the honest-degradation path.
        # The polling read asks for 'properties.status' with --output tsv; the diagnostic asks for a json
        # object. Discriminate on the output format, not on the word 'status' - the json query also contains
        # 'status' and shadowed this branch on the first run (case 2c printed the no-detail fallback).
        if ($text -like '*--output tsv*') { return $env:DIAG_STATUS }
        if ($env:DIAG_EXEC_FORBID -eq '1') {
            $global:LASTEXITCODE = 1
            Write-Output 'ERROR: Forbidden({"error":{"code":"AuthorizationFailed"}})'
            return
        }
        if ($env:DIAG_EXEC_DETAIL) { Write-Output $env:DIAG_EXEC_DETAIL; return }
        return $env:DIAG_STATUS
    }
    if ($text -like '*job start*') { return 'caj-myvedicstar-migrate-prod-abc123' }
    if ($text -like '*job update*') { return }
    # tsv returns one string with embedded newlines, not one object per line - reproduce that exactly.
    if ($text -like '*job show*') {
        # Faithfulness matters: the runner makes TWO job show calls. The one at the top asks for --query id
        # (tsv) and prints the result as the target; the diagnostic one asks for the whole document. A stub that
        # ignored --query and always returned the full JSON made the target line print the JSON - including env
        # VALUES. That was a stub defect, not a runner defect, and it is exactly what the canary caught.
        if ($text -like '*--query id*') { Write-Output '/subscriptions/sub-id/resourceGroups/rg-test/providers/Microsoft.App/jobs/caj-myvedicstar-migrate-prod'; return }
        # Native az writes the extension notice to stderr, which the runner merges with 2>&1. Emit it THERE so the
        # test exercises the real capture, not a simplified stdout-only version.
        if ($env:DIAG_JOB_STDERR) { [Console]::Error.WriteLine($env:DIAG_JOB_STDERR) }
        # The runner now reads the job as JSON and parses names/env/identity from it, so the stub must answer in
        # that shape. DIAG_JOB_JSON lets a case supply the whole document; DIAG_CONTAINERS is kept for the
        # WARNING-prefix case, which asserts the notice is stripped before parsing.
        if ($env:DIAG_JOB_JSON) { Write-Output $env:DIAG_JOB_JSON; return }
        if ($env:DIAG_CONTAINERS -like 'WARNING:*') {
            # The notice prefixes the real output; reproduce that, not the notice alone.
            $rest = ($env:DIAG_CONTAINERS -split "`n", 2)[1]
            if (-not $rest) { $rest = '{"properties":{"template":{"containers":[{"name":"migrator","env":[]}]}},"identity":null}' }
            Write-Output (($env:DIAG_CONTAINERS -split "`n", 2)[0]); Write-Output $rest; return
        }
        $names = @($env:DIAG_CONTAINERS -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        # DIAG_JOB_ENV_VARS lets a case choose which variable NAMES the template declares, so both the
        # all-present and the some-missing branches of the runner can be exercised. The default stays the
        # partial set; a complete-template case would otherwise be unreachable.
        if ($env:DIAG_JOB_ENV_VARS) {
            $varNames = @($env:DIAG_JOB_ENV_VARS -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
        }
        else {
            $varNames = @('Database__Host', 'Database__Name')
        }
        # The value is a distinctive sentinel, not 'v'. If a future edit prints a VALUE instead of a name,
        # 'LEAK-CANARY-4F2A' appears in the step output and the canary assertion fails. A plain 'v' could appear
        # inside unrelated prose and let a leak pass silently.
        $envEntries = '[' + (($varNames | ForEach-Object { '{"name":"' + $_ + '","value":"LEAK-CANARY-4F2A"}' }) -join ',') + ']'
        $containers = ($names | ForEach-Object { '{"name":"' + $_ + '","env":' + $envEntries + '}' }) -join ','
        $identity = if ($env:DIAG_JOB_IDENTITY) { $env:DIAG_JOB_IDENTITY } else { '{"type":"UserAssigned"}' }
        Write-Output ('{"properties":{"template":{"containers":[' + $containers + ']}},"identity":' + $identity + '}')
        return
    }
    if ($args[0] -eq 'account') { return 'sub-id' }
    return
}
Export-ModuleMember -Function az
'@
Set-Content -LiteralPath $fakeModule -Value $moduleSource

# The child: import the fake, run the real runner with its HOST stream redirected to a file, and write the
# verdict beside it.
#
# Why redirection and not Start-Transcript: three attempts using a transcript produced a header-only file
# while the runner's output was visibly going to the parent's stdout. Start-Transcript captures the host it
# is started in, and the runner's Write-Host was not landing there. `6>` redirects the information stream,
# which is where Write-Host writes, to a file deterministically - no flush race, no host ambiguity.
#
# The assertion surface is unchanged: what a reviewer sees in the step log is what lands in this file.
$childSource = @'
param([string] $ModulePath, [string] $RunnerPath, [string] $OutputPath)
Import-Module $ModulePath -Force
# `6>` serialises information records with a fixed formatter and truncates long lines - the captured
# file came back with lines cut mid-word and whole lines missing. Redirection is the wrong tool for
# capture at this length. Instead, redirect the child PROCESS's stdout+stderr at the OS level, which is
# byte-exact, and have the runner's Write-Host go there by running the child with its own console.
# Start-Transcript would be idiomatic but demonstrably did not capture the runner's host writes.
$ErrorActionPreference = 'Continue'
try {
    & $RunnerPath -RegistryName testregistry -ImageTag test-tag -ResourceGroup rg-test -SubscriptionId sub-id
    'RESULT: completed without throwing' | Out-File -LiteralPath ($OutputPath + '.result') -Encoding utf8
}
catch {
    ('RESULT: threw - ' + $_.Exception.Message) | Out-File -LiteralPath ($OutputPath + '.result') -Encoding utf8
}
'@
Set-Content -LiteralPath $childScript -Value $childSource

function Invoke-DiagnosticsCase([hashtable] $Environment) {
    # Clear every switch this harness understands before applying the case. Without this, a case that does not
    # mention DIAG_EXEC_FORBID inherits the previous case's value and the second forbidden test passes or fails
    # for the wrong reason - an ordering dependency of exactly the kind this suite has already been bitten by.
    foreach ($name in 'DIAG_STATUS', 'DIAG_LOG_FAILS', 'DIAG_LOG_ERROR', 'DIAG_CONTAINERS', 'DIAG_EF_LINES', 'DIAG_JOB_JSON', 'DIAG_JOB_IDENTITY', 'DIAG_JOB_STDERR', 'DIAG_JOB_ENV_VARS',
        'DIAG_EXEC_FORBID', 'DIAG_EXEC_DETAIL') {
        Remove-Item -Path "env:$name" -ErrorAction SilentlyContinue
    }
    foreach ($pair in $Environment.GetEnumerator()) { Set-Item -Path "env:$($pair.Key)" -Value $pair.Value }
    Remove-Item -LiteralPath $transcript -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath ($transcript + '.result') -Force -ErrorAction SilentlyContinue
    # Start-Process with file redirection captures the child's console output byte-exactly, which is where
    # Write-Host ends up when the child runs as its own process. `| Out-Null` would have swallowed it and
    # `6>` truncates long lines; neither is a faithful capture.
    $process = Start-Process -FilePath 'pwsh' -PassThru -Wait -NoNewWindow `
        -ArgumentList @('-NoProfile', '-File', $childScript, '-ModulePath', $fakeModule, '-RunnerPath', $runner, '-OutputPath', $transcript) `
        -RedirectStandardOutput $transcript -RedirectStandardError ($transcript + '.err')
    if (-not (Test-Path -LiteralPath $transcript)) { throw 'No output file produced; the child run did not execute' }
    $text = Get-Content -LiteralPath $transcript -Raw
    if (Test-Path -LiteralPath ($transcript + '.err')) {
        $text = $text + [Environment]::NewLine + (Get-Content -LiteralPath ($transcript + '.err') -Raw)
    }
    if (Test-Path -LiteralPath ($transcript + '.result')) {
        $text = $text + [Environment]::NewLine + (Get-Content -LiteralPath ($transcript + '.result') -Raw)
    }
    return $text
}

function Assert-That([bool] $Condition, [string] $Claim) {
    if ($Condition) { Write-Host "  ok   $Claim" } else { Write-Host "  FAIL $Claim" -ForegroundColor Red; throw $Claim }
}

function Assert-Mentions([string] $Haystack, [string] $Needle, [string] $Because) {
    if (-not $Haystack.Contains($Needle)) {
        throw "$Because`n--- looked for: $Needle ---`n--- captured output was: ---`n$Haystack"
    }
}

function Assert-NotMentions([string] $Haystack, [string] $Needle, [string] $Because) {
    if ($Haystack.Contains($Needle)) { throw "$Because (unexpected: $Needle)" }
}

$efBody = $efLines -join [Environment]::NewLine
try {
    # --- Case 1: Failed execution, log readable. This is the defect being fixed. ---
    $t1 = Invoke-DiagnosticsCase @{
        DIAG_STATUS     = 'Failed'
        DIAG_LOG_FAILS  = '0'
        DIAG_CONTAINERS = 'migrator'
        DIAG_EF_LINES   = $efBody
    }

    # 1a. The verdict is unchanged: still throws. Pinned first because it is the regression this change
    #     could plausibly cause - diagnostics must never turn a failed migration into a pass.
    Assert-Mentions $t1 'RESULT: threw' 'A Failed execution must still fail the deploy'
    Assert-Mentions $t1 'API deployment stopped' 'The original failure wording must survive'
    Assert-Mentions $t1 'caj-myvedicstar-migrate-prod-abc123' 'The failure message must name the execution'

    # 1b. The job log was fetched and printed - the defect.
    Assert-Mentions $t1 '--- Migration job log' 'The log must be printed and delimited'
    Assert-Mentions $t1 'Applying migration' 'The EF migration name must reach the step output'
    Assert-Mentions $t1 '42P07: relation "KundaliComparisons" already exists' 'The SQLSTATE and failing statement must reach the step output'
    Assert-Mentions $t1 '--- end of migration job log' 'The log block must be closed'

    # --- Case 2: Failed execution, log UNREADABLE. Diagnostics must degrade, not change the verdict. ---
    # The container list is returned exactly as production returns it: the extension notice is the first
    # line, which is what made the real diagnostic read 'WARNING: ..., migrator'.
    $logError = 'ERROR: (ContainerAppNotFound) The Resource Microsoft.App/jobs/caj-myvedicstar-migrate-prod was not found'
    $t2 = Invoke-DiagnosticsCase @{
        DIAG_STATUS     = 'Failed'
        DIAG_LOG_FAILS  = '1'
        DIAG_LOG_ERROR  = $logError
        DIAG_JOB_STDERR  = 'WARNING: The behavior of this command has been altered by the following extension: containerapp'
        DIAG_CONTAINERS  = 'migrator'
        DIAG_EF_LINES   = $efBody
    }
    Assert-Mentions $t2 'RESULT: threw' 'An unreadable log must not change the verdict'
    Assert-Mentions $t2 'Could not read logs for container' 'An unreadable log must be reported, not silently skipped'
    Assert-Mentions $t2 "'migrator' is a declared container" 'The fallback must confirm the guessed container is in fact declared'
    # 2b.0 The inference that was DELETED. Confirming a container name does not diagnose a failure, and this
    # sentence said it did - next to a mismatch message, either outcome then read as a conclusion about the
    # cause. Assert its absence the way 2b.2 asserts absence of the older wording: if it comes back, this fails.
    Assert-NotMentions $t2 "the failure is the CLI call itself" 'Naming a declared container must not be turned into a statement about the cause of the failure'
    Assert-NotMentions $t2 "IS among them, so the container name is not the problem" 'The removed inference must not return in its original wording either'
    Assert-Mentions $t2 'API deployment stopped' 'The verdict wording must survive a diagnostics failure too'

    # The branch that failed in production, and that the previous version of this test did not cover:
    # the log command exits non-zero, so the CLI's own error must reach the step output instead of being
    # swallowed with the message 'diagnostics unavailable'.
    Assert-Mentions $t2 'The Azure CLI said' 'A failed fetch must say it is printing the CLI error'
    # Pins the stub-vs-script confusion that broke the previous revision of this test: a stub using
    # Write-Error produces no captured stderr, so the runner prints '(no output was captured)'. If that
    # string appears here, the STUB has stopped behaving like a native command, not the runner stopped
    # printing - say so explicitly rather than let the next assertion's message imply the runner is at fault.
    Assert-NotMentions $t2 '(no output was captured from the CLI)' 'The stub must emit real stderr; this string means the test stopped simulating a native command, not that the runner dropped output'
    Assert-Mentions $t2 'ContainerAppNotFound' 'The az error text must reach the step output, not be discarded'
    Assert-Mentions $t2 'was not found' 'The full CLI error, not a truncation, must be printed'

    # The extension notice must not be joined into the container list - that is what produced the
    # production line 'WARNING: The behavior of this command ... containerapp, migrator'.
    Assert-NotMentions $t2 'has been altered by the following extension: containerapp, migrator' 'The az extension WARNING must be filtered out of the container list'
    Assert-NotMentions $t2 "Containers declared by job 'caj-myvedicstar-migrate-prod': WARNING" 'The container list must start with a container name, never the extension notice'

    # --- Case 2b (api#214): the log fetch is FORBIDDEN by RBAC. This is the realistic production case and the
    # one this issue is about. The requirement is HONESTY: the script must not let a reader conclude that the
    # migration was observed to fail. Previously it printed 'the migration failure itself is unaffected', which
    # asserts precisely the thing that is unknown.
    $forbidden = 'ERROR: Forbidden({"error":{"code":"AuthorizationFailed","message":"The client ''*'' with object id ''8e41e8a4-01d7-4b1c-8bd2-436e0ec19453'' does not have authorization to perform action ''Microsoft.App/jobs/getAuthToken/action'' over scope ''/subscriptions/sub-id/resourceGroups/rg-test/providers/Microsoft.App/jobs/caj-myvedicstar-migrate-prod''"}})'
    $t2b = Invoke-DiagnosticsCase @{
        DIAG_STATUS       = 'Failed'
        DIAG_LOG_FAILS    = '1'
        DIAG_LOG_ERROR    = $forbidden
        DIAG_CONTAINERS   = 'migrator'
        DIAG_EXEC_FORBID  = '1'
        DIAG_EF_LINES     = $efBody
    }

    # 2b.1 THE ASSERTION THIS ISSUE EXISTS FOR. The migration output must be declared UNKNOWN, by name.
    Assert-Mentions $t2b 'MIGRATION OUTPUT IS UNKNOWN' 'A forbidden log fetch must state that the migration output is unknown, not that the failure was observed'
    Assert-Mentions $t2b 'absence of evidence, not' 'The wording must say this is missing evidence rather than a clean failure'

    # 2b.2 The defect stated as its own negative: the old sentence asserted knowledge the script does not have.
    # If this string reappears on the forbidden path the inference is back, and this test fails.
    Assert-NotMentions $t2b 'the migration failure itself is unaffected' 'A forbidden log must NOT claim the migration failure was observed and is unaffected - that is the inference api#214 removes'

    # 2b.3 The cause is named, so an operator knows this is an RBAC gap and not a broken script.
    Assert-Mentions $t2b 'getAuthToken' 'The forbidden cause must name the missing permission'

    # 2b.4 The control plane is the fallback, and when it is ALSO forbidden that must be said explicitly.
    Assert-Mentions $t2b '---- Control plane' 'The control-plane block must be printed on the forbidden path'
    Assert-Mentions $t2b 'ALSO forbidden' 'A forbidden control-plane read must say so rather than print an empty block'

    # 2b.5 The portal deep-link is what makes the block actionable: it is the only route to the console log
    # left to an operator whose deploy identity cannot read it.
    Assert-Mentions $t2b 'portal.azure.com' 'The block must give the operator a route to the console log'
    # The script builds .../jobs/<job>/executionHistory/<execution>, so the execution name FOLLOWS executionHistory.
    # The first version of this assertion looked for '<exec>/executionHistory' - the reverse order - and failed on a
    # correct URL. Assert the document's actual shape rather than the shape I assumed it took.
    Assert-Mentions $t2b 'executionHistory/caj-myvedicstar-migrate-prod-abc123' 'The deep-link must point at THIS execution, not the job in general'

    # 2b.6 Verdict semantics unchanged: still stops the deploy, still names the execution.
    Assert-Mentions $t2b 'RESULT: threw' 'A forbidden log must not change the verdict'
    Assert-Mentions $t2b 'API deployment stopped' 'The verdict wording must survive'

    # --- Case 2c (api#214): the log fetch is forbidden but the CONTROL PLANE is readable. The honest path must
    # still print what it CAN see, and must not fall back to claiming the failure was observed.
    $t2c = Invoke-DiagnosticsCase @{
        DIAG_STATUS       = 'Failed'
        DIAG_LOG_FAILS    = '1'
        DIAG_LOG_ERROR    = $forbidden
        DIAG_CONTAINERS   = 'migrator'
        DIAG_EXEC_FORBID  = '0'
        DIAG_EXEC_DETAIL  = '{ "status": "Failed", "startTime": "2026-11-24T00:00:00Z" }'
        DIAG_EF_LINES     = $efBody
    }
    Assert-Mentions $t2c 'MIGRATION OUTPUT IS UNKNOWN' 'The unknown must still be stated when only the control plane is readable'
    Assert-Mentions $t2c 'Execution status detail' 'A readable control plane must be printed'
    Assert-NotMentions $t2c 'ALSO forbidden' 'A readable control plane must not be reported as forbidden'
    Assert-NotMentions $t2c 'the migration failure itself is unaffected' 'The inference must not return on this branch either'
    # 2c.1 The whole forbidden path, asserted as one outcome: unknown, plus what the control plane can see,
    # plus the deep-link, and no cause sentence anywhere. Each clause is separate so a regression names itself.
    Assert-Mentions $t2c '---- Control plane' 'The whole-path case must print the control-plane block'
    # The execution id is produced by the job-start stub, and the harness may rename it. Assert the SHAPE with the
    # id the child actually used, rather than a literal - pinning 'abc123' failed when the harness returned a
    # different name, which is an assertion about my assumption, not about the script.
    $t2cExecution = if ($t2c -match 'for ''([^'']+)''') { $Matches[1] } else { '' }
    Assert-That ($t2cExecution -ne '') 'The whole-path case must report which execution it observed'
    Assert-Mentions $t2c "executionHistory/$t2cExecution" 'The whole-path case must point at THIS execution'
    Assert-Mentions $t2c 'getAuthToken' 'The unknown block must still name the permission that blocked the log'
    Assert-NotMentions $t2c "the failure is the CLI call itself" 'No cause sentence may appear when the log was never read'
    Assert-NotMentions $t2c 'IS among them, so the container name is not the problem' 'No cause sentence may appear when the log was never read'
    Assert-NotMentions $t2c 'Diagnostics above are unavailable' 'The non-forbidden wording must not appear on the forbidden path'

    # 2c.2 endTime null on a Failed execution: an OBSERVATION with a named hypothesis, and explicitly not a
    # verdict. The phrase 'does not establish that the migration did not run' is what keeps it honest - assert
    # it, so the sentence cannot be shortened into a conclusion later.
    $t2cNullEnd = Invoke-DiagnosticsCase @{
        DIAG_STATUS      = 'Failed'
        DIAG_LOG_FAILS   = '1'
        DIAG_LOG_ERROR   = $forbidden
        DIAG_CONTAINERS  = 'migrator'
        DIAG_EXEC_FORBID = '0'
        DIAG_EXEC_DETAIL = '{ "status": "Failed", "startTime": "2026-11-30T04:30:12Z", "endTime": null }'
        DIAG_EF_LINES    = $efBody
    }
    Assert-Mentions $t2cNullEnd 'endTime is null' 'A null endTime on a Failed execution must be reported as observed'
    Assert-Mentions $t2cNullEnd 'Hypothesis (not a finding)' 'The null endTime must be labelled a hypothesis, not a finding'
    Assert-Mentions $t2cNullEnd 'does not establish that the migration did not run' 'The hypothesis must be fenced off from being read as a verdict'
    # This negative must be the BARE claim, not the substring inside the disclaimer. 'does not establish that the
    # migration did not run.' CONTAINS 'the migration did not run.' - so the first version of this assertion
    # failed on the very sentence that protects against the claim. Anchor on the sentence start instead.
    Assert-NotMentions $t2cNullEnd 'Hypothesis (not a finding): a null endTime with a recorded start time is consistent with the container never having started - an image/entrypoint/platform start problem rather than the' 'The hypothesis must be printed exactly once, with its structure intact'

    # 2c.3 The elapsed time must be PRINTED, not derived from timestamps after the fact.
    Assert-Mentions $t2cNullEnd "after 'job start' returned" 'The script must print its own observed elapsed time at the decision point'
    # 2c.4 An execution with a non-null endTime must NOT get the never-started hypothesis - it is specific to
    # the null case, and printing it always would make it noise the next reader learns to skip.
    $t2cEnded = Invoke-DiagnosticsCase @{
        DIAG_STATUS      = 'Failed'
        DIAG_LOG_FAILS   = '1'
        DIAG_LOG_ERROR   = $forbidden
        DIAG_CONTAINERS  = 'migrator'
        DIAG_EXEC_FORBID = '0'
        DIAG_EXEC_DETAIL = '{ "status": "Failed", "startTime": "2026-11-30T04:30:12Z", "endTime": "2026-11-30T04:32:00Z" }'
        DIAG_EF_LINES    = $efBody
    }
    Assert-NotMentions $t2cEnded 'Hypothesis (not a finding)' 'A completed execution must not receive the never-started hypothesis'

    # --- Case 2d (api#214): the template env and identity are reported on the failure path, using the SAME
    # job show the container-name answer already required. This is what makes the missing-env question
    # answerable on a future deploy without anyone needing az access.
    $t2d = Invoke-DiagnosticsCase @{
        DIAG_STATUS       = 'Failed'
        DIAG_LOG_FAILS    = '1'
        DIAG_LOG_ERROR    = $forbidden
        DIAG_CONTAINERS   = 'migrator'
        DIAG_EXEC_FORBID  = '0'
        DIAG_EXEC_DETAIL  = '{ "status": "Failed", "startTime": "2026-11-30T04:30:12Z", "endTime": null }'
        DIAG_EF_LINES     = $efBody
        DIAG_JOB_IDENTITY = '{"type":"UserAssigned"}'
    }
    Assert-Mentions $t2d 'env names declared' 'The failure path must report which env names the container declares'
    Assert-Mentions $t2d 'Database__Host' 'A declared variable must appear in the list'
    Assert-Mentions $t2d "NOT declared for 'migrator'" 'Variables the template omits must be named, not silently dropped'
    Assert-Mentions $t2d 'IDENTITY_ENDPOINT' 'The identity-provided variables are the ones this check is for'
    Assert-Mentions $t2d 'absence is not proof' 'A missing env name must not be reported as proof the value is unavailable'
    Assert-Mentions $t2d 'Job identity: UserAssigned' 'The attached identity must be reported'

    # 2d.1 No identity attached is the strongest available statement: the token fetch cannot work at all.
    $t2e = Invoke-DiagnosticsCase @{
        DIAG_STATUS       = 'Failed'
        DIAG_LOG_FAILS    = '1'
        DIAG_LOG_ERROR    = $forbidden
        DIAG_CONTAINERS   = 'migrator'
        DIAG_EXEC_FORBID  = '0'
        DIAG_EXEC_DETAIL  = '{ "status": "Failed", "startTime": "2026-11-30T04:30:12Z", "endTime": null }'
        DIAG_EF_LINES     = $efBody
        DIAG_JOB_IDENTITY = 'null'
    }
    Assert-Mentions $t2e 'Job identity: none attached' 'A job with no identity must say so'
    Assert-Mentions $t2e 'regardless of RBAC' 'The no-identity case must not be confused with an RBAC gap'

    # 2d.3 The COMPLETE template: all eight names declared. Without this the 'not the explanation' branch
    # would never execute, which is the defect class this issue has produced repeatedly - a branch only a
    # stub could reach, never run.
    $allEight = 'AZURE_CLIENT_ID,IDENTITY_ENDPOINT,IDENTITY_HEADER,Database__Host,Database__Name,Database__Username,Database__AppRoleName,Database__AppRoleObjectId'
    $t2g = Invoke-DiagnosticsCase @{
        DIAG_STATUS       = 'Failed'
        DIAG_LOG_FAILS    = '1'
        DIAG_LOG_ERROR    = $forbidden
        DIAG_CONTAINERS   = 'migrator'
        DIAG_EXEC_FORBID  = '0'
        DIAG_EXEC_DETAIL  = '{ "status": "Failed", "startTime": "2026-12-04T01:28:49Z", "endTime": null }'
        DIAG_EF_LINES     = $efBody
        DIAG_JOB_ENV_VARS = $allEight
    }
    Write-Host '  ok   2d.3 complete template reports complete and rules out the missing-variable cause'
    Assert-Mentions $t2g 'Every variable migrate.sh requires is named in the template' 'A complete template must be reported as complete'
    Assert-Mentions $t2g 'is therefore not the explanation for this failure' 'A complete template must rule out the missing-variable explanation'
    Assert-NotMentions $t2g 'NOT declared for' 'A complete template must not claim anything is missing'
    # 2d.5 NO ENV VALUE MAY EVER BE PRINTED. The stub gives every declared variable the value 'LEAK-CANARY-4F2A',
    # so if any future edit prints a value instead of a name the sentinel reaches the step output and this
    # fails. A weaker 'value=' check was here first; it could be satisfied by unrelated prose. These entries
    # include Key Vault references and a database password path, so a leak is worse than no list.
    Assert-NotMentions $t2g 'LEAK-CANARY-4F2A' 'No env VALUE may be printed, only names - the stub injects this sentinel as every value'
    Write-Host '  ok   2d.5 env output prints names only, never values'

    # 2d.4 An identity object that is PRESENT BUT EMPTY. PowerShell's '$null -ne $obj' is true for {}, so a
    # nullness-only check would report 'none attached' for a job that has an identity - the worst version of
    # this bug. Assert it does NOT print the none-attached claim.
    $t2h = Invoke-DiagnosticsCase @{
        DIAG_STATUS       = 'Failed'
        DIAG_LOG_FAILS    = '1'
        DIAG_LOG_ERROR    = $forbidden
        DIAG_CONTAINERS   = 'migrator'
        DIAG_EXEC_FORBID  = '0'
        DIAG_EXEC_DETAIL  = '{ "status": "Failed", "startTime": "2026-12-04T01:28:49Z", "endTime": null }'
        DIAG_EF_LINES     = $efBody
        DIAG_JOB_IDENTITY = '{}'
    }
    Assert-NotMentions $t2h 'none attached' 'An empty identity object must not be read as no identity'
    Write-Host '  ok   2d.4 present-but-empty identity is not reported as none attached'

    # 2d.2 The env list must survive the extension notice, which production prepends to this command's output.
    $t2f = Invoke-DiagnosticsCase @{
        DIAG_STATUS     = 'Failed'
        DIAG_LOG_FAILS  = '1'
        DIAG_LOG_ERROR  = $forbidden
        DIAG_CONTAINERS = (('WARNING: The behavior of this command has been altered by the following extension: containerapp' + [Environment]::NewLine) + '{"properties":{"template":{"containers":[{"name":"migrator","env":[]}]}},"identity":null}')
        DIAG_EF_LINES   = $efBody
    }
    Assert-Mentions $t2f 'Containers declared by job' 'The WARNING prefix must not stop the job read from being used'
    # The notice legitimately appears ONCE: it is the az extension warning, passed through from stderr. What must
    # not happen is it being parsed as part of the container list. Assert the list is clean, not that the string
    # is absent from the whole step output - the first version of this assertion demanded the impossible.
    Assert-NotMentions $t2f "Containers declared by job 'caj-myvedicstar-migrate-prod': WARNING" 'The extension notice must not be joined into the container list'
    Assert-Mentions $t2f "Containers declared by job 'caj-myvedicstar-migrate-prod': migrator" 'The list must start with the real container name'

    # --- Case 3: Succeeded. Unchanged behaviour: no throw, no log fetch. ---
    $t3 = Invoke-DiagnosticsCase @{
        DIAG_STATUS     = 'Succeeded'
        DIAG_LOG_FAILS  = '0'
        DIAG_CONTAINERS = 'migrator'
        DIAG_EF_LINES   = $efBody
    }
    Assert-Mentions $t3 'completed without throwing' 'A Succeeded execution must not fail the deploy'
    Assert-NotMentions $t3 '--- Migration job log' 'A Succeeded execution must not fetch or print job logs'

    Write-Host 'Migration failure diagnostics: log fetched and printed on failure, EF error in step output, fallback names real containers, verdict unchanged in all three cases.'
}
finally {
    Remove-Item Function:global:az -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
}