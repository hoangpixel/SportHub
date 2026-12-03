using System.ComponentModel.DataAnnotations;

namespace SportHub.API.Entities;

// Sandbox-only data. No credentials or raw webhook bodies are persisted.
public sealed class BankHubConnection
{
    [Key] public int OwnerId { get; set; }
    [MaxLength(64)] public string CompanyXid { get; set; } = "";
    [MaxLength(64)] public string? LinkTokenXid { get; set; }
    [MaxLength(64)] public string? AccountXid { get; set; }
    [MaxLength(64)] public string? AccountNumber { get; set; }
    [MaxLength(10)] public string? BankBin { get; set; }
    public bool Verified { get; set; }
    [MaxLength(32)] public string State { get; set; } = "NOT_LINKED";
    [MaxLength(150)] public string? ExpectedHolderName { get; set; }
    [MaxLength(150)] public string? AccountHolderName { get; set; }
    [MaxLength(200)] public string? ReviewReason { get; set; }
    public bool Suspended { get; set; }
    [MaxLength(500)] public string? SuspensionReason { get; set; }
    [MaxLength(32)] public string? LinkPurpose { get; set; }
    [MaxLength(2000)] public string? HostedLinkUrl { get; set; }
    public DateTime? LinkExpiresAtUtc { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
}

public sealed class BankHubAttempt
{
    [Key] public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public int OwnerId { get; set; }
    [MaxLength(64)] public string? CompanyXid { get; set; }
    [MaxLength(150)] public string? AccountHolderName { get; set; }
    [MaxLength(64)] public string AccountXid { get; set; } = "";
    [MaxLength(64)] public string AccountNumber { get; set; } = "";
    [MaxLength(10)] public string BankBin { get; set; } = "";
    [MaxLength(32)] public string Code { get; set; } = "";
}

public sealed class BankHubEvent
{
    [Key, MaxLength(160)] public string Key { get; set; } = "";
    public int? PaymentId { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(64)] public string Outcome { get; set; } = "";
    public DateTime ReceivedAtUtc { get; set; }
    public int? OwnerId { get; set; }
    [MaxLength(128)] public string? TransactionId { get; set; }
    [MaxLength(64)] public string? AccountXid { get; set; }
    [MaxLength(1000)] public string? ReviewNote { get; set; }
    public int? ReviewedByAdminId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
}
