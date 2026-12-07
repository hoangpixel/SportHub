using System.ComponentModel.DataAnnotations;
namespace SportHub.API.Entities;

public sealed class SePayAttempt
{
    [Key] public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public int OwnerId { get; set; }
    [MaxLength(32)] public string AccountNumber { get; set; } = "";
    [MaxLength(32)] public string Code { get; set; } = "";
    public bool TestMode { get; set; }
    public int? ReceiverAccountId { get; set; }
    [MaxLength(32)] public string Bank { get; set; } = "MBBank";
    [MaxLength(150)] public string AccountName { get; set; } = "";
}
// Immutable submissions. Replacements create another row; old payment snapshots stay valid.
public sealed class SePayReceiverAccount
{
    public int Id { get; set; }
    public int OwnerId { get; set; }
    public bool TestMode { get; set; }
    [MaxLength(32)] public string Bank { get; set; } = "MBBank";
    [MaxLength(32)] public string AccountNumber { get; set; } = "";
    [MaxLength(150)] public string AccountName { get; set; } = "";
    [MaxLength(20)] public string Status { get; set; } = "PENDING";
    public DateTime SubmittedAtUtc { get; set; }
    public int? VerifiedByAdminId { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
    [MaxLength(500)] public string? VerificationReference { get; set; }
}
// One active receiver per owner/mode; unique bank/account/mode prevents cross-owner routing.
public sealed class SePayReceiverRoute
{
    public int OwnerId { get; set; }
    public bool TestMode { get; set; }
    public int AccountId { get; set; }
    public SePayReceiverAccount Account { get; set; } = null!;
    [MaxLength(32)] public string Bank { get; set; } = "MBBank";
    [MaxLength(32)] public string AccountNumber { get; set; } = "";
}
public sealed class SePayEvent
{
    [Key, MaxLength(160)] public string Key { get; set; } = "";
    public int? PaymentId { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(64)] public string Outcome { get; set; } = "";
    public DateTime ReceivedAtUtc { get; set; }
}
