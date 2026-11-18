param(
    [string]$MySqlHome = 'C:\Program Files\MySQL\MySQL Server 9.6',
    [switch]$KeepServer
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$run = Join-Path $repo ('.local-database/tournament-validation-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$server = $null
$api = $null
$saved = @{}
foreach ($name in @('APPDATA','SPORTHUB_TOURNAMENT_TEST_MYSQL','SPORTHUB_TOURNAMENT_API_URL','ASPNETCORE_ENVIRONMENT','ASPNETCORE_URLS','ConnectionStrings__DefaultConnection','Jwt__Key','Jwt__Issuer','Jwt__Audience')) { $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
function Free-Port {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
    return $port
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
$success = $false
try {
    $env:APPDATA = Join-Path $run 'appdata'
    Invoke-Logged 'dotnet' @('build','SportHub.sln','--no-restore','-v','minimal') 'backend-build.log'
    $data = Join-Path $run 'mysql'
    New-Item -ItemType Directory -Path $data | Out-Null
    Invoke-Logged (Join-Path $MySqlHome 'bin/mysqld.exe') @('--no-defaults','--initialize-insecure',"--basedir=$MySqlHome","--datadir=$data",'--console') 'mysql-initialize.log'
    $port = Free-Port
    $serverArgs = @('--no-defaults',('--basedir="'+$MySqlHome+'"'),('--datadir="'+$data+'"'),"--port=$port",'--bind-address=127.0.0.1','--mysqlx=0','--skip-log-bin','--console')
    $server = Start-Process (Join-Path $MySqlHome 'bin/mysqld.exe') -ArgumentList $serverArgs -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'mysql.stdout.log') -RedirectStandardError (Join-Path $run 'mysql.stderr.log')
    $ready = $false
    for ($attempt = 0; $attempt -lt 150; $attempt++) {
        if ($server.HasExited) { throw 'Isolated MySQL exited; inspect mysql.stderr.log.' }
        $client = [Net.Sockets.TcpClient]::new()
        try { $client.Connect('127.0.0.1',$port); $ready = $true; break } catch { Start-Sleep -Milliseconds 100 } finally { $client.Dispose() }
    }
    if (!$ready) { throw 'Isolated MySQL readiness timeout.' }
    $database = 'sporthub_tournament_verify_' + [Guid]::NewGuid().ToString('N')
    if ($database -notmatch '^sporthub_tournament_verify_[a-f0-9]{32}$') { throw 'Unsafe database name.' }
    Invoke-Logged (Join-Path $MySqlHome 'bin/mysql.exe') @('--no-defaults','-h','127.0.0.1',"--port=$port",'-u','root','-e',"CREATE DATABASE $database CHARACTER SET utf8mb4") 'create-database.log'
    $env:SPORTHUB_TOURNAMENT_TEST_MYSQL = "Server=127.0.0.1;Port=$port;Database=$database;User=root;Password=;"
    Invoke-Logged 'dotnet' @('test','backend/SportHub.API.Tests/SportHub.API.Tests.csproj','--no-build','--no-restore','--logger','trx', '--results-directory', $run, '-v','normal') 'backend-tests.log'
    $apiPort = Free-Port
    $env:ConnectionStrings__DefaultConnection = $env:SPORTHUB_TOURNAMENT_TEST_MYSQL
    $env:ASPNETCORE_ENVIRONMENT = 'Testing'
    $env:ASPNETCORE_URLS = "http://127.0.0.1:$apiPort"
    $env:Jwt__Key = 'Isolated-Tournament-Verification-Key-2026-Only-Not-For-Production'
    $env:Jwt__Issuer = 'SportHub.API'
    $env:Jwt__Audience = 'SportHub.Client'
    $api = Start-Process 'dotnet' -ArgumentList @('run','--no-build','--no-launch-profile','--project','backend/SportHub.API/SportHub.API') -WorkingDirectory $repo -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $run 'api.stdout.log') -RedirectStandardError (Join-Path $run 'api.stderr.log')
    $env:SPORTHUB_TOURNAMENT_API_URL = "http://127.0.0.1:$apiPort/api"
    $ready = $false
    for ($attempt = 0; $attempt -lt 100; $attempt++) {
        if ($api.HasExited) { throw 'Test API exited; inspect api logs.' }
        try { $null = Invoke-RestMethod "$env:SPORTHUB_TOURNAMENT_API_URL/sports"; $ready = $true; break } catch { Start-Sleep -Milliseconds 200 }
    }
    if (!$ready) { throw 'Test API readiness timeout.' }
    Invoke-Logged 'node' @('frontend/sporthub-user/tests/tournament-api.e2e.mjs') 'tournament-http.log'
    Push-Location frontend/sporthub-user
    try { Invoke-Logged 'npm.cmd' @('test') 'frontend-tests.log'; Invoke-Logged 'npm.cmd' @('run','build') 'frontend-build.log' } finally { Pop-Location }
    @{ database = $database; mysqlPort = $port; mysqlPid = $server.Id; apiPort = $apiPort; apiPid = $api.Id; run = $run } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $run 'verification.json')
    $success = $true
    Get-Content (Join-Path $run 'tournament-http.log')
    Write-Output "TOURNAMENT_VALIDATION_PASS. Logs: $run"
} finally {
    if (!$KeepServer -or !$success) {
        if ($api -and !$api.HasExited) { & taskkill.exe /PID $api.Id /T /F | Out-Null }
        if ($server -and !$server.HasExited) {
            & (Join-Path $MySqlHome 'bin/mysqladmin.exe') --no-defaults -h 127.0.0.1 "--port=$port" -u root shutdown
            if (!$server.WaitForExit(5000)) { $server.Kill() }
        }
    }
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
    Pop-Location
}
