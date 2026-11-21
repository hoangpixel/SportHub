# Preparation artifact only. No automatic execution or database provisioning.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Configure','ExportSchema','Migrate','RegisterActor','EnableSeed','DisableSeed')][string]$Action,
    [switch]$OwnerApproved,
    [int]$ActorUserId = 0,
    [int]$SportId = 0,
    [string]$ApprovalReference = ''
)
$ErrorActionPreference = 'Stop'
if (!$OwnerApproved) { throw 'BLOCKED: obtain owner approval for this action, then supply -OwnerApproved.' }
$projectPath = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../backend/SportHub.API/SportHub.API/SportHub.API.csproj'))
if (!(Test-Path -LiteralPath $projectPath)) { throw 'API project not found.' }

function Read-PrivatePassword([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { $plain = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer); $secure.Dispose() }
    if ([string]::IsNullOrWhiteSpace($plain)) { throw 'Empty password refused.' }
    return $plain
}
function New-TargetConnection([string]$User, [string]$Password) {
    # DbConnectionStringBuilder safely quotes semicolons/quotes in a supplied password.
    $targetBuilder = New-Object System.Data.Common.DbConnectionStringBuilder
    $targetBuilder['Server'] = 'localhost'; $targetBuilder['Port'] = 3306
    $targetBuilder['Database'] = 'sporthub_manual_test'; $targetBuilder['User ID'] = $User
    $targetBuilder['Password'] = $Password; $targetBuilder['Pooling'] = $false
    $targetBuilder['AllowLoadLocalInfile'] = $false
    return $targetBuilder.ConnectionString
}
function Protect-Diagnostic([string]$Text) {
    $safe = [regex]::Replace($Text, '(?im)^.*(?:password|pwd\s*=|accountkey|sharedaccess|authorization|bearer|jwt.*key|connectionstrings|client_secret|access_token).*$', '[REDACTED sensitive diagnostic line]')
    $safe = [regex]::Replace($safe, '(?i)(https?://)[^\s/@]+:[^\s/@]+@', '$1[REDACTED]@')
    $safe = [regex]::Replace($safe, '(https?://[^\s?]+)\?[^\s]+', '$1?[REDACTED]')
    return $safe.Substring(0, [Math]::Min($safe.Length, 10000))
}
function Invoke-PrivateDotnet([string]$Arguments, [string]$InputJson, [string]$DeployConnection) {
    $start = New-Object Diagnostics.ProcessStartInfo
    $start.FileName = 'dotnet'; $start.Arguments = $Arguments
    $start.UseShellExecute = $false; $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true; $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
    if ($DeployConnection) {
        # Exact named deployment identity/target only, child process only. Never root or API config.
        $start.EnvironmentVariables['ConnectionStrings__DefaultConnection'] = $DeployConnection
        $start.EnvironmentVariables['DOTNET_ENVIRONMENT'] = 'Development'
        $start.EnvironmentVariables['ASPNETCORE_ENVIRONMENT'] = 'Development'
    }
    $process = New-Object Diagnostics.Process; $process.StartInfo = $start
    try {
        [void]$process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
        if ($InputJson) { $process.StandardInput.WriteLine($InputJson) }
        $process.StandardInput.Close(); $process.WaitForExit()
        # Consume privately: do not print/store tool output or provider exceptions containing secrets.
        $outText = $stdout.GetAwaiter().GetResult(); $errText = $stderr.GetAwaiter().GetResult()
        if ($process.ExitCode -ne 0) {
            # Only offline export/build diagnostics are exposed; secret-store operations stay private.
            $detail = ''
            if ($Action -eq 'ExportSchema') { $detail = Protect-Diagnostic ($outText + "`n" + $errText) }
            throw ("BLOCKED: dotnet exit code " + $process.ExitCode + ". " + $detail)
        }
    }
    finally { $process.Dispose(); $start.EnvironmentVariables.Remove('ConnectionStrings__DefaultConnection') }
}
function Set-PrivateSecrets([hashtable]$Values) {
    # dotnet user-secrets set accepts flattened JSON on stdin, merges existing keys.
    $json = $Values | ConvertTo-Json -Depth 4 -Compress
    Invoke-PrivateDotnet ('user-secrets set --project "' + $projectPath + '"') $json ''
}

