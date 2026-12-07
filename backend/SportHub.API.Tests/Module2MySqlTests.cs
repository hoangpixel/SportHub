using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MySqlVerificationFactAttribute : FactAttribute
{
    public MySqlVerificationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")))
            Skip = "Set SPORTHUB_TEST_MYSQL to a disposable sporthub_module2_verify_* database with all EF migrations, matches and court_use_sessions.";
    }
}

[Collection("MySQL schema migrations")]
public sealed class Module2MySqlTests
{
    [MySqlVerificationFact]
    public async Task ContractsFlowFromPlanToStaffSalaryAndRejectDuplicateAcceptance()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_module2_verify_", new MySqlConnectionStringBuilder(connection).Database);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
        var suffix = Guid.NewGuid().ToString("N");
        var admin = new User { Username = $"admin_{suffix}", Email = $"admin_{suffix}@example.test" };
        var owner = new User { Username = $"owner_{suffix}", Email = $"owner_{suffix}@example.test" };
        var role = await db.Roles.FirstOrDefaultAsync(role => role.Name == "STAFF") ?? new Role { Name = "STAFF" };
        var staff = new User
        {
            Username = $"staff_{suffix}", Email = $"staff_{suffix}@example.test",
            UserRoles = [new UserRole { Role = role }]
        };
        db.Users.AddRange(admin, owner, staff);
        await db.SaveChangesAsync();
        var api = new ContractsController(db);
        Login(api, admin.Id, "ADMIN");
        Assert.IsType<NoContentResult>(await api.CreatePlan(new(suffix, 100, "MONTHLY", "VND", "Test terms", "1", 2, 1)));

        Login(api, owner.Id, "OWNER");
        var plans = Assert.IsType<List<Dictionary<string, object?>>>(Assert.IsType<OkObjectResult>(await api.Plans()).Value);
        var plan = Assert.Single(plans, item => Equals(item["name"], suffix));
        var start = DateTimeOffset.UtcNow.AddDays(-3);
        Assert.IsType<NoContentResult>(await api.Subscribe(new(Convert.ToInt64(plan["id"]), start, 2, true,
            (string)plan["terms_hash"]!, (string)plan["selection_hash"]!)));
        var contractId = await db.Database.SqlQuery<long>($"SELECT id AS Value FROM owner_platform_contracts WHERE owner_user_id={owner.Id}").SingleAsync();
        Assert.False(await new ContractVenueScope(db).OwnerEntitled(owner.Id, DateTime.UtcNow));
        Assert.IsType<ObjectResult>(await api.Offer(new(staff.Id, start, 1, 50, "VND", "Staff terms")));

        Login(api, admin.Id, "ADMIN");
        Assert.IsType<NoContentResult>(await api.Approve(contractId));
        var invoiceId = await db.Database.SqlQuery<long>($"SELECT id AS Value FROM platform_invoices WHERE contract_id={contractId}").SingleAsync();
        var platformReceipt = new ContractsController.Receipt(100, "VND", suffix);
        Assert.IsType<NoContentResult>(await api.Verify(invoiceId, platformReceipt));
        Assert.IsType<NoContentResult>(await api.Verify(invoiceId, platformReceipt));
        Assert.True(await new ContractVenueScope(db).OwnerEntitled(owner.Id, DateTime.UtcNow));

        Login(api, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await api.Offer(new(staff.Id, start, 1, 50, "VND", "Staff terms")));
        Assert.IsType<NoContentResult>(await api.Offer(new(staff.Id, start, 1, 50, "VND", "Overlapping offer")));
        var staffContracts = await db.Database.SqlQuery<long>(
            $"SELECT id AS Value FROM owner_staff_contracts WHERE owner_user_id={owner.Id} ORDER BY id").ToListAsync();
        Login(api, staff.Id, "STAFF");
        Assert.IsType<NoContentResult>(await api.Accept(staffContracts[0]));
        Assert.Equal(409, Assert.IsType<ObjectResult>(await api.Accept(staffContracts[1])).StatusCode);

