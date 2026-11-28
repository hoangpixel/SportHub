param(
    [string]$MySqlHome = 'C:\Program Files\MySQL\MySQL Server 9.6',
    [switch]$KeepServer
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$run = Join-Path $repo ('.local-database/recurring-booking-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$server = $null; $api = $null; $frontend = $null; $success = $false
$saved = @{}
foreach ($name in @('APPDATA','SPORTHUB_RECURRING_TEST_MYSQL','SPORTHUB_RECURRING_API_URL','ASPNETCORE_ENVIRONMENT','ASPNETCORE_URLS','ConnectionStrings__DefaultConnection','Jwt__Key','Jwt__Issuer','Jwt__Audience','Cors__AllowedOrigins__0','VITE_API_BASE_URL')) {
    $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}
function Free-Port {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop(); return $port
}
function Invoke-Logged([string]$File, [string[]]$Arguments, [string]$Name) {
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        & $File @Arguments *> (Join-Path $run $Name)
        if ($LASTEXITCODE -ne 0) { throw "$File failed ($LASTEXITCODE); see $run/$Name" }
    } finally { $ErrorActionPreference = $previous }
}
Push-Location $repo
try {
    $env:APPDATA = Join-Path $run 'appdata'
    $props = Join-Path $run 'TestPaths.props'
    $artifact = $run.Replace('\','/')
    $propertiesXml = @'
<Project><PropertyGroup>
<BaseIntermediateOutputPath>__ARTIFACT__/obj/$(MSBuildProjectName)/</BaseIntermediateOutputPath>
<MSBuildProjectExtensionsPath>$(BaseIntermediateOutputPath)</MSBuildProjectExtensionsPath>
<BaseOutputPath>__ARTIFACT__/bin/$(MSBuildProjectName)/</BaseOutputPath>
<DefaultItemExcludes>$(DefaultItemExcludes);**/bin/**;**/obj/**</DefaultItemExcludes>
</PropertyGroup></Project>
'@
    $propertiesXml.Replace('__ARTIFACT__', $artifact) | Set-Content -Encoding UTF8 $props
    $buildProperties = @("-p:DirectoryBuildPropsPath=$props")
    Invoke-Logged 'dotnet' (@('restore','SportHub.sln','--ignore-failed-sources','-v','minimal') + $buildProperties) 'restore.log'
    Invoke-Logged 'dotnet' (@('build','SportHub.sln','--no-restore','-v','minimal') + $buildProperties) 'backend-build.log'
    $data = Join-Path $run 'mysql'
    New-Item -ItemType Directory -Path $data | Out-Null
    Invoke-Logged (Join-Path $MySqlHome 'bin/mysqld.exe') @('--no-defaults','--initialize-insecure',"--basedir=$MySqlHome","--datadir=$data",'--console') 'mysql-initialize.log'
    $port = Free-Port
    $server = Start-Process (Join-Path $MySqlHome 'bin/mysqld.exe') -ArgumentList @('--no-defaults',('--basedir="'+$MySqlHome+'"'),('--datadir="'+$data+'"'),"--port=$port",'--bind-address=127.0.0.1','--mysqlx=0','--skip-log-bin','--console') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'mysql.stdout.log') -RedirectStandardError (Join-Path $run 'mysql.stderr.log')
    for ($attempt = 0; $attempt -lt 100; $attempt++) {
        if ($server.HasExited) { throw 'Isolated MySQL exited.' }
        $client = [Net.Sockets.TcpClient]::new()
        try { $client.Connect('127.0.0.1',$port); break } catch { Start-Sleep -Milliseconds 100 } finally { $client.Dispose() }
    }
    $database = 'sporthub_recurring_verify_' + [Guid]::NewGuid().ToString('N')
    Invoke-Logged (Join-Path $MySqlHome 'bin/mysql.exe') @('--no-defaults','-h','127.0.0.1',"--port=$port",'-u','root','-e',"CREATE DATABASE $database CHARACTER SET utf8mb4") 'create-database.log'
    $env:SPORTHUB_RECURRING_TEST_MYSQL = "Server=127.0.0.1;Port=$port;Database=$database;User=root;Password=;"
    Invoke-Logged 'dotnet' (@('test','backend/SportHub.API.Tests/SportHub.API.Tests.csproj','--no-build','--no-restore','--filter','FullyQualifiedName~RecurringBookingReadinessMySqlTests','--logger','trx','--results-directory',$run,'-v','normal') + $buildProperties) 'weekly-mysql-tests.log'
    Invoke-Logged 'dotnet' (@('test','backend/SportHub.API.Tests/SportHub.API.Tests.csproj','--no-build','--no-restore','--filter','FullyQualifiedName!~RecurringBookingReadinessMySqlTests','--logger','trx','--results-directory',$run,'-v','normal') + $buildProperties) 'backend-regression.log'
    $apiPort = Free-Port; $frontendPort = Free-Port
    $env:ConnectionStrings__DefaultConnection = $env:SPORTHUB_RECURRING_TEST_MYSQL
    $env:ASPNETCORE_ENVIRONMENT = 'Testing'; $env:ASPNETCORE_URLS = "http://127.0.0.1:$apiPort"
    $env:Jwt__Key = 'Isolated-Weekly-Verification-Key-2026-Only-Not-For-Production'
    $env:Jwt__Issuer = 'SportHub.API'; $env:Jwt__Audience = 'SportHub.Client'
    $env:Cors__AllowedOrigins__0 = "http://127.0.0.1:$frontendPort"
    $api = Start-Process dotnet -ArgumentList (Join-Path $run 'bin/SportHub.API/Debug/net10.0/SportHub.API.dll') -WorkingDirectory (Join-Path $repo 'backend/SportHub.API/SportHub.API') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'api.stdout.log') -RedirectStandardError (Join-Path $run 'api.stderr.log')
    $env:SPORTHUB_RECURRING_API_URL = "http://127.0.0.1:$apiPort/api"
    $ready = $false
    for ($attempt = 0; $attempt -lt 100; $attempt++) {
        if ($api.HasExited) { throw 'Test API exited.' }
        try { $null = Invoke-RestMethod "$env:SPORTHUB_RECURRING_API_URL/sports"; $ready = $true; break } catch { Start-Sleep -Milliseconds 200 }
    }
    if (!$ready) { throw 'Test API readiness timeout.' }
    Invoke-Logged 'node' @('frontend/sporthub-user/tests/recurring-booking-api.e2e.mjs') 'weekly-http.log'
    $sql = "SELECT c.name,COUNT(d.Id) AS details FROM courts c LEFT JOIN BookingDetails d ON d.CourtId=c.id GROUP BY c.id,c.name ORDER BY c.id; SELECT COUNT(*) AS bookings FROM Bookings;"
    Invoke-Logged (Join-Path $MySqlHome 'bin/mysql.exe') @('--no-defaults','-h','127.0.0.1',"--port=$port",'-u','root',"--database=$database",'--batch','-e',$sql) 'saved-bookings.log'
    Push-Location frontend/sporthub-user
    try { Invoke-Logged 'npm.cmd' @('test') 'frontend-tests.log'; Invoke-Logged 'npm.cmd' @('run','build') 'frontend-build.log' } finally { Pop-Location }
    $env:VITE_API_BASE_URL = $env:SPORTHUB_RECURRING_API_URL
    $frontend = Start-Process node -ArgumentList @('node_modules/vite/bin/vite.js','--host','127.0.0.1','--port',"$frontendPort",'--strictPort') -WorkingDirectory (Join-Path $repo 'frontend/sporthub-user') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'vite.stdout.log') -RedirectStandardError (Join-Path $run 'vite.stderr.log')
    @{ run=$run; database=$database; mysqlPort=$port; mysqlPid=$server.Id; apiPort=$apiPort; apiPid=$api.Id; frontendPort=$frontendPort; frontendPid=$frontend.Id } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $run 'verification.json')
    $success = $true
    Get-Content (Join-Path $run 'weekly-http.log')
    Write-Output "RECURRING_READINESS_VALIDATION_PASS. Logs: $run"
} finally {
    if (!$KeepServer -or !$success) {
        if ($frontend -and !$frontend.HasExited) { Stop-Process -Id $frontend.Id }
        if ($api -and !$api.HasExited) { Stop-Process -Id $api.Id }
        if ($server -and !$server.HasExited) {
            & (Join-Path $MySqlHome 'bin/mysqladmin.exe') --no-defaults -h 127.0.0.1 "--port=$port" -u root shutdown
            if (!$server.WaitForExit(5000)) { $server.Kill() }
        }
    }
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    Pop-Location
}
