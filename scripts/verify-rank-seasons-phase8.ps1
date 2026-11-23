param([switch]$InspectOnly,[switch]$Migrate,[switch]$Verify,[string]$RecoverRegistryFile)
$ErrorActionPreference='Stop'
$modes=@($InspectOnly,$Migrate,$Verify,(![string]::IsNullOrWhiteSpace($RecoverRegistryFile))) | Where-Object { $_ }
if($modes.Count -gt 1){throw 'Choose one mode; default is source-only read-only inspection.'}
if($Verify -and ![string]::IsNullOrWhiteSpace($env:SPORTHUB_TEST_MYSQL)){throw 'Legacy external-DB tests must remain disabled.'}
$repoRoot=Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
$transcriptStarted=$false
try {
    $directory=Join-Path $repoRoot '.local-database/rank-seasons-phase8'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $log=Join-Path $directory ('validation-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'.log')
    Start-Transcript -Path $log | Out-Null
    $transcriptStarted=$true
    dotnet restore SportHub.sln
    if($LASTEXITCODE -ne 0){throw 'Official restore failed.'}
    dotnet build SportHub.sln -c Release --no-restore
    if($LASTEXITCODE -ne 0){throw 'Release build failed.'}
    $project='tests/SportHub.RankSeasons.Phase8.Verify/SportHub.RankSeasons.Phase8.Verify.csproj'
    if($Migrate){$mode='--migrate'}elseif($Verify){$mode='--verify'}else{$mode='--inspect'}
    if($RecoverRegistryFile){dotnet run --project $project -c Release --no-build -- --recover $RecoverRegistryFile}
    else{dotnet run --project $project -c Release --no-build -- $mode}
    if($LASTEXITCODE -ne 0){throw 'Phase 8 operation failed; retain evidence/registry. Clone is outside this phase.'}
    if($Verify){
        dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-build --no-restore
        if($LASTEXITCODE -ne 0){throw 'Backend unit tests failed.'}
        powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -Verify
        if($LASTEXITCODE -ne 0){throw 'Phase 2-7 source-only regressions failed.'}
    }
    dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
    if($LASTEXITCODE -ne 0){throw 'EF model consistency failed.'}
    Write-Output 'SCHEDULER_ENABLED_BY_DEFAULT=NO; PRODUCTION_FINALIZE_ENABLED=NO; CLONE_ACCESSED=NO.'
    Write-Output ('Validation log: '+$log)
}
finally{if($transcriptStarted){Stop-Transcript | Out-Null};Pop-Location}