        Login(api, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await api.FinalizePayroll(staffContracts[0],
            new(start.AddHours(1), start.AddDays(1), start.AddDays(2), 50.6m, 0)));
        var payrollId = await db.Database.SqlQuery<long>(
            $"SELECT id AS Value FROM staff_payroll_periods WHERE staff_contract_id={staffContracts[0]}").SingleAsync();
        Assert.Equal(409, Assert.IsType<ObjectResult>(await api.PayrollVietQr(payrollId)).StatusCode);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO contract_receiving_accounts(user_id,bank_bin,account_number,account_holder)
            VALUES({staff.Id},'970436','0123456789','STAFF TEST')
            """);
        var initialQr = Assert.IsType<OkObjectResult>(await api.PayrollVietQr(payrollId));
        var initialQrData = JsonSerializer.SerializeToElement(initialQr.Value);
        Assert.Equal(51, initialQrData.GetProperty("amount").GetDecimal());
        Assert.Equal("0123456789", initialQrData.GetProperty("accountNumber").GetString());
        var salary = new ContractsController.Receipt(30, "VND", $"salary_{suffix}");
        Assert.IsType<NoContentResult>(await api.Salary(payrollId, salary));
        Assert.IsType<NoContentResult>(await api.Salary(payrollId, salary));
        var remainingQr = Assert.IsType<OkObjectResult>(await api.PayrollVietQr(payrollId));
        Assert.Equal(21, JsonSerializer.SerializeToElement(remainingQr.Value).GetProperty("amount").GetDecimal());
        Assert.Equal(409, Assert.IsType<ObjectResult>(await api.Salary(payrollId,
            new(22, "VND", $"salary_other_{suffix}"))).StatusCode);
    }

    [MySqlVerificationFact]
    public async Task MySqlReservationConcurrencyStaffScopeAndCheckIn()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_module2_verify_", new MySqlConnectionStringBuilder(connection).Database);
        AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
        await using var context = CreateContext();
        var suffix = Guid.NewGuid().ToString("N");
        var owner = new User { Username = "owner_" + suffix, Email = "owner_" + suffix + "@example.test", Profile = new() { Phone = "0901234567" } };
        var staffRole = await context.Roles.FirstOrDefaultAsync(role => role.Name == "STAFF") ?? new Role { Name = "STAFF" };
        var staff = new User { Username = "staff_" + suffix, Email = "staff_" + suffix + "@example.test", UserRoles = [new UserRole { Role = staffRole }] };
        var adminRole = await context.Roles.FirstOrDefaultAsync(role => role.Name == "ADMIN") ?? new Role { Name = "ADMIN" };
        var admin = new User { Username = "admin_" + suffix, Email = "admin_" + suffix + "@example.test", UserRoles = [new UserRole { Role = adminRole }] };
        var sport = new Sport { Name = "Sport_" + suffix };
        var venue = new Venue { Owner = owner, Name = "Venue_" + suffix, Address = "Test" };
        var court = new Court { Venue = venue, Sport = sport, Name = "Court_" + suffix };
        var existingSlots = await context.TimeSlots.ToListAsync();
        var slot = existingSlots.FirstOrDefault(slot => slot.StartTime == TimeSpan.Zero && slot.EndTime == TimeSpan.FromDays(1))
            ?? new TimeSlot { StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromDays(1) };
        var originalSlotStatus = slot.Status;
        slot.Status = "ACTIVE";
        context.Users.Add(staff);
        context.Users.Add(admin);
        context.Courts.Add(court);
        context.CourtPrices.Add(new CourtPrice { Court = court, TimeSlot = slot, Price = 100 });
        for (var day = 1; day <= 7; day++) context.CourtSchedules.Add(new CourtSchedule { Court = court, DayOfWeek = day, OpenTime = TimeSpan.Zero, CloseTime = TimeSpan.FromDays(1) });
        await context.SaveChangesAsync();
        var reservationErrors = new System.Collections.Concurrent.ConcurrentBag<string>();
        var date = CourtUsageReader.LocalNow.Date.AddDays(2);

        async Task<int> Reserve()
        {
            await using var requestContext = CreateContext();
            var usage = new CourtUsageReader(requestContext, NullLogger<CourtUsageReader>.Instance);
            var controller = new CourtReservationsController(requestContext, usage, new(requestContext));
            Login(controller, owner.Id, "USER");
            try
            {
                var result = await controller.Reserve(court.Id, new() { Date = date, TimeSlotIds = [slot.Id], RequestId = Guid.NewGuid(), ExpectedTotal = 100 });
                if (result is ObjectResult failure && failure.StatusCode == 409) reservationErrors.Add(System.Text.Json.JsonSerializer.Serialize(failure.Value));
                return Assert.IsAssignableFrom<ObjectResult>(result).StatusCode ?? 200;
            }
            catch (MySqlException exception) when (exception.Number is 1205 or 1213) { return 409; }
        }

        var outcomes = await Task.WhenAll(Reserve(), Reserve());
        Assert.True(outcomes.Count(status => status == 201) == 1, string.Join("; ", reservationErrors));
        Assert.Single(outcomes, status => status == 409);
        var usageReader = new CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance);
        var occupied = await usageReader.ReadAsync(court.Id, date, date.AddDays(1));
        Assert.True(occupied.IsKnown);
        Assert.Single(occupied.Reservations);

        var now = DateTime.UtcNow;
        var start = now.AddDays(-1);
        var end = now.AddMonths(1);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform_plans(code,name,fee_amount,billing_cycle,currency) VALUES({suffix},{suffix},0,'MONTHLY','VND')
            """);
        var plan = await context.Database.SqlQuery<long>($"SELECT id AS Value FROM platform_plans WHERE code={suffix}").SingleAsync();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO owner_platform_contracts(owner_user_id,plan_id,term_start_at,term_end_at,agreed_fee,currency,billing_cycle,status,owner_accepted_at)
            VALUES({owner.Id},{plan},{start},{end},0,'VND','MONTHLY','ACTIVE',{now})
            """);
        var platform = await context.Database.SqlQuery<long>($"SELECT id AS Value FROM owner_platform_contracts WHERE plan_id={plan}").SingleAsync();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform_invoices(contract_id,period_start_at,period_end_at,amount_due,status)
            VALUES({platform},{start},{end},0,'PAID')
            """);
        var invoice = await context.Database.SqlQuery<long>($"SELECT id AS Value FROM platform_invoices WHERE contract_id={platform}").SingleAsync();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform_payments(invoice_id,amount,currency,provider_ref,verified_by,verified_at)
            VALUES({invoice},0,'VND',{suffix},{owner.Id},{now})
            """);
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO owner_staff_contracts(owner_user_id,staff_user_id,start_at,end_at,agreed_rate,currency,terms,status,owner_signed_at,staff_signed_at)
            VALUES({owner.Id},{staff.Id},{start},{end},0,'VND','Test','ACTIVE',{now},{now})
            """);
        var contracts = new ContractVenueScope(context);
        var assignments = new VenueStaffController(context, contracts);
        Login(assignments, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await assignments.Assign(venue.Id, staff.Id));
        Assert.True(await ContractVenueScope.CanOperateVenue(context, staff.Id, venue.Id, DateTime.UtcNow));
        var otherVenue = new Venue { Owner = owner, Name = "Other_" + suffix, Address = "Test" };
        context.Venues.Add(otherVenue);
        await context.SaveChangesAsync();
        Assert.False(await ContractVenueScope.CanOperateVenue(context, staff.Id, otherVenue.Id, DateTime.UtcNow));

        var manageSupport = await context.Permissions.SingleOrDefaultAsync(permission => permission.Name == "MANAGE_SUPPORT")
            ?? new Permission { Name = "MANAGE_SUPPORT" };
        var manageMatches = await context.Permissions.SingleOrDefaultAsync(permission => permission.Name == "MANAGE_MATCHES")
            ?? new Permission { Name = "MANAGE_MATCHES" };
        var supportRole = new Role { Name = "support_" + suffix, RolePermissions = [
            new RolePermission { Permission = manageSupport }, new RolePermission { Permission = manageMatches }
        ] };
        staff.UserRoles.Add(new UserRole { Role = supportRole });
        var conversation = new Conversation { CustomerId = owner.Id, VenueId = venue.Id, Subject = "Test" };
        var unrelated = new Conversation { CustomerId = owner.Id, VenueId = otherVenue.Id, Subject = "Other venue" };
        context.Conversations.AddRange(conversation, unrelated);
        await context.SaveChangesAsync();
        var support = new SupportAccessPolicy(context, new SportHub.API.Repositories.SupportResourceOwnershipReader(context.Database.GetDbConnection()));
        Assert.Equal(new[] { venue.Id }, await support.ReadEmploymentContactVenuesAsync(staff.Id, owner.Id));
        Assert.True(await support.CanReplyConversationAsync(staff.Id, conversation.Id));
        Assert.False(await support.CanViewConversationAsync(staff.Id, unrelated.Id));
        var visible = await support.ApplyVisibleToAsync(context.Conversations.AsNoTracking(), staff.Id);
        Assert.Equal(new[] { conversation.Id }, await visible.Select(item => item.Id).ToListAsync());
        var operations = new CourtOperationsController(context, usageReader, contracts);
        Login(operations, staff.Id, "STAFF");
        Assert.Single(Assert.IsType<List<object>>(Assert.IsType<OkObjectResult>(await operations.List(venue.Id)).Value));
        Assert.Equal(new[] { venue.Id }, await SportHub.API.Helpers.VenueAccess.OperationalVenues(context, operations.User).Select(item => item.Id).ToArrayAsync());
        Assert.IsType<ConflictObjectResult>(await operations.ChangeStatus(court.Id, new() { Status = "MAINTENANCE" }));

        CourtBookingReceipt receipt;
        var store = new CourtBookingStore(context);
        await using (var transaction = await CourtWriteLock.BeginAsync(context, court.Id))
        {
            var startsAtUtc = CourtUsageReader.LocalNow.Date.AddHours(-7);
            var paidBooking = new Booking
            {
                UserId = owner.Id, BookingCode = "SH" + suffix, BookingDate = CourtUsageReader.LocalNow.Date,
                Status = SportHub.API.Enums.BookingStatus.Confirmed, Subtotal = 100, TotalAmount = 100,
                CreatedAtUtc = startsAtUtc.AddMinutes(-5), HoldExpiresAtUtc = startsAtUtc, DeadlineSource = "CREATED",
                BookingDetails = [new() { CourtId = court.Id, TimeSlotId = slot.Id, Date = CourtUsageReader.LocalNow.Date, Price = 100 }],
                Payments = [new() { Amount = 100, Status = SportHub.API.Enums.PaymentStatus.Success, IsMock = true, PaidAt = startsAtUtc.AddMinutes(-4) }]
            };
            context.Bookings.Add(paidBooking);
            await context.SaveChangesAsync();
            receipt = new(paidBooking.Id, paidBooking.BookingCode, "CONFIRMED", paidBooking.TotalAmount);
            Assert.Single(await context.Payments.Where(payment => payment.BookingId == paidBooking.Id && payment.Status == SportHub.API.Enums.PaymentStatus.Success).ToListAsync());
            await transaction!.CommitAsync();
        }
        Assert.IsType<OkObjectResult>(await operations.CheckIn(court.Id, new() { BookingCode = receipt.BookingCode }));
        Assert.IsType<ConflictObjectResult>(await operations.CheckIn(court.Id, new() { BookingCode = receipt.BookingCode }));
        var session = await context.CourtUseSessions.SingleAsync(session => session.ActiveCourtId == court.Id);
        var live = await usageReader.ReadAsync(court.Id, CourtUsageReader.LocalNow, CourtUsageReader.LocalNow.AddMinutes(1));
        Assert.True(live.IsKnown);
        Assert.NotEmpty(live.Reservations);
        var originalEnd = session.ScheduledEndAt;
        session.ScheduledEndAt = DateTime.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync();
        var overdue = await usageReader.ReadAsync(court.Id, date.AddDays(10), date.AddDays(11));
        Assert.True(overdue.IsKnown);
        Assert.Contains(overdue.Reservations, reservation => reservation.End.Year == 9999);
        session.ScheduledEndAt = originalEnd;
        await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await assignments.Revoke(venue.Id, staff.Id));
        Assert.Empty(await SportHub.API.Helpers.VenueAccess.OperationalVenues(context, operations.User).ToListAsync());
        Assert.Empty((await support.ReadEmploymentContactVenuesAsync(staff.Id, owner.Id))!);
        Assert.False(await support.CanViewConversationAsync(staff.Id, conversation.Id));
        Assert.IsType<NotFoundResult>(await operations.Finish(court.Id, session.Id));
        Login(operations, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await operations.Finish(court.Id, session.Id));
        Assert.Null(session.ActiveCourtId);

        var matchDate = date.AddDays(1);
        int scheduledMatch;
        await using (var transaction = await CourtWriteLock.BeginAsync(context, court.Id))
        {
            var tournamentName = "Match fixture " + suffix;
            await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tournaments (sport_id,venue_id,created_by,name,start_date,end_date) VALUES ({sport.Id},{venue.Id},{owner.Id},{tournamentName},{matchDate},{matchDate})");
            var tournamentId = await context.Database.SqlQuery<int>($"SELECT id AS Value FROM tournaments WHERE name={tournamentName}").SingleAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tournament_rounds (tournament_id,round_number) VALUES ({tournamentId},1)");
            var roundId = await context.Database.SqlQuery<int>($"SELECT id AS Value FROM tournament_rounds WHERE tournament_id={tournamentId}").SingleAsync();
            await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO matches (tournament_id,round_id,court_id,match_number,scheduled_start_at,scheduled_end_at,status) VALUES ({tournamentId},{roundId},{court.Id},1,{matchDate.AddHours(8)},{matchDate.AddHours(9)},'SCHEDULED')");
            scheduledMatch = await context.Database.SqlQuery<int>($"SELECT id AS Value FROM matches WHERE tournament_id={tournamentId}").SingleAsync();
            await transaction!.CommitAsync();
        }
        Assert.False(await ContractVenueScope.CanOperateMatch(context, staff.Id, scheduledMatch, DateTime.UtcNow));
        Login(assignments, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await assignments.Assign(venue.Id, staff.Id));
        Assert.True(await ContractVenueScope.CanOperateMatch(context, staff.Id, scheduledMatch, DateTime.UtcNow));
        var outOfScopeCourt = new Court { Venue = otherVenue, Sport = sport, Name = "Other court" };
        context.Courts.Add(outOfScopeCourt);
        await context.SaveChangesAsync();
        await VerifyManagedStaffBookingAsync(context, staff, owner, court, outOfScopeCourt, slot, date.AddDays(6));
        var deniedMove = await new TournamentBracketStore(context).ScheduleMatchAsync(scheduledMatch, outOfScopeCourt.Id,
            matchDate.AddHours(8), matchDate.AddHours(9), staff.Id);
        Assert.Equal(403, deniedMove.StatusCode);
        var matchUsage = await usageReader.ReadAsync(court.Id, matchDate, matchDate.AddDays(1));
        Assert.True(matchUsage.IsKnown);
        Assert.Single(matchUsage.Reservations);
        var reservationController = new CourtReservationsController(context, usageReader, store);
        Login(reservationController, owner.Id, "USER");
        Assert.IsType<ConflictObjectResult>(await reservationController.Reserve(court.Id,
            new() { Date = matchDate, TimeSlotIds = [slot.Id], ExpectedTotal = 100, RequestId = Guid.NewGuid() }));
        await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET status='CANCELLED' WHERE id={scheduledMatch}");
        Assert.Empty((await usageReader.ReadAsync(court.Id, matchDate, matchDate.AddDays(1))).Reservations);

        var raceDate = date.AddDays(3);
        async Task<int> ChangeSchedule()
        {
            await using var requestContext = CreateContext();
            var controller = new CourtsController(requestContext, new(requestContext, NullLogger<CourtUsageReader>.Instance));
            Login(controller, owner.Id, "OWNER");
            var rows = Enumerable.Range(0, 7).Select(day => new SportHub.API.DTOs.SetCourtScheduleDto
            {
                DayOfWeek = (DayOfWeek)day, OpenTime = TimeSpan.Zero, CloseTime = TimeSpan.FromDays(1), IsClosed = day == (int)raceDate.DayOfWeek
            }).ToList();
            var result = await controller.UpdateCourtSchedule(court.Id, rows);
            return result is NoContentResult ? 204 : Assert.IsAssignableFrom<ObjectResult>(result).StatusCode ?? 200;
        }
        date = raceDate;
        var reserveTask = Reserve();
        var scheduleTask = ChangeSchedule();
        await Task.WhenAll(reserveTask, scheduleTask);
        Assert.True(reserveTask.Result == 201 && scheduleTask.Result == 409 || reserveTask.Result == 409 && scheduleTask.Result == 204);

        slot.Status = "INACTIVE";
        await context.SaveChangesAsync();
        var sharedStart = TimeSpan.FromSeconds(Random.Shared.Next(1, 86398));
        var deniedSlots = new TimeSlotsController(context, new(context, NullLogger<CourtUsageReader>.Instance));
        Login(deniedSlots, staff.Id, "STAFF");
        Assert.IsType<ForbidResult>((await deniedSlots.CreateTimeSlot(new() { StartTime = sharedStart, EndTime = sharedStart.Add(TimeSpan.FromSeconds(1)) })).Result);
        async Task<int> CreateSharedSlot()
        {
            await using var requestContext = CreateContext();
            var controller = new TimeSlotsController(requestContext, new(requestContext, NullLogger<CourtUsageReader>.Instance));
            Login(controller, admin.Id, "ADMIN");
            try
            {
                var result = await controller.CreateTimeSlot(new() { StartTime = sharedStart, EndTime = sharedStart.Add(TimeSpan.FromSeconds(1)) });
                return Assert.IsAssignableFrom<ObjectResult>(result.Result).StatusCode ?? 200;
            }
            catch (MySqlException exception) when (exception.Number is 1062 or 1205 or 1213) { return 409; }
            catch (DbUpdateException exception) when (exception.InnerException is MySqlException { Number: 1062 or 1205 or 1213 }) { return 409; }
        }
        var slotOutcomes = await Task.WhenAll(CreateSharedSlot(), CreateSharedSlot());
        Assert.Single(slotOutcomes, status => status == 201);
        Assert.Single(slotOutcomes, status => status == 409);
        var createdSlot = await context.TimeSlots.SingleAsync(item => item.StartTime == sharedStart);
        createdSlot.Status = "INACTIVE";
        slot.Status = originalSlotStatus;
        await context.SaveChangesAsync();
    }

    private static async Task VerifyManagedStaffBookingAsync(
        AppDbContext context,
        User staff,
        User customer,
        Court assignedCourt,
        Court unassignedCourt,
        TimeSlot slot,
        DateTime date)
    {
        var manageBookings = SportHub.API.Helpers.Permissions.ManageBookings;
        var createBooking = SportHub.API.Helpers.Permissions.CreateBooking;
        var controller = new AdminBookingsController(context, PendingBookingPolicy.Default);
        var usage = new CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance);
        var writer = new PrivateBookingWriter(context, usage, new CourtBookingStore(context));
        var request = new AdminCreateBookingRequest
        {
            CourtId = assignedCourt.Id,
            CustomerId = customer.Id,
            Date = date,
            TimeSlotIds = [slot.Id],
            ExpectedTotal = 100,
            RequestId = Guid.NewGuid()
        };

        Login(controller, staff.Id, "STAFF");
        var identity = Assert.IsType<ClaimsIdentity>(controller.User.Identity);
        identity.AddClaim(new Claim("permission", manageBookings));
        Assert.IsType<ForbidResult>(await controller.CreateOptions());
        Assert.IsType<ForbidResult>(await controller.Quote(request, writer));
        Assert.IsType<ForbidResult>(await controller.Create(request, writer));

        identity.AddClaim(new Claim("permission", createBooking));
        var options = Assert.IsType<OkObjectResult>(await controller.CreateOptions());
        var venue = Assert.Single(JsonSerializer.SerializeToElement(options.Value).GetProperty("venues").EnumerateArray());
        Assert.Equal(assignedCourt.VenueId, venue.GetProperty("Id").GetInt32());
        Assert.Equal(assignedCourt.Id, Assert.Single(venue.GetProperty("Courts").EnumerateArray()).GetProperty("Id").GetInt32());

        request.CourtId = unassignedCourt.Id;
        Assert.IsType<NotFoundObjectResult>(await controller.Quote(request, writer));
        Assert.IsType<NotFoundObjectResult>(await controller.Create(request, writer));
        Assert.False(await context.Bookings.AnyAsync(item => item.CreatedByUserId == staff.Id));

        request.CourtId = assignedCourt.Id;
        Assert.IsType<OkObjectResult>(await controller.Quote(request, writer));
        Assert.Equal(201, Assert.IsType<ObjectResult>(await controller.Create(request, writer)).StatusCode);
        var saved = await context.Bookings.SingleAsync(item => item.CreatedByUserId == staff.Id);
        Assert.Equal(customer.Id, saved.UserId);
    }

    private static void Login(ControllerBase controller, int userId, string role) => controller.ControllerContext = new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)], "test")) }
    };
}
