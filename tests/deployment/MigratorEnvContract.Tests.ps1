#Requires -Version 7.0
<#
    Api#214 - the migrator job template must declare every variable migrate.sh requires.

    WHY THIS FILE EXISTS. Production failed for six days because migrate.sh required eight variables and the
    job template declared seven. Nothing compared the two lists, so the gap was invisible: the script said
    "required", the template said "declared", and neither side ever read the other.

    This test parses the REQUIRED list out of migrate.sh itself - not a copy of it - and compares it against
    the template declaration. Editing migrate.sh to need a new variable, or dropping one from the template,
    fails here.
#>
$ErrorActionPreference = 'Stop'

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot '../..')
$migrateSh = Join-Path $repoRoot 'deploy/database/migrate.sh'
if (-not (Test-Path $migrateSh)) { throw "migrate.sh not found at '$migrateSh'." }

# The template lives in the Terraform repo. Read it from a fixture in this repo when a path override is not
# supplied, so CI does not need the other repository checked out.
$templatePath = $env:MIGRATOR_ENV_TEMPLATE
if (-not $templatePath) { $templatePath = Join-Path $PSScriptRoot 'fixtures/migrator-env.prod.tf' }
if (-not (Test-Path $templatePath)) { throw "Job template fixture not found at '$templatePath'." }

function Get-RequiredVarsFromScript {
    param([string] $Path)

    $text = Get-Content -LiteralPath $Path -Raw
    # The preflight loop is the authoritative list: it enumerates every variable the script needs. Parse THAT
    # rather than the individual ":?Required" lines, because the loop is what a reader treats as the contract.
    $match = [regex]::Match($text, 'for var in (?<names>[^;]+); do')
    if (-not $match.Success) { throw "Could not find the preflight 'for var in ...' loop in $Path." }

    # Join continuation lines, then split on whitespace.
    $raw = $match.Groups['names'].Value -replace '\\', ' '
    return @($raw -split '\s+' | Where-Object { $_ } | Sort-Object -Unique)
}

function Get-DeclaredVarsFromTemplate {
    param([string] $Path)

    $text = Get-Content -LiteralPath $Path -Raw
    # migrator_env = { NAME = value ... }. Keys are bare identifiers at line start inside the block.
    $block = [regex]::Match($text, 'migrator_env\s*=\s*\{(?<body>.*?)\n\s*\}', 'Singleline')
    if (-not $block.Success) { throw "Could not find a migrator_env block in $Path." }

    $body = $block.Groups['body'].Value
    $names = foreach ($line in ($body -split "`n")) {
        $trimmed = $line.Trim()
        if ($trimmed -match '^#') { continue }
        if ($trimmed -match '^(?<name>[A-Za-z_][A-Za-z0-9_]*)\s*=') { $Matches['name'] }
    }
    return @($names | Sort-Object -Unique)
}

$failed = 0
function Assert-That {
    param([bool] $Condition, [string] $Claim)
    if ($Condition) { Write-Host "  ok   $Claim" }
    else { $script:failed++; Write-Host "  FAIL $Claim" -ForegroundColor Red }
}

Write-Host 'Migrator env contract: script requirement vs job template (api#214)'

$required = Get-RequiredVarsFromScript -Path $migrateSh
$declared = Get-DeclaredVarsFromTemplate -Path $templatePath

Write-Host ("  script requires ({0}): {1}" -f $required.Count, ($required -join ", "))
Write-Host ("  template declares ({0}): {1}" -f $declared.Count, ($declared -join ", "))

# 1. The parse itself must be non-trivial, or every assertion below passes vacuously.
Assert-That ($required.Count -ge 8) 'The script parse must find at least the eight known variables'

# 2. THE ASSERTION THIS FILE EXISTS FOR: nothing required may be missing from the template.
foreach ($name in $required) {
    Assert-That ($declared -contains $name) "the job template declares $name"
}

# 3. Drift in the other direction is also drift. A declared variable the script never reads is a template that
#    looks more complete than it is - Database__SslMode sat there for exactly this reason.
$unread = @($declared | Where-Object { $required -notcontains $_ })
foreach ($name in $unread) {
    Assert-That $false "the template declares $name, which migrate.sh never reads - remove it or justify it"
}

if ($failed -gt 0) { throw "$failed migrator env-contract assertion(s) failed." }
Write-Host 'Migrator env contract: every required variable is declared, and nothing unread is declared.'