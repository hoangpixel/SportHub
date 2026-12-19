using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs;

public sealed record VenueGeocodeRequest : IValidatableObject
{
    [Required, StringLength(255, MinimumLength = 5)]
    public string Street { get; set; } = string.Empty;
    [StringLength(100)]
    public string? Ward { get; set; }
    [StringLength(100)]
    public string? District { get; set; }
    [Required, StringLength(100, MinimumLength = 2)]
    public string City { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Street?.Trim().Length < 5)
        {
            yield return new ValidationResult("Số nhà, tên đường phải có ít nhất 5 ký tự.", [nameof(Street)]);
        }
        if (City?.Trim().Length < 2)
        {
            yield return new ValidationResult("Tỉnh/thành phố phải có ít nhất 2 ký tự.", [nameof(City)]);
        }
        if (string.IsNullOrWhiteSpace(Ward) && string.IsNullOrWhiteSpace(District))
        {
            yield return new ValidationResult("Cần thêm phường/xã hoặc quận/huyện để tìm vị trí.", [nameof(Ward), nameof(District)]);
        }
    }

    public string Query => string.Join(", ", new[] { Street, Ward, District, City, "Vietnam" }
        .Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part!.Trim()));

    public VenueGeocodeRequest Trimmed() => this with
    {
        Street = Street.Trim(),
        Ward = Ward?.Trim() ?? "",
        District = District?.Trim() ?? "",
        City = City.Trim()
    };
}

public sealed record VenueGeocodeLocation(decimal Latitude, decimal Longitude, string DisplayName,
    string MatchLevel = "exact", string Provider = "mapbox", bool CanSave = false);
public sealed record VenueGeocodeResponse(VenueGeocodeLocation? Location);
