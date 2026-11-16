param([switch]$Verify,[switch]$InspectOnly,[switch]$DryRun,[switch]$BackupSource,[string]$RecoverRegistryFile)
$ErrorActionPreference='Stop'
$modes=@($Verify,$InspectOnly,$DryRun,$BackupSource,(![string]::IsNullOrWhiteSpace($RecoverRegistryFile))) | Where-Object { $_ }
if ($modes.Count -gt 1) { throw 'Choose one mode. Default is read-only diagnostics; use -Verify explicitly for owned fixtures/regression.' }
$repoRoot=Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
$transcriptStarted=$false
try {
    $directory=Join-Path $repoRoot '.local-database/rank-seasons-phase6'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $log=Join-Path $directory ('validation-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'.log')
    Start-Transcript -Path $log | Out-Null
    $transcriptStarted=$true
    dotnet restore SportHub.sln
    if ($LASTEXITCODE -ne 0) { throw 'Official restore failed.' }
    dotnet build SportHub.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    $project='tests/SportHub.RankSeasons.Phase6.Verify/SportHub.RankSeasons.Phase6.Verify.csproj'
    if ($BackupSource) { dotnet run --project $project -c Release --no-build -- --backup-source }
    elseif ($DryRun) { dotnet run --project $project -c Release --no-build -- --dry-run }
    else { dotnet run --project $project -c Release --no-build -- --diagnose }
    if ($LASTEXITCODE -ne 0) { throw 'Read-only preflight/diagnostics refused readiness; inspect evidence.' }
    if ($RecoverRegistryFile) {
        dotnet run --project $project -c Release --no-build -- --recover $RecoverRegistryFile
        if ($LASTEXITCODE -ne 0) { throw 'Exact-ID fixture recovery refused; inspect registry.' }
    }
    elseif ($Verify) {
        if (![string]::IsNullOrWhiteSpace($env:SPORTHUB_TEST_MYSQL)) { throw 'Legacy external-DB tests must be disabled.' }
        dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-build --no-restore
        if ($LASTEXITCODE -ne 0) { throw 'Backend tests failed.' }
        dotnet run --project $project -c Release --no-build -- --verify
        if ($LASTEXITCODE -ne 0) { throw 'Phase 6 MySQL tests failed; inspect classification/cleanup evidence.' }
        powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1
        if ($LASTEXITCODE -ne 0) { throw 'Phase 2-5 regression failed.' }
    }
    dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'EF model consistency failed.' }
    Write-Output 'Runtime finalize remains disabled. EMPTY_SEASON_VOID_V1 is approved; this Phase 6 command does not perform/certify a clone restore.'
    Write-Output ('Validation log: '+$log)
}
finally {if ($transcriptStarted) {Stop-Transcript | Out-Null}; Pop-Location}
