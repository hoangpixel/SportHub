param(
    [long]$OrderCode = 0,
    [string]$WebhookUrl,
    [switch]$ChannelOwnershipConfirmed
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$settings = @{}
$envFile = Join-Path $repo 'backend/SportHub.API/SportHub.API/.env'
foreach ($line in Get-Content -LiteralPath $envFile) {
    if ($line -match '^\s*(Payment__PayOS__\w+)\s*=\s*(.*?)\s*$') {
        $settings[$matches[1]] = $matches[2].Trim('"', "'")
    }
}
foreach ($name in @('ClientId','ApiKey','ChecksumKey')) {
    $key = 'Payment__PayOS__' + $name
    $override = [Environment]::GetEnvironmentVariable($key)
    if ($override) { $settings[$key] = $override }
    if ([string]::IsNullOrWhiteSpace($settings[$key])) { throw "Missing $key in backend .env/process environment" }
}
$headers = @{ 'x-client-id' = $settings.Payment__PayOS__ClientId; 'x-api-key' = $settings.Payment__PayOS__ApiKey }
try {
    if ($WebhookUrl) {
        if (!$ChannelOwnershipConfirmed) { throw 'Confirm in my.payos.vn that this channel is yours and no teammate is using its webhook, then pass -ChannelOwnershipConfirmed.' }
        $uri = [Uri]$WebhookUrl
        if ($uri.Scheme -ne 'https' -or $uri.AbsolutePath -ne '/api/payments/payos/webhook' -or $uri.Query) { throw 'Use the public HTTPS URL ending exactly /api/payments/payos/webhook' }
        $reply = Invoke-RestMethod -Method Post -Uri 'https://api-merchant.payos.vn/confirm-webhook' -Headers $headers -ContentType 'application/json' -Body (@{ webhookUrl = $WebhookUrl } | ConvertTo-Json)
        if ($reply.code -ne '00') { throw 'Provider did not confirm webhook' }
        [pscustomobject]@{ code = $reply.code; webhookUrl = $reply.data.webhookUrl; confirmed = $true }
    } elseif ($OrderCode -gt 0) {
        $reply = Invoke-RestMethod -Method Get -Uri "https://api-merchant.payos.vn/v2/payment-requests/$OrderCode" -Headers $headers
        if ($reply.code -ne '00') { throw 'Provider did not return the payment link' }
        [pscustomobject]@{ code = $reply.code; orderCode = $reply.data.orderCode; amount = $reply.data.amount; status = $reply.data.status; amountPaid = $reply.data.amountPaid }
    } else { throw 'Specify -OrderCode for a read-only check, or -WebhookUrl and -ChannelOwnershipConfirmed to configure this channel.' }
} catch {
    # Never include request headers, provider payload, or secret values in errors.
    throw 'payOS operation failed. Check parameters, channel ownership, credentials, API connectivity and webhook reachability. No secret values were printed.'
}
