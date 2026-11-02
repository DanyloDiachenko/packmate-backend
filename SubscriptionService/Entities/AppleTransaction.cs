namespace SubscriptionService.Entities;

public class AppleTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string TransactionId { get; set; } = string.Empty;
    public string OriginalTransactionId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public DateTime PurchaseDate { get; set; }
    public DateTime? ExpiresDate { get; set; }
    public DateTime? RevocationDate { get; set; }
    public string? RevocationReason { get; set; }
    public string Environment { get; set; } = "Production";
    public Guid? AppAccountToken { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
