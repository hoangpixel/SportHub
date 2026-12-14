[CmdletBinding()]
param(
    [ValidateRange(1, 65535)][int]$ApiPort = 5170,
    [ValidateRange(1, 65535)][int]$FrontendPort = 5173,
    [ValidateRange(1, 65535)][int]$OllamaPort = 11434,
    [ValidateNotNullOrEmpty()][string]$Model = 'qwen3:4b'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$apiDirectory = Join-Path $root 'backend/SportHub.API/SportHub.API'
$frontendDirectory = Join-Path $root 'frontend/sporthub-user'
$portableOllama = Join-Path $root '.tmp/assistant-ollama'
$portableExecutable = Join-Path $portableOllama 'ollama.exe'
$runDirectory = Join-Path $root ".tmp/sporthub-local/$ApiPort"
$apiUrl = "http://localhost:$ApiPort"
$frontendUrl = "http://localhost:$FrontendPort"
$ollamaAddress = "127.0.0.1:$OllamaPort"
$ollamaUrl = "http://$ollamaAddress"
$started = [ordered]@{}

$provider = $env:Ai__Provider
$dotEnv = Join-Path $apiDirectory '.env'
if (!$provider -and (Test-Path -LiteralPath $dotEnv)) {
    $providerLine = Select-String -LiteralPath $dotEnv -Pattern '^\s*Ai(__|:)Provider\s*=' | Select-Object -Last 1
    if ($providerLine) { $provider = ($providerLine.Line -split '=', 2)[1].Trim().Trim([char[]]@('"', "'")) }
}
if (!$provider) { $provider = 'Ollama' }
if ($provider -notin @('Gemini', 'Ollama')) { throw 'Ai__Provider must be Gemini or Ollama.' }

if ($ApiPort -eq $FrontendPort -or ($provider -eq 'Ollama' -and $OllamaPort -in @($ApiPort, $FrontendPort))) {
    throw 'The active local services require different ports.'
}

function Get-LocalJson($Url) {
    try { Invoke-RestMethod -Uri $Url -TimeoutSec 2 } catch { $null }
}

$ollamaReady = { (Get-LocalJson "$ollamaUrl/api/version").version -is [string] }
$apiReady = { (Get-LocalJson "$apiUrl/api/assistant/status").enabled -is [bool] }
$frontendReady = {
    try {
        (Invoke-WebRequest -UseBasicParsing -Uri "$frontendUrl/" -TimeoutSec 2).Content -match '<title>\s*SportHub\b'
    } catch {
        $false
    }
}

function Assert-FreePort($Port, $Name) {
    if (Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue) {
        throw "$Name could not start. Port $Port has a listener that did not pass the readiness check."
    }
}

function Start-LocalProcess([string]$Name, [string]$Executable, [string]$Arguments, [string]$Directory, [hashtable]$Variables) {
    New-Item -ItemType Directory -Force -Path $runDirectory | Out-Null
    $launch = @{
        FilePath = $Executable
        ArgumentList = $Arguments
        WorkingDirectory = $Directory
        RedirectStandardOutput = Join-Path $runDirectory "$Name.log"
        RedirectStandardError = Join-Path $runDirectory "$Name.error.log"
        PassThru = $true
        WindowStyle = 'Hidden'
    }
    $previous = @{}
    try {
        foreach ($key in $Variables.Keys) {
            $previous[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
            [Environment]::SetEnvironmentVariable($key, $Variables[$key], 'Process')
        }
        $started[$Name] = Start-Process @launch
    } finally {
        foreach ($key in $previous.Keys) {
            if ($null -eq $previous[$key]) {
                [Environment]::SetEnvironmentVariable($key, [NullString]::Value, 'Process')
            } else {
                [Environment]::SetEnvironmentVariable($key, $previous[$key], 'Process')
            }
        }
    }
}

function Wait-ForLocalService($Name, $Port, $Ready) {
    $process = $started[$Name]
    $timer = [Diagnostics.Stopwatch]::StartNew()
    do {
        $healthy = & $Ready
        if ($process.HasExited) {
            if ($healthy) {
                $started.Remove($Name)
                Write-Host "Using existing $Name on port $Port after a concurrent start."
                return $false
            }
            throw "$Name exited during startup (code $($process.ExitCode)). See $(Join-Path $runDirectory "$Name.error.log")."
        }
        if ($healthy) {
            $listeners = @(Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue |
                Where-Object LocalAddress -in @('127.0.0.1', '::1', '0.0.0.0', '::'))
            if ($listeners.Count -and !($listeners | Where-Object OwningProcess -ne $process.Id)) {
                return $true
            }
        }
        Start-Sleep -Milliseconds 500
    } while ($timer.Elapsed.TotalSeconds -lt 45)
    throw "$Name did not become ready. See $runDirectory."
}

function Start-LocalOllama {
    if (& $ollamaReady) {
        Write-Host "Using existing Ollama at $ollamaUrl"
    } else {
        Assert-FreePort $OllamaPort 'Ollama'
        $ollama = (Get-Command ollama.exe -CommandType Application -ErrorAction SilentlyContinue |
            Select-Object -First 1).Source
        if (!$ollama) {
            $ollama = @(
                (Join-Path $env:LOCALAPPDATA 'Programs/Ollama/ollama.exe')
                $portableExecutable
            ) | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
        }
        if (!$ollama) { throw 'Ollama was not found. Install Ollama for Windows and run this command again.' }

        $variables = @{ OLLAMA_HOST = $ollamaAddress; OLLAMA_NO_CLOUD = '1' }
        $portableModels = Join-Path $portableOllama 'models'
        if ($ollama -eq $portableExecutable -and !$env:OLLAMA_MODELS -and (Test-Path -LiteralPath $portableModels -PathType Container)) {
            $variables.OLLAMA_MODELS = $portableModels
        }
        Start-LocalProcess 'ollama' $ollama 'serve' (Split-Path -Parent $ollama) $variables
        if (Wait-ForLocalService 'ollama' $OllamaPort $ollamaReady) {
            Write-Host "Ollama started at $ollamaUrl"
        }
    }

    $models = (Get-LocalJson "$ollamaUrl/api/tags").models
    if ($Model -notin $models.name -and "$($Model):latest" -notin $models.name) {
        Write-Warning "Model '$Model' is missing. Run ollama pull $Model against $ollamaUrl. FAQ guidance is available."
    }
}

try {
    if ($provider -eq 'Ollama') {
        Start-LocalOllama
    } else {
        Write-Host 'Using Gemini settings from the SportHub backend.'
    }

    if (& $apiReady) {
        Write-Host "Using existing SportHub API at $apiUrl"
        if (!(Get-LocalJson "$apiUrl/api/assistant/status").enabled) {
            Write-Warning 'The existing API has the assistant disabled. Restart that API with Ai__Enabled=true to use the assistant.'
        }
    } else {
        Assert-FreePort $ApiPort 'SportHub API'
        $dotnet = (Get-Command dotnet.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
        $buildDirectory = Join-Path $runDirectory 'api'
        & $dotnet build (Join-Path $apiDirectory 'SportHub.API.csproj') --nologo --tl:off --output $buildDirectory
        if ($LASTEXITCODE -ne 0) { throw 'SportHub API build failed.' }

        $apiDll = Join-Path $buildDirectory 'SportHub.API.dll'
        $apiVariables = @{
            DOTNET_ENVIRONMENT = 'Development'
            ASPNETCORE_ENVIRONMENT = 'Development'
            ASPNETCORE_URLS = $apiUrl
            Ai__Enabled = 'true'
            Ai__Provider = $provider
            Cors__AllowedOrigins__0 = $frontendUrl
        }
        if ($provider -eq 'Ollama') {
            $apiVariables.Ai__BaseUrl = $ollamaUrl
            $apiVariables.Ai__Model = $Model
        }
        # Another terminal can finish starting the API while this build runs.
        if (& $apiReady) {
            Write-Host "Using existing SportHub API at $apiUrl"
        } else {
            Assert-FreePort $ApiPort 'SportHub API'
            Start-LocalProcess 'api' $dotnet ('"{0}"' -f $apiDll) $apiDirectory $apiVariables
            $null = Wait-ForLocalService 'api' $ApiPort $apiReady
        }
    }

    if (& $frontendReady) {
        Write-Host "Using existing SportHub frontend at $frontendUrl"
    } else {
        Assert-FreePort $FrontendPort 'SportHub frontend'
        $vite = Join-Path $frontendDirectory 'node_modules/vite/bin/vite.js'
        if (!(Test-Path -LiteralPath $vite -PathType Leaf)) {
            throw 'Frontend dependencies are missing. Run npm.cmd ci in frontend/sporthub-user first.'
        }
        $node = (Get-Command node.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
        Start-LocalProcess 'frontend' $node ('"{0}" --host localhost --port {1} --strictPort' -f $vite, $FrontendPort) $frontendDirectory @{
            VITE_API_BASE_URL = "$apiUrl/api"
            VITE_SUPPORT_HUB_URL = "$apiUrl/hubs/support"
        }
        $null = Wait-ForLocalService 'frontend' $FrontendPort $frontendReady
    }

    Write-Host "SportHub is ready at $frontendUrl"
    if ($started.Count) {
        Write-Host "Logs: $runDirectory"
        Write-Host 'Keep this terminal open. Press Ctrl+C to stop the processes started here.'
    }
    while ($started.Count) {
        foreach ($name in $started.Keys) {
            if ($started[$name].HasExited) { throw "$name stopped. See $runDirectory." }
        }
        Start-Sleep -Seconds 1
    }
} finally {
    foreach ($name in @('frontend', 'api', 'ollama')) {
        $process = $started[$name]
        if ($process -and !$process.HasExited) {
            & "$env:SystemRoot/System32/taskkill.exe" /PID $process.Id /T /F *> $null
        }
    }
}
