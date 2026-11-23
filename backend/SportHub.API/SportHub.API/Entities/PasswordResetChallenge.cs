namespace SportHub.API.Entities;

// One replaceable challenge per account; no plaintext destination, OTP or reset grant.
public sealed class PasswordResetChallenge
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public User User { get; set; } = null!;
    public string Nonce { get; set; } = "";
    public string EmailMac { get; set; } = "";
    public string CredentialVersion { get; set; } = "";
    public string? OtpMac { get; set; }
    public string? GrantHash { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? GrantExpiresAt { get; set; }
    public DateTime? ConsumedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public int Attempts { get; set; }
    public string State { get; set; } = "PENDING";
}
