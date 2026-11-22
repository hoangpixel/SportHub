param([switch]$InspectOnly,[switch]$Migrate,[switch]$Verify,[switch]$RehearseClone,[string]$RecoverRegistryFile,[string]$ResumeCloneVerification)
$ErrorActionPreference='Stop'
$modes=@($InspectOnly,$Migrate,$Verify,$RehearseClone,(![string]::IsNullOrWhiteSpace($RecoverRegistryFile)),(![string]::IsNullOrWhiteSpace($ResumeCloneVerification))) | Where-Object { $_ }
if($modes.Count -gt 1){throw 'Choose one Phase 7 mode; default is read-only inspection.'}
$repoRoot=Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
$transcriptStarted=$false
try {
    $directory=Join-Path $repoRoot '.local-database/rank-seasons-phase7'
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $log=Join-Path $directory ('validation-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'.log')
    Start-Transcript -Path $log | Out-Null
    $transcriptStarted=$true
    dotnet restore SportHub.sln
    if($LASTEXITCODE -ne 0){throw 'Official restore failed.'}
    dotnet build SportHub.sln -c Release --no-restore
    if($LASTEXITCODE -ne 0){throw 'Release build failed.'}
    $project='tests/SportHub.RankSeasons.Phase7.Verify/SportHub.RankSeasons.Phase7.Verify.csproj'
    if($RehearseClone){$mode='--rehearse-clone'}elseif($Migrate){$mode='--migrate'}elseif($Verify){$mode='--verify'}else{$mode='--inspect'}
    if($ResumeCloneVerification){dotnet run --project $project -c Release --no-build -- --resume-clone-verification $ResumeCloneVerification}
    elseif($RecoverRegistryFile){dotnet run --project $project -c Release --no-build -- --recover $RecoverRegistryFile}
    else{dotnet run --project $project -c Release --no-build -- $mode}
    if($LASTEXITCODE -ne 0){throw 'Phase 7 operation failed; inspect retained evidence. No clone overwrite/drop is permitted.'}
    if($Verify){
        if(![string]::IsNullOrWhiteSpace($env:SPORTHUB_TEST_MYSQL)){throw 'Legacy external-DB test must remain disabled.'}
        dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-build --no-restore
        if($LASTEXITCODE -ne 0){throw 'Backend tests failed.'}
        powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -Verify
        if($LASTEXITCODE -ne 0){throw 'Phase 2-6 regressions failed.'}
    }
    dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
    if($LASTEXITCODE -ne 0){throw 'EF model consistency failed.'}
    Write-Output 'EMPTY_SEASON_POLICY_APPROVED=YES; PRODUCTION_FINALIZE_ENABLED=NO. Clone is retained.'
    Write-Output ('Validation log: '+$log)
}
finally{if($transcriptStarted){Stop-Transcript | Out-Null};Pop-Location}
