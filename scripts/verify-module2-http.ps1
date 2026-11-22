param(
    [string]$BaseUrl = 'http://127.0.0.1:5171/api',
    [switch]$ConfirmDisposableDatabase
)

$ErrorActionPreference = 'Stop'
if (!$ConfirmDisposableDatabase) { throw 'Run only against an API configured with a disposable database; pass -ConfirmDisposableDatabase.' }
$uri = [Uri]$BaseUrl
if (!$uri.IsLoopback -or $uri.Port -ne 5171) { throw 'This verification script only targets the local test API on port 5171.' }
$checks = [System.Collections.Generic.List[string]]::new()

function Api($method, $path, $token, $body, $expected = 200) {
    $parameters = @{ Uri = "$BaseUrl$path"; Method = $method; SkipHttpErrorCheck = $true; ContentType = 'application/json' }
    if ($token) { $parameters.Headers = @{ Authorization = "Bearer $token" } }
    if ($null -ne $body) { $parameters.Body = ConvertTo-Json -InputObject $body -Depth 12 -Compress }
    $response = Invoke-WebRequest @parameters
    if ([int]$response.StatusCode -ne $expected) { throw "$method $path expected $expected, received $($response.StatusCode): $($response.Content)" }
    $checks.Add("$method $path -> $expected")
    if ($response.Content) { return $response.Content | ConvertFrom-Json }
}

$password = if ($env:SPORTHUB_TEST_PASSWORD) { $env:SPORTHUB_TEST_PASSWORD } else { '12345678' }
$admin = Api POST '/auth/login' $null @{ usernameOrEmail = 'admin01'; password = $password }
$owner = Api POST '/auth/login' $null @{ usernameOrEmail = 'owner01'; password = $password }
$staff = Api POST '/auth/login' $null @{ usernameOrEmail = 'staff01'; password = $password }
$customer = Api POST '/auth/login' $null @{ usernameOrEmail = 'user01'; password = $password }
$suffix = [Guid]::NewGuid().ToString('N').Substring(0, 10)
$other = Api POST '/admin/users' $admin.accessToken @{ username = "owner_$suffix"; email = "owner_$suffix@example.test"; password = $password; roles = @('USER', 'OWNER') } 201
$otherLogin = Api POST '/auth/login' $null @{ usernameOrEmail = "owner_$suffix"; password = $password }
$sports = Api GET '/sports' $null $null
$slots = Api GET '/timeslots' $null $null
$slot = @($slots)[0]
if (!$slot) { throw 'Test database needs a time slot.' }
$venue = Api POST '/owner/venues' $owner.accessToken @{ name = "HTTP Venue $suffix"; address = 'Test address'; city = 'Test City' } 201
$court = Api POST '/owner/courts' $owner.accessToken @{ venueId = $venue.id; sportId = @($sports)[0].id; name = "HTTP Court $suffix"; status = 'MAINTENANCE' } 201
if ($court.status -ne 'MAINTENANCE') { throw 'Create status was not preserved.' }
$change = @{ name = $court.name; sportId = @($sports)[1].id; status = 'AVAILABLE'; isActive = $true; capacity = 8 }
Api PUT "/owner/courts/$($court.id)" $otherLogin.accessToken $change 403 | Out-Null
Api PUT "/owner/courts/$($court.id)" $owner.accessToken $change 204 | Out-Null
Api PUT "/owner/courts/$($court.id)" $staff.accessToken $change 403 | Out-Null
$schedule = @(0..6 | ForEach-Object { @{ dayOfWeek = $_; openTime = '00:00:00'; closeTime = '1.00:00:00'; isClosed = $false } })
Api PUT "/owner/courts/$($court.id)/schedule" $owner.accessToken $schedule 204 | Out-Null
$prices = @(@{ timeSlotId = $slot.id; price = 120000; dayOfWeek = $null; isActive = $true })
Api PUT "/owner/courts/$($court.id)/prices" $owner.accessToken $prices 204 | Out-Null
$persisted = Api GET "/owner/courts/$($court.id)/prices" $owner.accessToken $null
if (@($persisted)[0].price -ne 120000) { throw 'Prices did not persist.' }
Api PUT "/owner/venues/$($venue.id)/staff/$($staff.userId)" $otherLogin.accessToken $null 403 | Out-Null
Api PUT "/owner/venues/$($venue.id)/staff/$($staff.userId)" $owner.accessToken $null 204 | Out-Null
$scope = Api GET "/operations/courts?venueId=$($venue.id)" $staff.accessToken $null
if (@($scope).Count -ne 1) { throw 'Staff scope is wrong.' }
Api GET '/venue-people?role=OWNER' $owner.accessToken $null 403 | Out-Null
Api GET '/venue-people?role=OWNER&keyword=owner01' $admin.accessToken $null | Out-Null
Api GET '/admin/timeslots' $owner.accessToken $null 403 | Out-Null
Api GET '/admin/timeslots' $admin.accessToken $null | Out-Null
$date = [DateTime]::UtcNow.AddHours(7).Date.AddDays(4).ToString('yyyy-MM-dd')
$request = @{ date = $date; timeSlotIds = @($slot.id); expectedTotal = 120000; requestId = [Guid]::NewGuid().ToString(); note = 'HTTP test' }
Api POST "/courts/$($court.id)/reservations" $null $request 401 | Out-Null
$receipt = Api POST "/courts/$($court.id)/reservations" $customer.accessToken $request 201
$repeated = Api POST "/courts/$($court.id)/reservations" $customer.accessToken $request
if ($receipt.id -ne $repeated.id) { throw 'Idempotency failed.' }
$request.requestId = [Guid]::NewGuid().ToString()
Api POST "/courts/$($court.id)/reservations" $customer.accessToken $request 409 | Out-Null
$available = Api GET "/courts/$($court.id)/availability?date=$date" $null $null
if ((@($available) | Where-Object timeSlotId -eq $slot.id).isAvailable) { throw 'Reserved slot still available.' }
Api PUT "/operations/courts/$($court.id)/status" $staff.accessToken @{ status = 'MAINTENANCE' } 409 | Out-Null
Api POST "/operations/courts/$($court.id)/reservation-decision" $staff.accessToken @{ bookingCode = $receipt.bookingCode; status = 'CONFIRMED' } 204 | Out-Null
Api POST "/operations/courts/$($court.id)/check-in" $staff.accessToken @{ bookingCode = $receipt.bookingCode } 409 | Out-Null
Api DELETE "/owner/venues/$($venue.id)/staff/$($staff.userId)" $owner.accessToken $null 204 | Out-Null
Api PUT "/operations/courts/$($court.id)/status" $staff.accessToken @{ status = 'AVAILABLE' } 404 | Out-Null
$scope = Api GET "/operations/courts?venueId=$($venue.id)" $staff.accessToken $null
if (@($scope).Count -ne 0) { throw 'Revoked Staff still sees venue courts.' }
$checks | ForEach-Object { Write-Output $_ }
Write-Output "PASS: $($checks.Count) real HTTP checks. Test venue=$($venue.id), court=$($court.id)."
