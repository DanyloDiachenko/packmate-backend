namespace SubscriptionService.Entities;

public class Subscription
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Provider { get; set; } = SubscriptionProvider.Apple;
    public string ProductId { get; set; } = string.Empty;
    public string OriginalTransactionId { get; set; } = string.Empty;
    public string LatestTransactionId { get; set; } = string.Empty;
    public string Status { get; set; } = SubscriptionStatus.Active;
    public DateTime StartedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public bool AutoRenewEnabled { get; set; } = true;
    public string Environment { get; set; } = "Production";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public static class SubscriptionProvider
{
    public const string Apple = "apple";
}

public static class SubscriptionStatus
{
    public const string Active = "active";
    public const string Expired = "expired";
    public const string BillingRetry = "billing_retry";
    public const string GracePeriod = "grace_period";
    public const string Revoked = "revoked";
}
