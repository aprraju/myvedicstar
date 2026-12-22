# Every *.Data project that carries EF migrations must be in the migrator's domain list. Kundali was not, so its schema
# was never created in production and every Kundali read that touches storage failed with 42P01. Reads files only.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
$builder = Get-Content -Raw (Join-Path $root 'deploy/scripts/build-migrator.ps1')
$match = [regex]::Match($builder, "foreach \(\`$domain in ([^)]+)\)")
if (-not $match.Success) { throw 'Could not find the migrator domain list in build-migrator.ps1.' }
$listed = @([regex]::Matches($match.Groups[1].Value, "'([^']+)'") | ForEach-Object { $_.Groups[1].Value })

$withMigrations = @(Get-ChildItem (Join-Path $root 'src') -Directory -Filter 'MyVedicStar.*.Data' |
    Where-Object { Get-ChildItem $_.FullName -Recurse -Filter '*.Designer.cs' | Where-Object { $_.FullName -match '[\\/]Migrations[\\/]' } } |
    ForEach-Object { $_.Name -replace '^MyVedicStar\.', '' -replace '\.Data$', '' })

$missing = @($withMigrations | Where-Object { $listed -notcontains $_ })
if ($missing.Count -gt 0) { throw "Migrations never applied in deployment for: $($missing -join ', '). Add them to build-migrator.ps1." }
if ($listed[0] -ne 'Authorize') { throw 'Authorize must be migrated first: other schemas reference its user table.' }
Write-Host "Migrator covers every module with migrations: $($listed -join ', ')"
