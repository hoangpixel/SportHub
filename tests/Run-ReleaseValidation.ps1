param(
    [switch]$StartIsolatedMySql,
    [string]$MySqlHome = 'C:\Program Files\MySQL\MySQL Server 8.0'
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$runRoot = Join-Path $repoRoot ('.local-database/release-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runRoot | Out-Null
$previousAppData = $env:APPDATA
$previousConnection = $env:SPORTHUB_TEST_MYSQL
$previousFrontendE2E = $env:SPORTHUB_RUN_FRONTEND_E2E
$server = $null
$exitCode = 1
function Invoke-Logged([string]$File, [string[]]$Arguments, [string]$Log) {
    # Windows PowerShell 5 turns native stderr warnings into ErrorRecords. Judge
    # native commands by exit code, so a successful Vite build warning is not a failure.
    $command = Get-Command $File -ErrorAction Stop
    $savedPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $command.Source @Arguments *> $Log
        return $LASTEXITCODE
    } finally { $ErrorActionPreference = $savedPreference }
}
Push-Location $repoRoot
try {
    $env:APPDATA = Join-Path $runRoot 'appdata'
    [xml]$project = Get-Content backend/SportHub.API/SportHub.API/SportHub.API.csproj
    $swagger = $project.Project.ItemGroup.PackageReference | Where-Object Include -eq 'Swashbuckle.AspNetCore'
    if ($swagger.Version -ne '10.3.0') { throw 'Expected official Swashbuckle.AspNetCore 10.3.0. No version override is permitted.' }
    try {
        $versions = Invoke-RestMethod -Uri 'https://api.nuget.org/v3-flatcontainer/swashbuckle.aspnetcore/index.json' -TimeoutSec 15
        if ('10.3.0' -notin $versions.versions) { throw 'Required version absent from NuGet metadata.' }
        'Official NuGet metadata includes 10.3.0.' | Set-Content (Join-Path $runRoot 'package-check.log')
    } catch {
        ('Metadata check unavailable: ' + $_.Exception.Message) | Set-Content (Join-Path $runRoot 'package-check.log')
        Write-Warning 'NuGet metadata unavailable; attempting official restore for the definitive build result.'
    }
    # Only output/obj paths change. Package versions and targets are not overridden.
    $props = Join-Path $runRoot 'ReleasePaths.props'
    $artifactPath = $runRoot.Replace('\','/')
    @"
<Project><PropertyGroup>
<BaseIntermediateOutputPath>$artifactPath/obj/`$(MSBuildProjectName)/</BaseIntermediateOutputPath>
<MSBuildProjectExtensionsPath>`$(BaseIntermediateOutputPath)</MSBuildProjectExtensionsPath>
<BaseOutputPath>$artifactPath/bin/`$(MSBuildProjectName)/</BaseOutputPath>
<DefaultItemExcludes>`$(DefaultItemExcludes);**/bin/**;**/obj/**</DefaultItemExcludes>
</PropertyGroup></Project>
"@ | Set-Content -Encoding UTF8 $props
    $buildArgs = @("-p:DirectoryBuildPropsPath=$props", "-p:RestorePackagesPath=$repoRoot/.local-database/official-packages")
    $restoreResult = Invoke-Logged 'dotnet' (@('restore','SportHub.sln','--force','--configfile',(Join-Path $PSScriptRoot 'NuGet.Release.config')) + $buildArgs) (Join-Path $runRoot 'restore.log')
    if ($restoreResult -ne 0) {
        Write-Output "BLOCKED_BY_ENVIRONMENT: official restore failed. Inspect $runRoot/restore.log (network/config/package availability); no cached binary will run."
        return
    }
    $assets = Get-Content (Join-Path $runRoot 'obj/SportHub.API/project.assets.json') -Raw | ConvertFrom-Json
    if ('Swashbuckle.AspNetCore/10.3.0' -notin $assets.libraries.PSObject.Properties.Name) { throw 'Official dependency resolution mismatch.' }
    $buildResult = Invoke-Logged 'dotnet' (@('build','SportHub.sln','--configuration','Release','--no-restore') + $buildArgs) (Join-Path $runRoot 'build.log')
    if ($buildResult -ne 0) { throw "BUILD_FAILED: see $runRoot/build.log" }
    if ($StartIsolatedMySql) {
        $data = Join-Path $runRoot 'mysql'
        New-Item -ItemType Directory -Path $data | Out-Null
        & (Join-Path $MySqlHome 'bin/mysqld.exe') --no-defaults --initialize-insecure "--basedir=$MySqlHome" "--datadir=$data" --console
        if ($LASTEXITCODE -ne 0) { throw 'MySQL fixture initialization failed.' }
        $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
        $serverArgs = @('--no-defaults', ('--basedir="'+$MySqlHome+'"'), ('--datadir="'+$data+'"'), "--port=$port", '--bind-address=127.0.0.1', '--mysqlx=0', '--skip-log-bin', '--console')
        $server = Start-Process (Join-Path $MySqlHome 'bin/mysqld.exe') -ArgumentList $serverArgs -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runRoot 'mysql.stdout.log') -RedirectStandardError (Join-Path $runRoot 'mysql.stderr.log')
        $ready = $false
        for ($i=0; $i -lt 100; $i++) {
            if ($server.HasExited) { throw 'Fixture MySQL exited.' }
            $client = [Net.Sockets.TcpClient]::new()
            try { $client.Connect('127.0.0.1',$port); $ready=$true; break } catch { Start-Sleep -Milliseconds 100 } finally { $client.Dispose() }
        }
        if (!$ready) { throw 'Fixture MySQL timeout.' }
        $env:SPORTHUB_TEST_MYSQL = "Server=127.0.0.1;Port=$port;User=root;Password=;"
    } elseif (!$env:SPORTHUB_TEST_MYSQL) {
        throw 'Use -StartIsolatedMySql or configure a dedicated test MySQL connection in SPORTHUB_TEST_MYSQL.'
    }
    $runner = Join-Path $runRoot 'bin/SportHub.ModuleTests/Release/net10.0/SportHub.ModuleTests.dll'
    $apiDll = Join-Path (Split-Path $runner -Parent) 'SportHub.API.dll'
    Get-FileHash -Algorithm SHA256 $apiDll,$runner | Format-List | Out-File (Join-Path $runRoot 'assembly-hashes.log')
    $env:SPORTHUB_RUN_FRONTEND_E2E = '1'
    $testResult = Invoke-Logged 'dotnet' @($runner) (Join-Path $runRoot 'backend-tests.log')
    if ($testResult -ne 0) { throw "TEST_FAILED: see $runRoot/backend-tests.log" }
    Push-Location frontend/sporthub-user
    try {
        if ((Invoke-Logged 'npm.cmd' @('test') (Join-Path $runRoot 'frontend-tests.log')) -ne 0) { throw 'Frontend tests failed.' }
        if ((Invoke-Logged 'npm.cmd' @('run','build') (Join-Path $runRoot 'frontend-build.log')) -ne 0) { throw 'Frontend build failed.' }
    } finally { Pop-Location }
    Write-Output "RELEASE_VALIDATION_PASS: official 10.3.0, fresh Release DLLs, backend and frontend checks. Logs: $runRoot"
    $exitCode = 0
} catch {
    Write-Output $_.Exception.Message
    $exitCode = 1
} finally {
    if ($server -and !$server.HasExited) {
        & (Join-Path $MySqlHome 'bin/mysqladmin.exe') --no-defaults -h 127.0.0.1 "--port=$port" -u root shutdown
        if (!$server.WaitForExit(5000)) { $server.Kill() }
    }
    if ($server) { $server.Dispose() }
    $env:APPDATA = $previousAppData
    $env:SPORTHUB_TEST_MYSQL = $previousConnection
    $env:SPORTHUB_RUN_FRONTEND_E2E = $previousFrontendE2E
    Pop-Location
    if ($exitCode -ne 0) { Write-Output "RELEASE_VALIDATION_NOT_PASSED. Logs: $runRoot" }
    exit $exitCode
}
