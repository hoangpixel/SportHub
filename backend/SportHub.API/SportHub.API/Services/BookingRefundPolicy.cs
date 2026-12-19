namespace SportHub.API.Services;

public static class BookingRefundPolicy
{
    public const string Version = "A-20261110";

    public static int FreeWindowMinutes(DateTime paidAt, DateTime startsAt)
    {
        if (paidAt >= startsAt)
        {
            throw new BookingRequestException(409, "Invalid successful payment time.");
        }
        var lead = startsAt - paidAt;
        return lead >= TimeSpan.FromMinutes(120) ? 20 : lead >= TimeSpan.FromMinutes(15) ? 15 : 5;
    }

    public static int Percentage(DateTime now, DateTime startsAt, DateTime paidAt)
    {
        var free = FreeWindowMinutes(paidAt, startsAt);
        if (now < paidAt || now >= startsAt)
        {
            throw new BookingRequestException(409, "Khong the huy khi da den gio choi hoac thoi diem thanh toan khong hop le.");
        }
        var age = now - paidAt;
        if (age <= TimeSpan.FromMinutes(free))
        {
            return 100;
        }
        var lead = startsAt - paidAt;
        var remaining = startsAt - now;
        var basis = lead > TimeSpan.FromMinutes(180) ? RemainingPercentage(remaining)
            : lead > TimeSpan.FromMinutes(120) ? Math.Max(RemainingPercentage(remaining), 60)
            : remaining < TimeSpan.FromMinutes(10) ? 60 : age <= TimeSpan.FromMinutes(60) ? 80 : 70;
        var excess = age - TimeSpan.FromMinutes(free);
        if (excess <= TimeSpan.FromMinutes(5))
        {
            return Math.Max(basis, 90);
        }
        if (excess <= TimeSpan.FromMinutes(10))
        {
            return Math.Max(basis, 80);
        }
        return basis;
    }

    private static int RemainingPercentage(TimeSpan remaining) => remaining >= TimeSpan.FromHours(12) ? 100
        : remaining >= TimeSpan.FromHours(8) ? 90 : remaining >= TimeSpan.FromHours(4) ? 80
        : remaining >= TimeSpan.FromHours(2) ? 70 : 50;

    public static decimal Amount(decimal paidAmount, int percentage)
    {
        if (paidAmount < 0 || decimal.Round(paidAmount, 2) != paidAmount || percentage is < 0 or > 100)
        {
            throw new BookingRequestException(409, "Invalid paid amount or refund percentage.");
        }
        return decimal.Round(paidAmount * percentage / 100, 2, MidpointRounding.AwayFromZero);
    }
}