switch ($Action) {
    'Configure' {
        $dbPassword = Read-PrivatePassword 'Private password returned for sporthub_manual_demo (not deploy/root)'
        $demoPassword = Read-PrivatePassword 'Owner-chosen demo login password for all 20 users (12..100 characters)'
        if ($demoPassword.Length -lt 12 -or $demoPassword.Length -gt 100) { throw 'Use a 12..100-character demo secret.' }
        $bytes = New-Object byte[] 64; $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
        try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
        $values = @{
            'ConnectionStrings:DefaultConnection' = (New-TargetConnection 'sporthub_manual_demo' $dbPassword)
            'Jwt:Key' = [Convert]::ToBase64String($bytes)
            'Jwt:Issuer' = 'SportHub.API'; 'Jwt:Audience' = 'SportHub.Client'
            'AzureStorage:ConnectionString' = ''
            'DemoSeed2026:Enabled' = 'false'; 'DemoSeed2026:OwnerApproval' = ''
            'DemoSeed2026:SeasonDurationMinutes' = '360'
            'RankSeasons:Finalization:Mode' = 'Disabled'
            'RankSeasons:LifecycleScheduler:Enabled' = 'false'
            'Cors:AllowedOrigins:0' = 'http://localhost:5173'
        }
        foreach ($i in 1..20) { $values[('DemoSeed2026:Passwords:user{0:00}' -f $i)] = $demoPassword }
        try { Set-PrivateSecrets $values } finally { $dbPassword = $null; $demoPassword = $null; $values.Clear(); [Array]::Clear($bytes,0,$bytes.Length) }
        Write-Host 'Development User Secrets configured; duration=360, demo opt-in OFF, scheduler/finalization Disabled. No database connection.'
    }
    'Migrate' {
        throw 'BLOCKED: log_bin=1/trust=0 requires separately authorized one-time DBA deployment. Use ExportSchema for offline SQL preparation, not database update.'
    }
    'ExportSchema' {
        $directory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../.local-database/manual-sandbox-schema'))
        [void][IO.Directory]::CreateDirectory($directory)
        $output = Join-Path $directory '17-ef.sql'
        if (Test-Path -LiteralPath $output) { throw 'Existing schema export: stop/review; do not overwrite previous evidence.' }
        $versionProcess = & dotnet ef --version
        if ($LASTEXITCODE -ne 0 -or ($versionProcess -join ' ') -notmatch '\b10\.0\.\d+\b') {
            throw 'BLOCKED: a compatible dotnet-ef 10.0.x tool is required; no exact patch pin.'
        }
        # Cached assets only: fail with useful build diagnostics instead of implicit EF restore.
        Invoke-PrivateDotnet ('build "' + $projectPath + '" --configuration Release --no-restore --verbosity minimal') '' ''
        Invoke-PrivateDotnet ('ef migrations script 0 20261117102249_AddRankSeasonFinalizationAudit --no-build --configuration Release --context AppDbContext --project "' + $projectPath + '" --startup-project "' + $projectPath + '" --output "' + $output + '" -- --offline-schema') '' ''
        Write-Host 'SQL exported only. Review 17 migrations and trigger command boundaries before manual DBA deployment. No database update requested.'
    }
    'RegisterActor' {
        $password = Read-PrivatePassword 'Choose private manual_manager login password (12..100 characters)'
        if ($password.Length -lt 12 -or $password.Length -gt 100) { throw 'Use 12..100 characters.' }
        try {
            $body = @{username='manual_manager';email='manual_manager@example.com';fullName='Manual Sandbox Manager';password=$password} | ConvertTo-Json -Compress
            try { $registered = Invoke-RestMethod -Method Post -Uri 'http://localhost:5170/api/auth/register' -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) }
            catch { throw 'BLOCKED: actor registration failed. Do not replay/adopt an existing account; review exact sandbox API state privately.' }
            if ($registered.username -ne 'manual_manager' -or [int]$registered.id -le 0) { throw 'Unexpected registration response.' }
            Write-Host ('Registered USER actor. Record exact ActorUserId=' + [int]$registered.id + '; no management grant assigned yet.')
        }
        finally { $password = $null; $body = $null }
    }
    'EnableSeed' {
        if ($ActorUserId -le 0 -or $SportId -le 0 -or [string]::IsNullOrWhiteSpace($ApprovalReference)) { throw 'Exact reviewed IDs and approval reference required.' }
        $registryDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../.local-database/manual-functional-sandbox'))
        # Do not create a new directory to bypass any earlier/UNKNOWN registry.
        [void][IO.Directory]::CreateDirectory($registryDirectory)
        Set-PrivateSecrets @{
            'DemoSeed2026:Enabled'='true'
            'DemoSeed2026:OwnerApproval'='I_AUTHORIZE_DEMO_2026_WRITES_TO_sporthub_manual_test'
            'DemoSeed2026:ApprovalReference'=$ApprovalReference
            'DemoSeed2026:ActorUserId'=[string]$ActorUserId; 'DemoSeed2026:SportId'=[string]$SportId
            'DemoSeed2026:JournalDirectory'=$registryDirectory; 'DemoSeed2026:SeasonDurationMinutes'='360'
        }
        Write-Host 'Demo opt-in configured for reviewed IDs. Seeder has NOT run.'
    }
    'DisableSeed' {
        Set-PrivateSecrets @{'DemoSeed2026:Enabled'='false';'DemoSeed2026:OwnerApproval'=''}
        Write-Host 'Demo opt-in OFF. No database connection.'
    }
}
