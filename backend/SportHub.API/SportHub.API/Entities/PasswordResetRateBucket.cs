namespace SportHub.API.Entities;

public sealed class PasswordResetRateBucket
{
    public string BucketKey { get; set; } = "";
    public DateTime WindowStart { get; set; }
    public DateTime? NextRequestAt { get; set; }
    public int RequestCount { get; set; }
    public int VerifyCount { get; set; }
    public int ResetCount { get; set; }
}
