using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class BookingRefundPolicyTests
{
    private static readonly DateTime StartsAt = new(2030, 1, 2, 8, 0, 0, DateTimeKind.Utc);
    [Theory]
    [InlineData(7260, 1260, 90)]
    [InlineData(7200, 1200, 100)]
    [InlineData(840, 360, 90)]
    [InlineData(14400, 1199, 100)]
    [InlineData(14400, 1200, 100)]
    [InlineData(14400, 1201, 90)]
    [InlineData(3600, 899, 100)]
    [InlineData(3600, 900, 100)]
    [InlineData(3600, 901, 90)]
    [InlineData(840, 299, 100)]
    [InlineData(840, 300, 100)]
    [InlineData(840, 301, 90)]
    [InlineData(14400, 1499, 90)]
    [InlineData(14400, 1500, 90)]
    [InlineData(14400, 1501, 80)]
    [InlineData(14400, 1799, 80)]
    [InlineData(14400, 1800, 80)]
    [InlineData(14400, 1801, 70)]
    [InlineData(3600, 1199, 90)]
    [InlineData(3600, 1200, 90)]
    [InlineData(3600, 1201, 80)]
    [InlineData(3600, 1499, 80)]
    [InlineData(3600, 1500, 80)]
    [InlineData(3600, 1501, 80)]
    [InlineData(840, 599, 90)]
    [InlineData(840, 600, 90)]
    [InlineData(840, 601, 80)]
    [InlineData(840, 831, 80)]
    [InlineData(7200, 3599, 80)]
    [InlineData(7200, 3600, 80)]
    [InlineData(7200, 3601, 70)]
    [InlineData(7200, 6599, 70)]
    [InlineData(7200, 6600, 70)]
    [InlineData(7200, 6601, 60)]
    [InlineData(10801, 7800, 50)]
    [InlineData(10800, 7800, 60)]
    [InlineData(10799, 7800, 60)]
    [InlineData(7201, 3900, 60)]
    [InlineData(7200, 3900, 70)]
    [InlineData(7199, 3900, 70)]
    [InlineData(901, 420, 100)]
    [InlineData(900, 420, 100)]
    [InlineData(899, 420, 90)]
    [InlineData(1200, 599, 100)]
    [InlineData(1200, 600, 100)]
    [InlineData(1200, 601, 100)]
    [InlineData(900, 899, 100)]
    [InlineData(840, 839, 80)]
    [InlineData(7200, 7199, 60)]
    public void PolicyAVersionBoundaries(int leadSeconds, int ageSeconds, int expected)
    {
        var paidAt = StartsAt.AddSeconds(-leadSeconds);
        Assert.Equal(expected, BookingRefundPolicy.Percentage(paidAt.AddSeconds(ageSeconds), StartsAt, paidAt));
        Assert.Equal("A-20261110", BookingRefundPolicy.Version);
    }
    [Theory]
    [InlineData(86400, 100)]
    [InlineData(43201, 100)]
    [InlineData(43200, 100)]
    [InlineData(43199, 90)]
    [InlineData(28801, 90)]
    [InlineData(28800, 90)]
    [InlineData(28799, 80)]
    [InlineData(14401, 80)]
    [InlineData(14400, 80)]
    [InlineData(14399, 70)]
    [InlineData(7201, 70)]
    [InlineData(7200, 70)]
    [InlineData(7199, 50)]
    [InlineData(1, 50)]
    public void RemainingTimeBoundaries(int remainingSeconds, int expected) =>
        Assert.Equal(expected, BookingRefundPolicy.Percentage(StartsAt.AddSeconds(-remainingSeconds), StartsAt, StartsAt.AddDays(-2)));
    [Theory]
    [InlineData(7200, 20)]
    [InlineData(7199, 15)]
    [InlineData(900, 15)]
    [InlineData(899, 5)]
    public void FreeWindowUsesExactPaymentLead(int leadSeconds, int expected) =>
        Assert.Equal(expected, BookingRefundPolicy.FreeWindowMinutes(StartsAt.AddSeconds(-leadSeconds), StartsAt));
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3600)]
    public void RejectsAtOrAfterStart(int seconds) => Assert.Throws<BookingRequestException>(() =>
        BookingRefundPolicy.Percentage(StartsAt.AddSeconds(seconds), StartsAt, StartsAt.AddDays(-2)));
    [Fact]
    public void RoundsAndValidatesAmountsAndClock()
    {
        Assert.Equal(0.01m, BookingRefundPolicy.Amount(0.01m, 50));
        Assert.Equal(0m, BookingRefundPolicy.Amount(0, 100));
        Assert.Equal(218400m, BookingRefundPolicy.Amount(312000, 70));
        Assert.Throws<BookingRequestException>(() => BookingRefundPolicy.Amount(-1, 100));
        Assert.Throws<BookingRequestException>(() => BookingRefundPolicy.Amount(0.006m, 100));
        Assert.Throws<BookingRequestException>(() => BookingRefundPolicy.Amount(1, 101));
        Assert.Throws<BookingRequestException>(() => BookingRefundPolicy.FreeWindowMinutes(StartsAt, StartsAt));
        Assert.Throws<BookingRequestException>(() => BookingRefundPolicy.Percentage(StartsAt.AddHours(-2), StartsAt, StartsAt.AddHours(-1)));
    }
}
