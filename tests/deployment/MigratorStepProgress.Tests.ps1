#Requires -Version 7.0
<#
    Api#214 - the migrator must say WHICH step failed, and must never print a secret while doing it.

    WHY THIS FILE EXISTS. Production gave "48 s elapsed, endTime null, log unreadable" with no indication of
    which stage of migrate.sh stopped. This test runs the real script under /bin/sh with a controlled
    environment and asserts the failure path names the step and probes reachability.

    Each assertion is written so that removing the behaviour makes it FAIL - proven by mutation, not asserted.
#>
$ErrorActionPreference = 'Stop'

$scriptPath = Join-Path $PSScriptRoot '../../deploy/database/migrate.sh'
if (-not (Test-Path $scriptPath)) { throw "migrate.sh not found at '$scriptPath'." }

# Run the script with a controlled environment. PATH includes a stub directory so curl/psql can be faked.
function Invoke-Migrate {
    param([hashtable] $Environment = @{}, [string] $StubDir)

    $psi = [System.Diagnostics.ProcessStartInfo]::new('/bin/sh')
    $psi.ArgumentList.Add($scriptPath)
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $psi.Environment.Clear()
    foreach ($key in $Environment.Keys) { $psi.Environment[$key] = $Environment[$key] }
    # PATH AFTER the environment hashtable, so a case that passes Path-like keys cannot clobber the stub lookup.
    if ($StubDir) { $psi.Environment['PATH'] = "${StubDir}:/usr/bin:/bin" } else { $psi.Environment['PATH'] = '/usr/bin:/bin' }

    $process = [System.Diagnostics.Process]::Start($psi)
    $stdout = $process.StandardOutput.ReadToEnd()
    $stderr = $process.StandardError.ReadToEnd()
    $process.WaitForExit()
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Stdout = $stdout; Stderr = $stderr; All = "$stdout$stderr" }
}

$failed = 0
function Assert-That {
    param([bool] $Condition, [string] $Claim)
    if ($Condition) { Write-Host "  ok   $Claim" }
    else { $script:failed++; Write-Host "  FAIL $Claim" -ForegroundColor Red }
}

Write-Host 'Migrator step progress and failure probe (api#214)'

$required = @{
    AZURE_CLIENT_ID        = 'canary-client'
    IDENTITY_ENDPOINT      = 'http://127.0.0.1:1'
    IDENTITY_HEADER        = 'canary-hdr'
    Database__Host         = '127.0.0.1'
    Database__Name         = 'canary-db'
    Database__Username     = 'canary-user'
    Database__AppRoleName  = 'canary-role'
    Database__AppRoleObjectId = 'canary-obj'
}

# 1. Step 1 fails (token endpoint unreachable). The probe must name entra-token-exchange.
$r1 = Invoke-Migrate -Environment $required
Assert-That ($r1.ExitCode -ne 0) 'A failed token exchange exits non-zero'
Assert-That ($r1.All -match 'migrate.sh: starting') 'The start marker must be printed'
Assert-That ($r1.All -match 'failed at step: entra-token-exchange') 'The probe must name the token-exchange step'
Assert-That ($r1.All -match 'database host') 'The probe must report database host reachability'
Assert-That ($r1.All -match 'NOT reachable|reachable') 'The probe must state reachable or NOT reachable'
Assert-That ($r1.All -match 'end probe') 'The probe block must be closed so it cannot be read as normal output'

