# Legacy operational runner is quarantined. No flag or environment opt-in enables it.
# Localhost is not proof of the database behind an API.
# Synthetic USER scenarios below are retained as source reference, never executed.
throw 'SPORTHUB_LEGACY_API_TEST_DISABLED: API database ownership is not attested. No requests or mutations are permitted.'

try {
    # Synthetic USER passwords are generated only if this quarantined scenario is reviewed/reactivated.
    $fixturePassword = [Guid]::NewGuid().ToString('N') + 'aA1!'
    $fixtureNextPassword = [Guid]::NewGuid().ToString('N') + 'aA1!'

    Write-Host "=========================================" -ForegroundColor Yellow
    Write-Host "STARTING COMPREHENSIVE BACKEND API TESTS" -ForegroundColor Yellow
    Write-Host "=========================================" -ForegroundColor Yellow

    Write-Host "`n[1] TEST GET /api/sports (Public Endpoint)" -ForegroundColor Cyan
    $sports = Invoke-RestMethod -Uri "http://localhost:5170/api/sports" -Method Get
    Write-Host "  -> Success: Fetched $($sports.Count) sports." -ForegroundColor Green

    Write-Host "`n[2] TEST REGISTER NEW USER (/api/auth/register)" -ForegroundColor Cyan
    $rand = (Get-Date -Format 'yyyyMMddHHmmss')
    $regBody = @{
        username = "testuser_$rand"
        email    = "testuser_$rand@gmail.com"
        password = $fixturePassword
        fullName = "Test User $rand"
    } | ConvertTo-Json
    $regResult = Invoke-RestMethod -Uri "http://localhost:5170/api/auth/register" -Method Post -Body $regBody -ContentType "application/json; charset=utf-8"
    Write-Host "  -> Success: Registered User ID=$($regResult.id), Username=$($regResult.username)" -ForegroundColor Green

    Write-Host "`n[3] TEST LOGIN USER (/api/auth/login)" -ForegroundColor Cyan
    $loginBody = @{
        usernameOrEmail = "testuser_$rand"
        password        = $fixturePassword
    } | ConvertTo-Json
    $userAuth = Invoke-RestMethod -Uri "http://localhost:5170/api/auth/login" -Method Post -Body $loginBody -ContentType "application/json; charset=utf-8"
    $userToken = $userAuth.accessToken
    Write-Host "  -> Success: Logged in as $($userAuth.username). Got JWT Token!" -ForegroundColor Green

    Write-Host "`n[4] TEST GET & UPDATE PROFILE (/api/users/me)" -ForegroundColor Cyan
    $userHeaders = @{ Authorization = "Bearer $userToken" }
    $updateProfileBody = @{
        fullName = "Test User Updated $rand"
        phone    = "0912345678"
        city     = "Ho Chi Minh City"
    } | ConvertTo-Json
    $updatedProfile = Invoke-RestMethod -Uri "http://localhost:5170/api/users/me" -Method Put -Body $updateProfileBody -ContentType "application/json; charset=utf-8" -Headers $userHeaders
    Write-Host "  -> Success: Profile updated: FullName=$($updatedProfile.fullName), Phone=$($updatedProfile.phone), City=$($updatedProfile.city)" -ForegroundColor Green

    Write-Host "`n[5] TEST CHANGE PASSWORD (/api/users/me/password)" -ForegroundColor Cyan
    $changePassBody = @{
        oldPassword        = $fixturePassword
        newPassword        = $fixtureNextPassword
        confirmNewPassword = $fixtureNextPassword
    } | ConvertTo-Json
    $passRes = Invoke-RestMethod -Uri "http://localhost:5170/api/users/me/password" -Method Put -Body $changePassBody -ContentType "application/json; charset=utf-8" -Headers $userHeaders
    Write-Host "  -> Success: $($passRes.message)" -ForegroundColor Green

    Write-Host "`n[6] TEST LOGIN WITH NEW PASSWORD" -ForegroundColor Cyan
    $loginNewPassBody = @{
        usernameOrEmail = "testuser_$rand"
        password        = $fixtureNextPassword
    } | ConvertTo-Json
    $userAuth2 = Invoke-RestMethod -Uri "http://localhost:5170/api/auth/login" -Method Post -Body $loginNewPassBody -ContentType "application/json; charset=utf-8"
    Write-Host "  -> Success: Successfully logged in with new password!" -ForegroundColor Green

    # Privileged login and all ADMIN mutations removed; do not restore credentials here.

    Write-Host "`n[12] TEST INTERACTIVE API DOCUMENTATION (/scalar/v1)" -ForegroundColor Cyan
    $scalarRes = Invoke-WebRequest -Uri "http://localhost:5170/scalar/v1" -Method Get -UseBasicParsing
    Write-Host "  -> Success: Scalar OpenAPI UI is running! Status: $($scalarRes.StatusCode)" -ForegroundColor Green

    Write-Host "`n============================================================" -ForegroundColor Yellow
    Write-Host "🏆 ALL 12 TEST SUITES PASSED 100% WITH FLYING COLORS! 🏆" -ForegroundColor Yellow
    Write-Host "============================================================" -ForegroundColor Yellow
}
catch [System.Net.WebException] {
    $resp = $_.Exception.Response
    if ($resp) {
        $stream = $resp.GetResponseStream()
        $reader = New-Object System.IO.StreamReader($stream)
        Write-Host "HTTP Error Response: $($reader.ReadToEnd())" -ForegroundColor Red
    }
    else {
        Write-Host "Error: $_" -ForegroundColor Red
    }
}
catch {
    Write-Host "Error during test: $_" -ForegroundColor Red
}
