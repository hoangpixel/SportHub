param([switch]$Migrate, [switch]$InspectOnly)
$ErrorActionPreference = 'Stop'
if ($Migrate -and $InspectOnly) { throw 'Choose Migrate or InspectOnly.' }
$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $project = 'tests/SportHub.RankSeasons.Verify/SportHub.RankSeasons.Verify.csproj'
    $api = 'backend/SportHub.API/SportHub.API'
    # Factory uses appsettings -> Development JSON -> User Secrets -> environment.
    # The verifier refuses any effective database other than exactly sporthub.
    dotnet restore $project
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    dotnet build $project -c Release --no-restore
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $preflight = '--inspect'
    if ($Migrate) { $preflight = '--prepare' }
    dotnet run --project $project -c Release --no-build -- $preflight
    if ($LASTEXITCODE -ne 0) { throw 'Preflight refused migration; no schema changes were requested.' }
    if ($InspectOnly) { return }
    if ($Migrate) {
        dotnet ef dbcontext info --project $api --startup-project $api --context AppDbContext --configuration Release --no-build
        if ($LASTEXITCODE -ne 0) { throw 'Context check failed.' }
        dotnet ef migrations list --project $api --startup-project $api --context AppDbContext --configuration Release --no-build
        if ($LASTEXITCODE -ne 0) { throw 'Migration listing failed.' }
        dotnet ef database update --project $api --startup-project $api --context AppDbContext --configuration Release --no-build
        if ($LASTEXITCODE -ne 0) { throw 'Migration failed. Inspect partial MySQL DDL before retrying.' }
    }
    dotnet run --project $project -c Release --no-build -- --verify
    if ($LASTEXITCODE -ne 0) { throw 'Real sporthub verification failed; inspect fixture cleanup output.' }
    dotnet ef migrations has-pending-model-changes --project $api --startup-project $api --context AppDbContext --configuration Release --no-build
    if ($LASTEXITCODE -ne 0) { throw 'Pending model changes.' }
}
finally { Pop-Location }
