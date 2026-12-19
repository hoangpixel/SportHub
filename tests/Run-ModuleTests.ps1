param(
    [switch]$Offline,
    [switch]$StartIsolatedMySql,
    [string]$MySqlHome = 'C:\Program Files\MySQL\MySQL Server 8.0'
)
if ($Offline) {
    throw 'Offline package-version overrides are not accepted here. Run Run-ReleaseValidation.ps1 with the official dependencies.'
}
& (Join-Path $PSScriptRoot 'Run-ReleaseValidation.ps1') -StartIsolatedMySql:$StartIsolatedMySql -MySqlHome $MySqlHome
exit $LASTEXITCODE
