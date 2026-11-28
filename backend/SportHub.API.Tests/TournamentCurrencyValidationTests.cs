using System.ComponentModel.DataAnnotations;
using System.Globalization;
using SportHub.API.DTOs;
using Xunit;

namespace SportHub.API.Tests;

public sealed class TournamentCurrencyValidationTests
{
    [Theory]
    [InlineData("vi-VN")]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    public void EntryFeeRangeUsesTheSameDecimalLimitsInEveryRuntimeCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            foreach (var amount in new[] { 0m, 1234.56m, 9999999999.99m, -0.01m, 10000000000m })
            {
                var request = new CreateTournamentRequest { EntryFee = amount };
                var context = new ValidationContext(request) { MemberName = nameof(request.EntryFee) };
                Assert.Equal(amount >= 0 && amount <= 9999999999.99m,
                    Validator.TryValidateProperty(amount, context, new List<ValidationResult>()));
            }
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
