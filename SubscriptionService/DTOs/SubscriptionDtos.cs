namespace SubscriptionService.DTOs;

public record VerifyReceiptRequest(string SignedTransactionInfo);

public record RestoreRequest(string[] SignedTransactions);

public record SubscriptionResponse(
    Guid Id,
    string ProductId,
    string Status,
    DateTime StartedAt,
    DateTime ExpiresAt,
    bool AutoRenewEnabled,
    bool IsActive);

public record EntitlementResponse(
    string Entitlement,
    bool IsActive,
    DateTime? ValidUntil);

public record UserSubscriptionInfo(
    SubscriptionResponse? Subscription,
    EntitlementResponse[] Entitlements);

public record AppleNotificationPayload(
    string SignedPayload);
