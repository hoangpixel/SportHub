namespace SportHub.API.DTOs.OpenPlay;

public sealed class OpenPlayQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int? SportId { get; set; }
    public int? VenueId { get; set; }
    public int? CourtId { get; set; }
    public DateOnly? DateFrom { get; set; }
    public DateOnly? DateTo { get; set; }
    public string? Keyword { get; set; }
    public bool OnlyAvailable { get; set; }
    public bool JoinedOnly { get; set; }
}

public sealed record OpenPlayPage(int Page, int PageSize, int TotalItems, int TotalPages, IReadOnlyList<OpenPlaySessionDto> Items);

public sealed class OpenPlaySessionDto
{
    public int Id { get; init; }
    public string BookingCode { get; init; } = string.Empty;
    public string BookingStatus { get; init; } = string.Empty;
    public string RegistrationStatus { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Level { get; init; } = string.Empty;
    public DateTime StartsAt { get; init; }
    public DateTime EndsAt { get; init; }
    public DateTime JoinDeadline { get; init; }
    public int MinPlayers { get; init; }
    public int MaxPlayers { get; init; }
    public int ParticipantCount { get; init; }
    public int AvailableSlots { get; init; }
    public int CurrentUserGroupSize { get; init; }
    public bool MinimumReached { get; init; }
    public string? CurrentUserParticipationStatus { get; init; }
    public decimal TotalAmount { get; init; }
    public decimal EstimatedAmountPerPlayer { get; init; }
    public OpenPlayHostDto Host { get; init; } = new();
    public OpenPlaySportDto Sport { get; init; } = new();
    public OpenPlayCourtDto Court { get; init; } = new();
    public OpenPlayVenueDto Venue { get; init; } = new();
    public IReadOnlyList<OpenPlayParticipantDto> Participants { get; init; } = [];
}

public sealed record OpenPlayHostDto(int Id = 0, string Name = "", string? AvatarUrl = null);
public sealed record OpenPlaySportDto(int Id = 0, string Name = "", string? IconUrl = null);
public sealed record OpenPlayCourtDto(int Id = 0, string Name = "");
public sealed record OpenPlayVenueDto(
    int Id = 0, string Name = "", string Address = "", string? Ward = null, string? District = null,
    string? City = null, string? ImageUrl = null);

public sealed record OpenPlayParticipantDto(
    int Id, string Type, string Name, string? AvatarUrl, string Status, bool IsHost, int? UserId = null);

public sealed record ManagedOpenPlayParticipantDto(
    int Id, string Type, string Name, string? Phone, string? AddedByName, string Status, DateTime JoinedAt, DateTime? LeftAt,
    int? UserId = null);

public sealed record OpenPlayUserOptionDto(int Id, string Username, string? FullName, string? AvatarUrl);

public sealed class AddOpenPlayGuestRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(150, MinimumLength = 2)]
    public string GuestName { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.StringLength(20, MinimumLength = 8)]
    public string GuestPhone { get; set; } = string.Empty;

    [System.ComponentModel.DataAnnotations.Range(1, 100)]
    public int Quantity { get; set; } = 1;
}

public sealed class AddOpenPlayUserRequest
{
    [System.ComponentModel.DataAnnotations.Range(1, int.MaxValue)]
    public int? UserId { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(50, MinimumLength = 2)]
    public string? Username { get; set; }

    [System.ComponentModel.DataAnnotations.Range(1, 100)]
    public int Quantity { get; set; } = 1;
}

public sealed class JoinOpenPlayRequest
{
    [System.ComponentModel.DataAnnotations.Range(1, 100)]
    public int Quantity { get; set; } = 1;
}
