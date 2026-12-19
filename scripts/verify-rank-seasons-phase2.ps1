param([switch]$InspectOnly, [string]$RecoverRegistryFile)
$ErrorActionPreference = 'Stop'
if ($InspectOnly -and $RecoverRegistryFile) { throw 'Choose InspectOnly or RecoverRegistryFile.' }
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
$transcriptStarted = $false
try {
    $logDirectory = Join-Path $repoRoot '.local-database/rank-seasons-phase2'
    New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
    $logPath = Join-Path $logDirectory ('validation-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '.log')
    Start-Transcript -Path $logPath | Out-Null
    $transcriptStarted = $true
    # No migrations or API startup. The runner checks the effective configuration,
    # exact local sporthub destination, 12 migration IDs, model and immutable trigger.
    dotnet restore SportHub.sln
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet build SportHub.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    $project = 'tests/SportHub.RankSeasons.Phase2.Verify/SportHub.RankSeasons.Phase2.Verify.csproj'
    dotnet run --project $project -c Release --no-build -- --inspect
    if ($LASTEXITCODE -ne 0) { throw 'MySQL preflight refused execution. No fixture writes were requested.' }
    if (!$InspectOnly) {
        if ($RecoverRegistryFile) {
            dotnet run --project $project -c Release --no-build -- --recover $RecoverRegistryFile
            if ($LASTEXITCODE -ne 0) { throw 'Recovery refused or failed; inspect the recorded IDs before further action.' }
        }
        else {
            if (![string]::IsNullOrWhiteSpace($env:SPORTHUB_TEST_MYSQL)) {
                throw 'SPORTHUB_TEST_MYSQL would enable a legacy test against another database; unset it for this verifier.'
            }
            dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-build --no-restore
            if ($LASTEXITCODE -ne 0) { throw 'Backend tests failed.' }
            dotnet run --project $project -c Release --no-build -- --verify
            if ($LASTEXITCODE -ne 0) { throw 'Phase 2 verification failed; inspect results.json and registry.json for cleanup status.' }
        }
    }
    dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Pending model changes.' }
    Write-Output ('Validation log: ' + $logPath)
}
finally {
    if ($transcriptStarted) { Stop-Transcript | Out-Null }
    Pop-Location
}
