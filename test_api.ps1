try {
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
        password = "Password123!"
        fullName = "Test User $rand"
    } | ConvertTo-Json
    $regResult = Invoke-RestMethod -Uri "http://localhost:5170/api/auth/register" -Method Post -Body $regBody -ContentType "application/json; charset=utf-8"
    Write-Host "  -> Success: Registered User ID=$($regResult.id), Username=$($regResult.username)" -ForegroundColor Green

    Write-Host "`n[3] TEST LOGIN USER (/api/auth/login)" -ForegroundColor Cyan
    $loginBody = @{
        usernameOrEmail = "testuser_$rand"
        password        = "Password123!"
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
        oldPassword        = "Password123!"
        newPassword        = "NewPassword123!"
        confirmNewPassword = "NewPassword123!"
    } | ConvertTo-Json
    $passRes = Invoke-RestMethod -Uri "http://localhost:5170/api/users/me/password" -Method Put -Body $changePassBody -ContentType "application/json; charset=utf-8" -Headers $userHeaders
    Write-Host "  -> Success: $($passRes.message)" -ForegroundColor Green

    Write-Host "`n[6] TEST LOGIN WITH NEW PASSWORD" -ForegroundColor Cyan
    $loginNewPassBody = @{
        usernameOrEmail = "testuser_$rand"
        password        = "NewPassword123!"
    } | ConvertTo-Json
    $userAuth2 = Invoke-RestMethod -Uri "http://localhost:5170/api/auth/login" -Method Post -Body $loginNewPassBody -ContentType "application/json; charset=utf-8"
    Write-Host "  -> Success: Successfully logged in with new password!" -ForegroundColor Green

    Write-Host "`n[7] TEST ADMIN LOGIN (/api/auth/login)" -ForegroundColor Cyan
    $adminLoginBody = @{ usernameOrEmail = "admin01"; password = "12345678" } | ConvertTo-Json
    $adminAuth = Invoke-RestMethod -Uri "http://localhost:5170/api/auth/login" -Method Post -Body $adminLoginBody -ContentType "application/json; charset=utf-8"
    $adminToken = $adminAuth.accessToken
    $adminHeaders = @{ Authorization = "Bearer $adminToken" }
    Write-Host "  -> Success: Admin logged in! Roles=$($adminAuth.roles -join ', '), Total Permissions=$($adminAuth.permissions.Count)" -ForegroundColor Green

    Write-Host "`n[8] TEST ADMIN GET USERS WITH SEARCH & PAGINATION (/api/admin/users)" -ForegroundColor Cyan
    $userList = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/users?page=1&size=5&keyword=testuser_$rand" -Method Get -Headers $adminHeaders
    Write-Host "  -> Success: Found $($userList.totalItems) user(s) matching keyword. Page=$($userList.page)/$($userList.totalPages)" -ForegroundColor Green

    Write-Host "`n[9] TEST ADMIN UPDATE USER STATUS & ROLES" -ForegroundColor Cyan
    $statusBody = @{ status = "Active" } | ConvertTo-Json
    $stRes = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/users/$($regResult.id)/status" -Method Put -Body $statusBody -ContentType "application/json; charset=utf-8" -Headers $adminHeaders

    $rolesBody = @{ roles = @("USER", "STAFF") } | ConvertTo-Json
    $rlRes = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/users/$($regResult.id)/roles" -Method Put -Body $rolesBody -ContentType "application/json; charset=utf-8" -Headers $adminHeaders
    Write-Host "  -> Success: User ID=$($regResult.id) updated roles to: $($rlRes.roles -join ', ')" -ForegroundColor Green

    Write-Host "`n[10] TEST ADMIN ROLES & PERMISSIONS MANAGEMENT (/api/admin/roles)" -ForegroundColor Cyan
    $roles = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/roles" -Method Get -Headers $adminHeaders
    Write-Host "  -> Success: Retrieved $($roles.Count) roles from system." -ForegroundColor Green

    Write-Host "`n[11] TEST ADMIN SPORTS CRUD (/api/admin/sports)" -ForegroundColor Cyan
    $sportName = "Sport_" + (Get-Date -Format 'HHmmss')
    $newSportBody = @{ name = $sportName; description = "Môn thể thao tự động test"; defaultMatchDurationMinutes = 60 } | ConvertTo-Json
    $createdSport = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/sports" -Method Post -Body $newSportBody -ContentType "application/json; charset=utf-8" -Headers $adminHeaders
    Write-Host "  -> Success: Created Sport ID=$($createdSport.id), Name=$($createdSport.name), Duration=$($createdSport.defaultMatchDurationMinutes)m" -ForegroundColor Green

    $updSportBody = @{ name = "$sportName Pro"; description = "Cập nhật thành công"; defaultMatchDurationMinutes = 90; status = "ACTIVE" } | ConvertTo-Json
    $updSport = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/sports/$($createdSport.id)" -Method Put -Body $updSportBody -ContentType "application/json; charset=utf-8" -Headers $adminHeaders
    Write-Host "  -> Success: Updated Sport: Name=$($updSport.name), Duration=$($updSport.defaultMatchDurationMinutes)m" -ForegroundColor Green

    $delRes = Invoke-RestMethod -Uri "http://localhost:5170/api/admin/sports/$($createdSport.id)" -Method Delete -Headers $adminHeaders
    Write-Host "  -> Success: $($delRes.message)" -ForegroundColor Green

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
