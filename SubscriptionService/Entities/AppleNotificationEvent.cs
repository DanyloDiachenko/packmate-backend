namespace SubscriptionService.Entities;

public class AppleNotificationEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string NotificationUuid { get; set; } = string.Empty;
    public string NotificationType { get; set; } = string.Empty;
    public string? Subtype { get; set; }
    public string OriginalTransactionId { get; set; } = string.Empty;
    public string Environment { get; set; } = "Production";
    public string ProcessingStatus { get; set; } = "processed";
    public DateTime ProcessedAt { get; set; } = DateTime.UtcNow;
}
