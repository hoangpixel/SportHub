using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed record ConfirmCashBookingRequest(Guid? RequestId, decimal? ReceivedAmount, string? Note);
public sealed record AdminCancelBookingRequest(string Reason);
public sealed record MarkRefundedRequest(string? Note);
public sealed record AdminUpdateJoinDeadlineRequest(DateTime JoinDeadline, string? Reason);

public sealed class AdminBookingOperationsService(
    AppDbContext context,
    PendingBookingPolicy policy,
    CourtUsageReader usage,
    IConfiguration config)
{
    public int RefundDays => Math.Clamp(config.GetValue<int?>("Refund:DaysToRefund") ?? 3, 1, 60);

    private static string ResolveActorRole(ClaimsPrincipal principal)
    {
        if (VenueAccess.IsAdmin(principal))
        {
            return "ADMIN";
        }
        if (VenueAccess.HasRole(principal, "OWNER"))
        {
            return "OWNER";
        }
        if (VenueAccess.HasRole(principal, "STAFF"))
        {
            return "STAFF";
        }
        return "UNKNOWN";
    }

    private async Task<int> RequireBookingScopeAsync(
        int bookingId,
        ClaimsPrincipal principal,
        string requiredPermission,
        CancellationToken token)
    {
        var actorId = VenueAccess.UserId(principal);
        if (!actorId.HasValue || !principal.HasClaim("permission", requiredPermission))
        {
            throw new BookingRequestException(403, "Bạn không có quyền thực hiện thao tác này.");
        }
        if (!VenueAccess.IsAdmin(principal)
            && !VenueAccess.HasRole(principal, "OWNER")
            && !VenueAccess.HasRole(principal, "STAFF"))
        {
            throw new BookingRequestException(403, "Bạn không có quyền thực hiện thao tác này.");
        }
        if (!VenueAccess.IsAdmin(principal))
        {
            var venueIds = VenueAccess.OperationalVenues(context, principal).Select(v => v.Id);
            var courtIds = await context.BookingDetails
                .AsNoTracking()
                .Where(d => d.BookingId == bookingId)
                .Select(d => d.CourtId)
                .Distinct()
                .ToListAsync(token);
            var inScope = courtIds.Count > 0 && await context.Courts.AsNoTracking()
                .Where(c => courtIds.Contains(c.Id)).AllAsync(c => venueIds.Contains(c.VenueId), token);
            if (!inScope)
            {
                throw new BookingRequestException(403, "Đơn đặt sân không thuộc phạm vi cơ sở bạn quản lý.");
            }
        }

        return actorId.Value;
    }

    public async Task<BookingPaymentReceipt> CreatePaymentQrAsync(
        int bookingId,
        ClaimsPrincipal principal,
        PayOSPaymentService payOS,
        CancellationToken token)
    {
        await RequireBookingScopeAsync(bookingId, principal, Permissions.ManageBookings, token);
        var booking = await context.Bookings
            .AsNoTracking()
            .SingleOrDefaultAsync(b => b.Id == bookingId, token)
            ?? throw new BookingRequestException(404, "Không tìm thấy đơn đặt sân.");
        if (booking.Status != BookingStatus.Pending)
        {
            throw new BookingRequestException(409, "Chỉ có thể tạo QR thanh toán cho đơn đang chờ thanh toán.");
        }
        if (policy.IsExpired(booking))
        {
            throw new BookingRequestException(409, "Đơn đặt sân đã hết hạn giữ chỗ.", code: "BOOKING_HOLD_EXPIRED");
        }
        return await payOS.StartForAdminAsync(bookingId);
    }

    public async Task<object> ConfirmCashAsync(
        int bookingId,
        ClaimsPrincipal principal,
        ConfirmCashBookingRequest request,
        CancellationToken token)
    {
        var actorId = await RequireBookingScopeAsync(bookingId, principal, Permissions.ManageBookings, token);
        var actorRole = ResolveActorRole(principal);
        var utcNow = policy.UtcNow;
        var localNow = VenueClock.ToVenueLocal(utcNow);

        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await context.Bookings
            .Include(b => b.Payments)
            .SingleOrDefaultAsync(b => b.Id == bookingId, token)
            ?? throw new BookingRequestException(404, "Không tìm thấy đơn đặt sân.");

        if (booking.BookingGroupId.HasValue)
        {
            throw new BookingRequestException(409, "Đơn thuộc nhóm đặt sân cố định, không xác nhận lẻ.");
        }
        if (booking.Status == BookingStatus.Confirmed && booking.Payments.Any(p => p.Status == PaymentStatus.Success))
        {
            throw new BookingRequestException(
                409,
                "Đơn đặt sân đã được thanh toán và xác nhận trước đó.",
                code: "ALREADY_CONFIRMED");
        }
        if (booking.Status != BookingStatus.Pending)
        {
            throw new BookingRequestException(409, "Chỉ có thể xác nhận tiền mặt cho đơn đang ở trạng thái chờ thanh toán.");
        }
        if (policy.IsExpired(booking))
        {
            throw new BookingRequestException(409, "Đơn đặt sân đã hết hạn giữ chỗ.", code: "BOOKING_HOLD_EXPIRED");
        }
        if (booking.Payments.Any(p => p.Status == PaymentStatus.Success))
        {
            throw new BookingRequestException(409, "Đơn đã có giao dịch thanh toán thành công.");
        }
        var details = await (from detail in context.BookingDetails.AsNoTracking()
                             join court in context.Courts.AsNoTracking() on detail.CourtId equals court.Id
                             join venue in context.Venues.AsNoTracking() on court.VenueId equals venue.Id
                             join slot in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals slot.Id
                             where detail.BookingId == bookingId
                             orderby detail.Id
                             select new
                             {
                                 Detail = detail,
                                 venue.OwnerId,
                                 VenueId = venue.Id,
                                 slot.StartTime,
                                 slot.EndTime
                             })
            .ToListAsync(token);

        if (details.Count == 0)
        {
            throw new BookingRequestException(409, "Đơn đặt sân không có khung giờ hợp lệ.");
        }
        if (details.Any(d => d.Detail.Date.Date + d.StartTime <= localNow))
        {
            throw new BookingRequestException(409, "Khung giờ của đơn đã bắt đầu hoặc đã qua.");
        }
        // Q8: If hold expired, still allow cash confirmation as long as no other booking/match/session took the slot.
        var holdWasExpired = policy.IsExpired(booking);
        var maxAllowedOverlaps = holdWasExpired ? 0 : 1;
        foreach (var d in details)
        {
            var start = d.Detail.Date.Date + d.StartTime;
            var end = d.Detail.Date.Date + d.EndTime;
            var occupancy = await usage.ReadAsync(d.Detail.CourtId, start, end);
            if (!occupancy.IsKnown)
            {
                throw new BookingRequestException(503, CourtUsageReader.UnavailableMessage);
            }
            var overlapping = occupancy.Reservations.Count(r => r.Start < end && r.End > start);
            if (overlapping > maxAllowedOverlaps)
            {
                throw new BookingRequestException(
                    409,
                    "Khung giờ sân đã bị đơn khác chiếm dụng, không thể xác nhận tiền mặt.",
                    code: "SLOT_OCCUPIED");
            }
        }

        var voucherReason = await BookingVoucherPricing.ConsumeAsync(context, booking, utcNow);
        if (voucherReason != "")
        {
            throw new BookingRequestException(
                409,
                "Voucher của đơn không còn khả dụng để áp dụng.",
                code: voucherReason);
        }
        await PendingBookingService.InvalidateAttemptsAsync(context, booking.Id, "ADMIN_CASH_CONFIRMED");

        var received = request.ReceivedAmount ?? booking.TotalAmount;
        if (received < 0)
        {
            throw new BookingRequestException(400, "Số tiền thực thu không hợp lệ.");
        }
        var beforeJson = JsonSerializer.Serialize(new
        {
            status = booking.Status.ToString(),
            booking.TotalAmount,
            holdWasExpired
        });

        var payment = new Payment
        {
            BookingId = booking.Id,
            Amount = booking.TotalAmount,
            ReceivedAmount = received,
            PaymentMethod = PaymentMethod.Cash,
            Status = PaymentStatus.Success,
            PaidAt = utcNow,
            IsMock = false,
            PriceRevision = booking.PriceRevision,
            RequestId = (request.RequestId ?? Guid.NewGuid()).ToString("D")
        };
        context.Payments.Add(payment);

        var detailPriceTotal = details.Sum(d => d.Detail.Price);
        decimal allocated = 0;
        for (var i = 0; i < details.Count; i++)
        {
            var d = details[i];
            var share = i == details.Count - 1
                ? booking.TotalAmount - allocated
                : (detailPriceTotal > 0 ? decimal.Floor(booking.TotalAmount * d.Detail.Price / detailPriceTotal) : 0m);
            context.PaymentAllocations.Add(new PaymentAllocation
            {
                Payment = payment,
                BookingDetailId = d.Detail.Id,
                OwnerId = d.OwnerId,
                VenueId = d.VenueId,
                CourtId = d.Detail.CourtId,
                Amount = share
            });
            allocated += share;
        }

        booking.Status = BookingStatus.Confirmed;

        context.BookingAuditLogs.Add(new BookingAuditLog
        {
            BookingId = booking.Id,
            Action = "CONFIRM_CASH",
            ActorUserId = actorId,
            ActorRole = actorRole,
            ReasonText = string.IsNullOrWhiteSpace(request.Note) ? "Xác nhận thanh toán tiền mặt" : request.Note.Trim(),
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                status = "Confirmed",
                paymentMethod = "Cash",
                receivedAmount = received
            }),
            CreatedAtUtc = utcNow
        });

        await context.SaveChangesAsync(token);
        await scope.CommitAsync();

        return new
        {
            bookingId = booking.Id,
            status = "CONFIRMED",
            paymentId = payment.Id,
            paymentMethod = "CASH",
            amount = payment.Amount,
            receivedAmount = payment.ReceivedAmount
        };
    }

    public async Task<object> CancelAsync(
        int bookingId,
        ClaimsPrincipal principal,
        AdminCancelBookingRequest request,
        CancellationToken token)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is < 1 or > 500)
        {
            throw new BookingRequestException(400, "Lý do hủy phải từ 1 đến 500 ký tự.");
        }
        var actorId = await RequireBookingScopeAsync(bookingId, principal, Permissions.ManageBookings, token);
        var actorRole = ResolveActorRole(principal);
        var utcNow = policy.UtcNow;

        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await context.Bookings
            .Include(b => b.BookingDetails)
            .Include(b => b.Payments)
            .SingleOrDefaultAsync(b => b.Id == bookingId, token)
            ?? throw new BookingRequestException(404, "Không tìm thấy đơn đặt sân.");

        if (booking.BookingGroupId.HasValue)
        {
            throw new BookingRequestException(409, "Cần xử lý hủy trên cả nhóm đặt sân cố định.");
        }
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Rejected)
        {
            throw new BookingRequestException(409, "Đơn đặt sân đã bị hủy hoặc từ chối trước đó.");
        }
        if (booking.Status == BookingStatus.Completed)
        {
            throw new BookingRequestException(409, "Không thể hủy đơn đặt sân đã hoàn thành.");
        }
        if (booking.Status == BookingStatus.Pending && policy.IsExpired(booking))
        {
            throw new BookingRequestException(409, "Đơn đặt sân đã hết hạn giữ chỗ.", code: "BOOKING_HOLD_EXPIRED");
        }
        var detailIds = booking.BookingDetails.Select(d => d.Id).ToList();
        if (detailIds.Count > 0
            && (
            await context.CourtUseSessions.AnyAsync(s => detailIds.Contains(s.BookingDetailId), token)
                ||
            await context.BookingAttendances.AnyAsync(a => detailIds.Contains(a.BookingDetailId)
                && a.CheckedInAt != null, token)))
        {
            throw new BookingRequestException(409, "Đơn đặt sân đã check-in hoặc đang sử dụng sân, không thể hủy.");
        }
        var beforeJson = JsonSerializer.Serialize(new
        {
            status = booking.Status.ToString(),
            booking.RefundStatus
        });

        booking.Status = BookingStatus.Cancelled;
        booking.CancellationReason = "ADMIN_CANCELLED";
        booking.CancelReasonText = reason;
        booking.CancelledByUserId = actorId;
        booking.CancelledByRole = actorRole;
        booking.CancelledAtUtc = utcNow;

        await PendingBookingService.InvalidateAttemptsAsync(context, booking.Id, "ADMIN_CANCELLED");
        await PendingBookingService.ReleaseVoucherReservationAsync(context, booking.Id);

        var successPayments = booking.Payments.Where(p => p.Status == PaymentStatus.Success).ToList();
        if (successPayments.Count > 0)
        {
            var paidAmount = successPayments.Sum(p => p.Amount);
            booking.RefundStatus = "REFUND_PENDING";
            booking.RefundAmount = paidAmount;
            booking.RefundDueAtUtc = utcNow.AddDays(RefundDays);
            foreach (var p in successPayments)
            {
                p.ReconciliationReason ??= "ADMIN_CANCELLED_REFUND_REQUIRED";
            }
        }
        else
        {
            booking.RefundStatus = "NOT_REQUIRED";
            booking.RefundAmount = null;
            booking.RefundDueAtUtc = null;
        }

        if (string.Equals(booking.BookingType, "OPEN_PLAY", StringComparison.OrdinalIgnoreCase))
        {
            var joinedCount = await context.BookingParticipants.CountAsync(
                p => p.BookingId == booking.Id && p.Status == "JOINED", token)
                + (booking.OpenPlayExistingGroupSize ?? 1) - 1;

            await BookingNotificationEnqueuer.EnqueueOpenPlayCancellationAsync(
                context,
                booking,
                BookingNotificationTypes.OpenPlayAdminCancelled,
                reason,
                joinedCount,
                booking.MinPlayers ?? 2,
                RefundDays,
                utcNow,
                token);
        }

        context.BookingAuditLogs.Add(new BookingAuditLog
        {
            BookingId = booking.Id,
            Action = "ADMIN_CANCEL",
            ActorUserId = actorId,
            ActorRole = actorRole,
            ReasonText = reason,
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                status = "Cancelled",
                refundStatus = booking.RefundStatus,
                refundAmount = booking.RefundAmount
            }),
            CreatedAtUtc = utcNow
        });

        await context.SaveChangesAsync(token);
        await scope.CommitAsync();

        return new
        {
            bookingId = booking.Id,
            status = "CANCELLED",
            reason = booking.CancelReasonText,
            refundStatus = booking.RefundStatus,
            refundAmount = booking.RefundAmount,
            refundDueAtUtc = booking.RefundDueAtUtc
        };
    }

    public async Task<object> MarkRefundedAsync(
        int bookingId,
        ClaimsPrincipal principal,
        MarkRefundedRequest request,
        CancellationToken token)
    {
        var actorId = await RequireBookingScopeAsync(bookingId, principal, Permissions.RefundPayment, token);
        var actorRole = ResolveActorRole(principal);
        var utcNow = policy.UtcNow;

        if (request.Note?.Trim().Length > 500)
        {
            throw new BookingRequestException(400, "Ghi chú hoàn tiền tối đa 500 ký tự.");
        }
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await context.Bookings.SingleOrDefaultAsync(b => b.Id == bookingId, token)
            ?? throw new BookingRequestException(404, "Không tìm thấy đơn đặt sân.");

        if (booking.RefundStatus == "REFUNDED")
        {
            return new
            {
                bookingId = booking.Id,
                refundStatus = booking.RefundStatus,
                refundAmount = booking.RefundAmount,
                refundedAtUtc = booking.RefundedAtUtc,
                refundNote = booking.RefundNote
            };
        }

        if (booking.RefundStatus != "REFUND_PENDING")
        {
            throw new BookingRequestException(409, "Đơn đặt sân không ở trạng thái chờ hoàn tiền.");
        }
        var beforeJson = JsonSerializer.Serialize(new
        {
            booking.RefundStatus,
            booking.RefundAmount
        });
        booking.RefundStatus = "REFUNDED";
        booking.RefundedAtUtc = utcNow;
        booking.RefundMarkedByUserId = actorId;
        booking.RefundNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        context.BookingAuditLogs.Add(new BookingAuditLog
        {
            BookingId = booking.Id,
            Action = "MARK_REFUNDED",
            ActorUserId = actorId,
            ActorRole = actorRole,
            ReasonText = booking.RefundNote ?? "Xác nhận đã hoàn tiền",
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new
            {
                booking.RefundStatus,
                booking.RefundAmount,
                booking.RefundedAtUtc
            }),
            CreatedAtUtc = utcNow
        });

        await context.SaveChangesAsync(token);
        await scope.CommitAsync();

        return new
        {
            bookingId = booking.Id,
            refundStatus = booking.RefundStatus,
            refundAmount = booking.RefundAmount,
            refundedAtUtc = booking.RefundedAtUtc,
            refundNote = booking.RefundNote
        };
    }

    public async Task<object> UpdateOpenPlayJoinDeadlineAsync(
        int bookingId,
        ClaimsPrincipal principal,
        AdminUpdateJoinDeadlineRequest request,
        CancellationToken token)
    {
        var actorId = await RequireBookingScopeAsync(bookingId, principal, Permissions.ManageBookings, token);
        var actorRole = ResolveActorRole(principal);
        var utcNow = policy.UtcNow;
        var localNow = VenueClock.ToVenueLocal(utcNow);

        if (request.Reason?.Trim().Length > 500)
        {
            throw new BookingRequestException(400, "Lý do tối đa 500 ký tự.");
        }
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await context.Bookings.SingleOrDefaultAsync(
            b => b.Id == bookingId && b.BookingType == "OPEN_PLAY", token)
            ?? throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");

        if (booking.Status != BookingStatus.Confirmed || booking.OpenPlayClosedAt.HasValue)
        {
            throw new BookingRequestException(409, "Chỉ có thể sửa hạn chốt cho kèo Open Play đã xác nhận và chưa đóng.");
        }
        var slots = await (from detail in context.BookingDetails.AsNoTracking()
                           join slot in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals slot.Id
                           where detail.BookingId == bookingId
                           select new
                           {
                               detail.Date,
                               slot.StartTime
                           }).ToListAsync(token);
        if (slots.Count == 0)
        {
            throw new BookingRequestException(409, "Buổi chơi chưa có khung giờ hợp lệ.");
        }
        var startLocal = slots.Min(s => s.Date.Date + s.StartTime);
        if (startLocal <= localNow)
        {
            throw new BookingRequestException(409, "Buổi chơi đã bắt đầu, không thể sửa hạn chốt.");
        }
        OpenPlayDeadlinePolicy.Validate(request.JoinDeadline, startLocal, localNow);

        var beforeJson = JsonSerializer.Serialize(new { joinDeadline = booking.JoinDeadline });
        booking.JoinDeadline = request.JoinDeadline;
        booking.OpenPlayAutoCancelProcessedAt = null;

        context.BookingAuditLogs.Add(new BookingAuditLog
        {
            BookingId = booking.Id,
            Action = "UPDATE_JOIN_DEADLINE",
            ActorUserId = actorId,
            ActorRole = actorRole,
            ReasonText = string.IsNullOrWhiteSpace(request.Reason) ? "Cập nhật thời gian chốt tham gia" : request.Reason.Trim(),
            BeforeJson = beforeJson,
            AfterJson = JsonSerializer.Serialize(new { joinDeadline = booking.JoinDeadline }),
            CreatedAtUtc = utcNow
        });

        await context.SaveChangesAsync(token);
        await scope.CommitAsync();

        return new
        {
            bookingId = booking.Id,
            joinDeadline = booking.JoinDeadline
        };
    }
}