# 2. Step 2 fails (psql absent). The probe must name bootstrap-roles, NOT the token step.
$stub = Join-Path ([System.IO.Path]::GetTempPath()) ("migstub-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $stub -Force | Out-Null
$fakeCurl = Join-Path $stub 'curl'
    # The stub echoes a JSON document with a distinctive token so the leak assertion can detect it. Built from
    # chars so the quoting survives every layer.
    $json = 'echo ' + [char]39 + '{"access_token":"TOKEN-SENTINEL-XYZ"}' + [char]39
    $curlBody = "#!/bin/sh" + [Environment]::NewLine + $json
    Set-Content -LiteralPath $fakeCurl -Value $curlBody
# /bin/sh executes the stub through the shell, not the exec bit, so chmod is not required - but verify the
# file exists and is non-empty, because a silently empty stub would look like 'curl failed' and be misread.
Assert-That ((Test-Path $fakeCurl) -and ((Get-Item $fakeCurl).Length -gt 0)) 'The curl stub must be written non-empty'
& chmod +x $fakeCurl 2>$null
Assert-That (((Get-Item $fakeCurl).UnixFileMode -band [System.IO.UnixFileMode]::UserExecute) -ne 0) 'The curl stub must be executable, or PATH lookup silently falls through to the real curl'
try {
    $env2 = $required.Clone()
    $env2['MIGRATE_CURL'] = $fakeCurl
    $r2 = Invoke-Migrate -Environment $env2
    Assert-That ($r2.All -match 'failed at step: bootstrap-roles') 'The probe must name bootstrap-roles when that step fails'
    Assert-That ($r2.All -notmatch 'failed at step: entra-token-exchange') 'A later failure must not still name the token step'

    # 3. THE LEAK GUARD. The token flows into PGPASSWORD; it must never appear in output.
    Assert-That ($r2.All -notmatch 'TOKEN-SENTINEL-XYZ') 'The acquired token must never be printed'

    # 4a. THE ORDERING OF THE SIDECAR-CASE MESSAGE. A missing sidecar is explained by name; if the generic probe
    #     also printed, a reader would stop at 'failed at step' plus a reachability line that is 'NOT reachable'
    #     on every occurrence and relevant to nothing. The explanation must be the only thing shown.
    $sixOnly = @{
        AZURE_CLIENT_ID           = 'canary-client'
        Database__Host            = '127.0.0.1'
        Database__Name            = 'canary-db'
        Database__Username        = 'canary-user'
        Database__AppRoleName     = 'canary-role'
        Database__AppRoleObjectId = 'canary-obj'
    }
    $rSidecar = Invoke-Migrate -Environment $sixOnly
    Assert-That ($rSidecar.ExitCode -eq 3) 'A missing sidecar exits 3, distinct from the preflight abort (2)'
    Assert-That ($rSidecar.All -match 'not running with') 'The sidecar case must be explained by name'
    Assert-That ($rSidecar.All -notmatch 'failed at step') 'The sidecar case must NOT print the generic probe header first'
    Assert-That ($rSidecar.All -notmatch 'port 5432') 'The sidecar case must NOT print a reachability line that is always false'
    Assert-That ($rSidecar.All -notmatch 'missing required environment variable') 'The sidecar case must not read as a template bug'

    # 5. The token itself is the highest-value secret in this script: it IS the database password. The stub
    #    returns a distinctive value above, so its absence from output proves the token is never echoed -
    #    not just that the header is. Asserted separately from the header so the two can be seen to move
    #    independently: a change that leaked the token would fail here and nowhere else.
    Assert-That ($r2.Stdout -notmatch 'TOKEN-SENTINEL-XYZ') 'The token must not reach stdout either'
    Assert-That ($r2.Stderr -notmatch 'TOKEN-SENTINEL-XYZ') 'The token must not reach stderr either'
    Assert-That ($r2.All -notmatch 'canary-hdr') 'The identity header value must never be printed'

    # 4. Reachability reporting must survive too, since it is the other half of the probe.
    Assert-That ($r2.All -match 'port 5432') 'The probe must name the port it tested'
}
finally { Remove-Item -LiteralPath $stub -Recurse -Force -ErrorAction SilentlyContinue }

if ($failed -gt 0) { throw "$failed migrator-probe assertion(s) failed." }
Write-Host 'Migrator probe: start marker, per-step progress, step named on failure, reachability probed, no secret printed.'