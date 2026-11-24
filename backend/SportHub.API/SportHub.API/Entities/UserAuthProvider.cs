namespace SportHub.API.Entities;

// External identity is keyed by provider/subject, never by mutable email.
public sealed class UserAuthProvider
{
    public const string Google = "GOOGLE";
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Provider { get; set; } = Google;
    public string ProviderSubject { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public User User { get; set; } = null!;
}
