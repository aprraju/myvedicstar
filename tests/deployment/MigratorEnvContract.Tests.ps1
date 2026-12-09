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

# The template is Terraform-owned and lives in myvedicstar-infra. A hand-copied fixture here would be the very
# drift this test exists to catch: copy the real map, let the real one change, and the test still passes.
# So the real file is READ - from a checkout when MIGRATOR_ENV_TEMPLATE points at one, otherwise fetched from
# the GitHub API at test time. There is no local copy of the template anywhere in this repo.

function Get-TemplateText {
    param([string] $Path)

    if ($Path) {
        if (-not (Test-Path $Path)) { throw "MIGRATOR_ENV_TEMPLATE points at '$Path', which does not exist." }
        return Get-Content -LiteralPath $Path -Raw
    }

    # No checkout available: fetch the real file. A failure here is a FAILURE, not a skip - a silent skip is
    # how a drift test stops testing anything.
    $repo = if ($env:MIGRATOR_ENV_REPO) { $env:MIGRATOR_ENV_REPO } else { 'aprraju/myvedicstar-infra' }
    $ref = if ($env:MIGRATOR_ENV_REF) { $env:MIGRATOR_ENV_REF } else { 'main' }
    $filePath = 'terraform/environments/prod/main.tf'
    # ${filePath} must be braced: PowerShell reads '$filePath?ref' as a variable named 'filePath?ref', which
    # silently produced a URL ending in '=main' and a 404 that looked like a missing file.
    $uri = "https://api.github.com/repos/$repo/contents/${filePath}?ref=$ref"

    $headers = @{ 'Accept' = 'application/vnd.github+json' }
    if ($env:GITHUB_TOKEN) { $headers['Authorization'] = "Bearer $($env:GITHUB_TOKEN)" }

    try {
        # The contents API returns base64 in .content when the raw media type is not requested. Decode it here
        # rather than relying on an Accept header that some proxies strip.
        $response = Invoke-RestMethod -Uri $uri -Headers $headers
        if (-not $response.content) { throw 'the contents API returned no content field' }
        $bytes = [Convert]::FromBase64String(($response.content -replace "\s", ''))
        return [System.Text.Encoding]::UTF8.GetString($bytes)
    }
    catch {
        throw "Could not fetch the real migrator_env from $repo@$ref ($filePath): $($_.Exception.Message). " +
              'The contract test must compare against the deployed template, not a copy - check out the infra ' +
              'repo and set MIGRATOR_ENV_TEMPLATE, or provide GITHUB_TOKEN for API access.'
    }
}

$templateText = Get-TemplateText -Path $env:MIGRATOR_ENV_TEMPLATE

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
    param([string] $Text)

    # migrator_env = { NAME = value ... }. Keys are bare identifiers at line start inside the block.
    $block = [regex]::Match($text, 'migrator_env\s*=\s*\{(?<body>.*?)\n\s*\}', 'Singleline')
    if (-not $block.Success) { throw 'Could not find a migrator_env block in the template.' }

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
$declared = Get-DeclaredVarsFromTemplate -Text $templateText

Write-Host ("  script requires ({0}): {1}" -f $required.Count, ($required -join ", "))
Write-Host ("  template declares ({0}): {1}" -f $declared.Count, ($declared -join ", "))

# 1. The parse itself must be non-trivial, or every assertion below passes vacuously.
# Six, and asserted EXACTLY rather than as a floor. A floor let 'eight' survive silently when two variables
# left the contract; an exact count plus the per-name assertions below means any change to the contract
# has to be made here deliberately.
Assert-That ($required.Count -eq 6) 'The script parse must find exactly the six required variables'
Assert-That ($required -notcontains 'IDENTITY_ENDPOINT') 'IDENTITY_ENDPOINT must not be required: the platform provides it'
Assert-That ($required -notcontains 'IDENTITY_HEADER') 'IDENTITY_HEADER must not be required: the platform provides it'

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