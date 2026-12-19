using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public static class OpenPlayDeadlinePolicy
{
    public static readonly TimeSpan MinimumLeadTimeBeforeStart = TimeSpan.FromHours(1);

    public static void Validate(DateTime joinDeadlineLocal, DateTime startTimeLocal, DateTime nowLocal)
    {
        VenueClock.RequireUnspecifiedLocal(joinDeadlineLocal, "Hạn tham gia");
        if (joinDeadlineLocal <= nowLocal)
        {
            throw new BookingRequestException(
                400,
                "Hạn tham gia phải ở thời điểm trong tương lai.",
                code: "INVALID_JOIN_DEADLINE");
        }
        var latestAllowed = startTimeLocal.Subtract(MinimumLeadTimeBeforeStart);
        if (joinDeadlineLocal > latestAllowed)
        {
            throw new BookingRequestException(
                400,
                "Hạn tham gia phải trước giờ bắt đầu ít nhất 1 tiếng.",
                code: "INVALID_JOIN_DEADLINE");
        }
    }
}

public sealed record LeaveEligibility(bool CanLeave, string? Code, string? Reason);

public static class OpenPlayRules
{
    public static LeaveEligibility EvaluateParticipantLeave(
        Booking booking,
        int userId,
        bool isJoined,
        DateTime startLocal,
        DateTime nowLocal)
    {
        if (booking.UserId.HasValue && booking.UserId.Value == userId)
        {
            return new(false, "HOST_CANNOT_LEAVE", "Chủ kèo không thể rời buổi chơi.");
        }
        if (!isJoined)
        {
            return new(false, "NOT_JOINED", "Bạn chưa tham gia buổi chơi này.");
        }
        if (booking.Status != BookingStatus.Confirmed || booking.OpenPlayClosedAt.HasValue || startLocal <= nowLocal)
        {
            return new(false, "OPEN_PLAY_CLOSED", "Không thể rời buổi chơi sau khi buổi chơi đã bắt đầu hoặc đóng.");
        }
        if (booking.JoinDeadline.HasValue && nowLocal >= booking.JoinDeadline.Value)
        {
            return new(
                false,
                "LEAVE_LOCKED_AFTER_CUTOFF",
                "Đã đến hoặc quá thời điểm chốt danh sách, bạn không thể rời buổi chơi.");
        }
        return new(true, null, null);
    }
}
