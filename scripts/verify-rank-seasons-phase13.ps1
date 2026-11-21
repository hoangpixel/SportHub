param([switch]$InspectOnly)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if($InspectOnly){powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase11.ps1 -InspectOnly}
    else {powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase11.ps1 -Verify}
    if($LASTEXITCODE -ne 0){throw 'Phase 13 verification failed. Retain exact registry; never broaden cleanup.'}
}
finally {Pop-Location}
