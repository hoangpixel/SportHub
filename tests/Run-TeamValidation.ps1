param([string]$MySqlHome = 'C:\Program Files\MySQL\MySQL Server 8.0')
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$run = Join-Path $repo ('.local-database/team-validation-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$oldAppData = $env:APPDATA
$oldConnection = $env:SPORTHUB_TEST_MYSQL
$oldFrontend = $env:SPORTHUB_RUN_FRONTEND_E2E
$server = $null
$exitCode = 1
function Invoke-Logged([string]$File, [string[]]$Arguments, [string]$Name) {
    $saved = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $File @Arguments *> (Join-Path $run $Name)
        if ($LASTEXITCODE -ne 0) { throw "$File failed ($LASTEXITCODE); see $run/$Name" }
    } finally { $ErrorActionPreference = $saved }
}
Push-Location $repo
try {
    $env:APPDATA = Join-Path $run 'appdata'
    $env:NUGET_ENHANCED_MAX_NETWORK_TRY_COUNT = '1'
    $path = $run.Replace('\','/')
    $props = Join-Path $run 'OutputPaths.props'
    @"
<Project><PropertyGroup>
<BaseIntermediateOutputPath>$path/obj/`$(MSBuildProjectName)/</BaseIntermediateOutputPath>
<MSBuildProjectExtensionsPath>`$(BaseIntermediateOutputPath)</MSBuildProjectExtensionsPath>
<BaseOutputPath>$path/bin/`$(MSBuildProjectName)/</BaseOutputPath>
<DefaultItemExcludes>`$(DefaultItemExcludes);**/bin/**;**/obj/**</DefaultItemExcludes>
</PropertyGroup></Project>
"@ | Set-Content -Encoding UTF8 -LiteralPath $props
    $project = 'tests/SportHub.ModuleTests/SportHub.ModuleTests.csproj'
    $buildArgs = @("-p:DirectoryBuildPropsPath=$props")
    Invoke-Logged 'dotnet' (@('restore',$project,'--force','--configfile','tests/NuGet.Release.config','--disable-parallel') + $buildArgs) 'restore.log'
    $assets = Get-Content (Join-Path $run 'obj/SportHub.API/project.assets.json') -Raw | ConvertFrom-Json
    if ('Swashbuckle.AspNetCore/10.3.0' -notin $assets.libraries.PSObject.Properties.Name) { throw 'Swagger version mismatch: official 10.3.0 required.' }
    Invoke-Logged 'dotnet' (@('build',$project,'--no-restore','--configuration','Release') + $buildArgs) 'build.log'
    $data = Join-Path $run 'mysql'
    New-Item -ItemType Directory -Path $data | Out-Null
    Invoke-Logged (Join-Path $MySqlHome 'bin/mysqld.exe') @('--no-defaults','--initialize-insecure',"--basedir=$MySqlHome","--datadir=$data",'--console') 'mysql-initialize.log'
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
    $serverArgs = @('--no-defaults',('--basedir="'+$MySqlHome+'"'),('--datadir="'+$data+'"'),"--port=$port",'--bind-address=127.0.0.1','--mysqlx=0','--skip-log-bin','--console')
    $server = Start-Process (Join-Path $MySqlHome 'bin/mysqld.exe') -ArgumentList $serverArgs -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'mysql.stdout.log') -RedirectStandardError (Join-Path $run 'mysql.stderr.log')
    $ready = $false
    for ($i = 0; $i -lt 150; $i++) {
        if ($server.HasExited) { throw 'Isolated MySQL exited; see mysql.stderr.log.' }
        $client = [Net.Sockets.TcpClient]::new()
        try { $client.Connect('127.0.0.1',$port); $ready=$true; break } catch { Start-Sleep -Milliseconds 100 } finally { $client.Dispose() }
    }
    if (!$ready) { throw 'Isolated MySQL readiness timeout.' }
    # This connection refers exclusively to the server started above; never read appsettings credentials.
    $env:SPORTHUB_TEST_MYSQL = "Server=127.0.0.1;Port=$port;User=root;Password=;"
    $env:SPORTHUB_RUN_FRONTEND_E2E = '1'
    $runner = Join-Path $run 'bin/SportHub.ModuleTests/Release/net10.0/SportHub.ModuleTests.dll'
    Get-FileHash -Algorithm SHA256 $runner,(Join-Path (Split-Path $runner -Parent) 'SportHub.API.dll') | Format-List | Out-File (Join-Path $run 'assembly-hashes.log')
    Invoke-Logged 'dotnet' @($runner) 'backend-tests.log'
    Push-Location frontend/sporthub-user
    try { Invoke-Logged 'npm.cmd' @('test') 'frontend-tests.log'; Invoke-Logged 'npm.cmd' @('run','build') 'frontend-build.log' } finally { Pop-Location }
    Write-Output "TEAM_VALIDATION_PASS: new official Release build, isolated MySQL, backend/frontend checks. Logs: $run"
    $exitCode = 0
} catch { Write-Output $_.Exception.Message } finally {
    if ($server -and !$server.HasExited) {
        & (Join-Path $MySqlHome 'bin/mysqladmin.exe') --no-defaults -h 127.0.0.1 "--port=$port" -u root shutdown
        if (!$server.WaitForExit(5000)) { $server.Kill() }
    }
    if ($server) { $server.Dispose() }
    $env:APPDATA = $oldAppData
    $env:SPORTHUB_TEST_MYSQL = $oldConnection
    $env:SPORTHUB_RUN_FRONTEND_E2E = $oldFrontend
    Pop-Location
    if ($exitCode -ne 0) { Write-Output "TEAM_VALIDATION_NOT_PASSED. Logs: $run" }
}
exit $exitCode
