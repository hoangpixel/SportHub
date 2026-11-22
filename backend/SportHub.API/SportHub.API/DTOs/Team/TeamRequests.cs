using System.ComponentModel.DataAnnotations;
using SportHub.API.Helpers;

namespace SportHub.API.DTOs.Team;

public class TeamFields
{
    [Required, MaxLength(150)] public string Name { get; set; } = string.Empty;
    [MaxLength(10000)] public string? Description { get; set; }
    [RegularExpression("^$", ErrorMessage = "Logo chỉ được cập nhật qua endpoint upload file.")]
    public string? LogoUrl { get; set; }
}

public sealed class CreateTeamRequest : TeamFields
{
    [Range(1, int.MaxValue)] public int SportId { get; set; }
}

// Sport and owner cannot be changed after creation.
public sealed class UpdateTeamRequest : TeamFields { }

public sealed class TeamStatusRequest
{
    [Required, RegularExpression("^(ACTIVE|INACTIVE)$")]
    public string Status { get; set; } = string.Empty;
}

public sealed class InviteTeamMemberRequest
{
    [Required, EmailAddress, MaxLength(150)] public string Email { get; set; } = string.Empty;
}

public sealed class TeamQuery
{
    [Range(1, int.MaxValue)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int Size { get; set; } = 12;
    [MaxLength(150)] public string? Keyword { get; set; }
    [Range(1, int.MaxValue)] public int? SportId { get; set; }
    [RegularExpression("^(ACTIVE|INACTIVE)$")] public string? Status { get; set; }
}
