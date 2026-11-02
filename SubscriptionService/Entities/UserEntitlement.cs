namespace SubscriptionService.Entities;

public class UserEntitlement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Entitlement { get; set; } = "readyroam_pro";
    public bool IsActive { get; set; } = true;
    public DateTime? ValidUntil { get; set; }
    public string Source { get; set; } = "apple_subscription";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public static class EntitlementType
{
    public const string Pro = "readyroam_pro";
}
