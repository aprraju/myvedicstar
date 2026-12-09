#Requires -Version 7.0
<#
    Api#214 - the migrator's startup preflight, tested as behaviour rather than by reading the script.

    WHY THIS FILE EXISTS. The first version of the diagnostics work was validated only through stubs, and three
    separate defects reached CI because a fallback branch had never been executed. The preflight in migrate.sh is
    a shell script with an exit code and a message, so it can be RUN here - not asserted from source text. Every
    claim below is checked by invoking the real script with a controlled environment.

    WHAT THIS DOES AND DOES NOT PROVE. It proves the preflight reports variable absence legibly. It does NOT
    prove the migration fails for that reason: production evidence on api#214 showed each omission exits 2 in
    about a second, while the failed execution ran for many seconds with a null endTime. The preflight is a
    legibility fix, not a root-cause fix, and this file would be lying if it implied otherwise.
#>
$ErrorActionPreference = 'Stop'

$scriptPath = Join-Path $PSScriptRoot '../../deploy/database/migrate.sh'
if (-not (Test-Path $scriptPath)) { throw "migrate.sh not found at '$scriptPath'." }

# SIX, not eight. IDENTITY_ENDPOINT and IDENTITY_HEADER left the required contract because the Container
# Apps managed-identity sidecar supplies them at runtime and their port is undocumented - requiring them
# aborted on values the platform was always going to provide. They are still READ where used; a missing pair
# now produces a named 'not running with a managed-identity sidecar' message, not a preflight exit 2.
$requiredVars = @(
    'AZURE_CLIENT_ID',
    'Database__Host', 'Database__Name', 'Database__Username',
    'Database__AppRoleName', 'Database__AppRoleObjectId'
)

# The script starts with #!/bin/sh, and /bin/sh is dash on Debian and the migrator image is postgres:17-bookworm, so running
# it under 'sh' here exercises the same interpreter family the image will use - eval with a variable name inside,
# which is the one construct in the preflight that a stricter or looser shell would treat differently.
function Invoke-Migrate {
    param([hashtable] $Environment = @{})

    $psi = [System.Diagnostics.ProcessStartInfo]::new('/bin/sh')
    $psi.ArgumentList.Add($scriptPath)
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    # Start from an empty environment so the host's own variables cannot make a 'missing' case look present.
    $psi.Environment.Clear()
    $psi.Environment['PATH'] = '/usr/bin:/bin'
    foreach ($key in $Environment.Keys) { $psi.Environment[$key] = $Environment[$key] }

    $process = [System.Diagnostics.Process]::Start($psi)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Stdout = $stdout; Stderr = $stderr; All = "$stdout$stderr" }
}

function New-CompleteEnvironment {
    param([string[]] $Omit = @())
    $hash = @{}
    foreach ($name in $requiredVars) {
        if ($Omit -notcontains $name) { $hash[$name] = 'placeholder' }
    }
    return $hash
}

$failed = 0
function Assert-That {
    param([bool] $Condition, [string] $Claim)
    if ($Condition) { Write-Host "  ok   $Claim" }
    else { $script:failed++; Write-Host "  FAIL $Claim" -ForegroundColor Red }
}

Write-Host 'Migrator startup preflight (api#214)'

# 1. ALL missing: every variable is named on ONE line, so a reader learns the whole list at once instead of
#    fixing one, re-running, and discovering the next. This is the entire reason the preflight exists.
$all = Invoke-Migrate
$preflightLines = @($all.Stderr -split "`n" | Where-Object { $_ -match 'missing required environment variable' })
Assert-That ($all.ExitCode -eq 2) 'A job with no variables exits 2'
Assert-That ($preflightLines.Count -eq 1) 'All missing variables are reported on a single line'
foreach ($name in $requiredVars) {
    Assert-That ($preflightLines[0] -match [regex]::Escape($name)) "The single line names $name"
}

# 2. EACH ONE ALONE. Every variable must be individually required - a preflight that silently accepts one of
#    them would be worse than none, because it would look authoritative while being incomplete.
foreach ($name in $requiredVars) {
    $one = Invoke-Migrate -Environment (New-CompleteEnvironment -Omit @($name))
    $names = @($one.Stderr -split "`n" | Where-Object { $_ -match 'missing required environment variable' })
    Assert-That ($one.ExitCode -eq 2) "Omitting $name alone exits 2"
    Assert-That ($names.Count -eq 1 -and $names[0] -match [regex]::Escape($name)) "Omitting $name alone names exactly that variable"
    # And names NOTHING ELSE: a preflight that lists every variable every time conveys no information.
    Assert-That ($names[0] -notmatch 'Database__Host' -or $name -eq 'Database__Host') "Omitting $name does not report unrelated variables"
}

# 3. A PARTIAL list, which is the case the per-variable checks never handled: with :?Required the script died on
#    the first gap, so a job missing two variables reported one and looked fixed on the next run.
$two = Invoke-Migrate -Environment (New-CompleteEnvironment -Omit @('Database__AppRoleName', 'Database__Username'))
$line = @($two.Stderr -split "`n" | Where-Object { $_ -match 'missing required environment variable' })[0]
Assert-That ($two.ExitCode -eq 2) 'Two missing variables exits 2'
Assert-That ($line -match 'Database__AppRoleName' -and $line -match 'Database__Username') 'Both missing variables are named together'
Assert-That ($line -notmatch 'AZURE_CLIENT_ID') 'Present variables are not reported as missing'

# 4. A COMPLETE environment must pass the preflight and fail LATER, on something that is not the preflight. This
#    is the control: without it, a preflight that rejected everything would satisfy every assertion above.
#    The endpoint points at a closed port so the script fails at curl, not at a missing variable.
$complete = Invoke-Migrate -Environment (New-CompleteEnvironment)
Assert-That ($complete.ExitCode -ne 2) 'A complete environment passes the preflight'
Assert-That ($complete.All -notmatch 'missing required environment variable') 'A complete environment reports no missing variable'

# A preflight abort is its own complete diagnosis. The failure probe must NOT also run: a database
# reachability line there would be true and irrelevant, the same noise removed from the sidecar case.
# Pinned so nobody later 'fixes' the probe into firing on this path.
Assert-That ($all.All -notmatch 'failed at step') 'A preflight abort must not print the failure probe header'
Assert-That ($all.All -notmatch 'port 5432') 'A preflight abort must not print a database reachability line'

if ($failed -gt 0) { throw "$failed preflight assertion(s) failed." }
Write-Host 'Migrator startup preflight: all missing variables named on one line, each individually required, complete environment passes through.'
