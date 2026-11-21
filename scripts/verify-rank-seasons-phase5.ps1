param([switch]$Migrate,[switch]$InspectOnly,[string]$RecoverRegistryFile)
$ErrorActionPreference='Stop'
if (($Migrate -and $InspectOnly) -or ($RecoverRegistryFile -and ($Migrate -or $InspectOnly))) { throw 'Choose one migration/inspection/recovery mode.' }
$repoRoot=Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
$transcriptStarted=$false
try {
    $directory=Join-Path $repoRoot '.local-database/rank-seasons-phase5'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $log=Join-Path $directory ('validation-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'.log')
    Start-Transcript -Path $log | Out-Null
    $transcriptStarted=$true
    dotnet restore SportHub.sln
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet build SportHub.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    $project='tests/SportHub.RankSeasons.Phase5.Verify/SportHub.RankSeasons.Phase5.Verify.csproj'
    if ($Migrate) { dotnet run --project $project -c Release --no-build -- --migrate }
    else { dotnet run --project $project -c Release --no-build -- --inspect }
    if ($LASTEXITCODE -ne 0) { throw 'Phase 5 preflight failed; inspect partial schema before retrying.' }
    if ($RecoverRegistryFile) {
        dotnet run --project $project -c Release --no-build -- --recover $RecoverRegistryFile
        if ($LASTEXITCODE -ne 0) { throw 'Fixture recovery refused; inspect registry.' }
    }
    elseif (!$InspectOnly -and !$Migrate) {
        if (![string]::IsNullOrWhiteSpace($env:SPORTHUB_TEST_MYSQL)) { throw 'Legacy external DB tests must be disabled.' }
        dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-build --no-restore
        if ($LASTEXITCODE -ne 0) { throw 'Backend regression failed.' }
        dotnet run --project $project -c Release --no-build -- --verify
        if ($LASTEXITCODE -ne 0) { throw 'Phase 5 verification failed; inspect registry/cleanup evidence.' }
        powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase4.ps1
        if ($LASTEXITCODE -ne 0) { throw 'Phase 4/3/2 regression failed.' }
    }
    dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'EF model/migration consistency failed.' }
    Write-Output ('Validation log: '+$log)
}
finally {if ($transcriptStarted) {Stop-Transcript | Out-Null}; Pop-Location}
