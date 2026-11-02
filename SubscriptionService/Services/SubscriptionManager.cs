using Microsoft.EntityFrameworkCore;
using SubscriptionService.Data;
using SubscriptionService.Entities;

namespace SubscriptionService.Services;

public interface ISubscriptionManager
{
    Task<Subscription> ProcessVerifiedTransaction(Guid userId, AppleTransactionPayload tx);
    Task ProcessNotification(AppleNotificationV2Payload notification);
    Task<Subscription?> GetActiveSubscription(Guid userId);
    Task RestoreTransactions(Guid userId, IEnumerable<AppleTransactionPayload> transactions);
}

public class SubscriptionManager : ISubscriptionManager
{
    private readonly SubscriptionDbContext _db;
    private readonly IEntitlementService _entitlements;
    private readonly IAppleJwsVerifier _jwsVerifier;

    public SubscriptionManager(SubscriptionDbContext db, IEntitlementService entitlements, IAppleJwsVerifier jwsVerifier)
    {
        _db = db;
        _entitlements = entitlements;
        _jwsVerifier = jwsVerifier;
    }

    public async Task<Subscription> ProcessVerifiedTransaction(Guid userId, AppleTransactionPayload tx)
    {
        await SaveAppleTransaction(tx);

        var subscription = await _db.Subscriptions
            .FirstOrDefaultAsync(s => s.OriginalTransactionId == tx.OriginalTransactionId);

        var expiresAt = tx.ExpiresDate.HasValue
            ? DateTimeOffset.FromUnixTimeMilliseconds(tx.ExpiresDate.Value).UtcDateTime
            : DateTime.UtcNow.AddYears(100);

        if (subscription is null)
        {
            subscription = new Subscription
            {
                UserId = userId,
                ProductId = tx.ProductId,
                OriginalTransactionId = tx.OriginalTransactionId,
                LatestTransactionId = tx.TransactionId,
                Status = SubscriptionStatus.Active,
                StartedAt = DateTimeOffset.FromUnixTimeMilliseconds(tx.PurchaseDate).UtcDateTime,
                ExpiresAt = expiresAt,
                Environment = tx.Environment,
            };
            _db.Subscriptions.Add(subscription);
        }
        else
        {
            subscription.LatestTransactionId = tx.TransactionId;
            subscription.Status = SubscriptionStatus.Active;
            subscription.ExpiresAt = expiresAt;
            subscription.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();
        await _entitlements.GrantPro(userId, expiresAt);
        return subscription;
    }

    public async Task ProcessNotification(AppleNotificationV2Payload notification)
    {
        var existing = await _db.AppleNotificationEvents
            .AnyAsync(e => e.NotificationUuid == notification.NotificationUUID);
        if (existing) return;

        var tx = notification.Data?.SignedTransactionInfo is not null
            ? await ParseTransactionFromNotification(notification)
            : null;

        var subscription = tx is not null
            ? await _db.Subscriptions.FirstOrDefaultAsync(s => s.OriginalTransactionId == tx.OriginalTransactionId)
            : null;

        switch (notification.NotificationType)
        {
            case "DID_RENEW":
                if (subscription is not null && tx is not null)
                {
                    var expiresAt = tx.ExpiresDate.HasValue
                        ? DateTimeOffset.FromUnixTimeMilliseconds(tx.ExpiresDate.Value).UtcDateTime
                        : subscription.ExpiresAt;
                    subscription.LatestTransactionId = tx.TransactionId;
                    subscription.Status = SubscriptionStatus.Active;
                    subscription.ExpiresAt = expiresAt;
                    subscription.UpdatedAt = DateTime.UtcNow;
                    await _entitlements.GrantPro(subscription.UserId, expiresAt);
                }
                break;

            case "EXPIRED":
                if (subscription is not null)
                {
                    subscription.Status = SubscriptionStatus.Expired;
                    subscription.UpdatedAt = DateTime.UtcNow;
                    await _entitlements.RevokePro(subscription.UserId);
                }
                break;

            case "DID_FAIL_TO_RENEW":
                if (subscription is not null)
                {
                    subscription.Status = notification.Subtype == "GRACE_PERIOD"
                        ? SubscriptionStatus.GracePeriod
                        : SubscriptionStatus.BillingRetry;
                    subscription.UpdatedAt = DateTime.UtcNow;
                }
                break;

            case "REVOKE":
                if (subscription is not null)
                {
                    subscription.Status = SubscriptionStatus.Revoked;
                    subscription.UpdatedAt = DateTime.UtcNow;
                    await _entitlements.RevokePro(subscription.UserId);
                }
                break;

            case "GRACE_PERIOD_EXPIRED":
                if (subscription is not null)
                {
                    subscription.Status = SubscriptionStatus.Expired;
                    subscription.UpdatedAt = DateTime.UtcNow;
                    await _entitlements.RevokePro(subscription.UserId);
                }
                break;

            case "DID_CHANGE_RENEWAL_STATUS":
                if (subscription is not null)
                {
                    subscription.AutoRenewEnabled = notification.Subtype == "AUTO_RENEW_ENABLED";
                    subscription.UpdatedAt = DateTime.UtcNow;
                }
                break;

            case "REFUND":
                if (subscription is not null)
                {
                    subscription.Status = SubscriptionStatus.Revoked;
                    subscription.UpdatedAt = DateTime.UtcNow;
                    await _entitlements.RevokePro(subscription.UserId);
                }
                break;
        }

        _db.AppleNotificationEvents.Add(new AppleNotificationEvent
        {
            NotificationUuid = notification.NotificationUUID,
            NotificationType = notification.NotificationType,
            Subtype = notification.Subtype,
            OriginalTransactionId = tx?.OriginalTransactionId ?? string.Empty,
            Environment = notification.Data?.Environment ?? "Unknown",
        });

        await _db.SaveChangesAsync();
    }

    public async Task<Subscription?> GetActiveSubscription(Guid userId)
    {
        return await _db.Subscriptions
            .Where(s => s.UserId == userId && (s.Status == SubscriptionStatus.Active || s.Status == SubscriptionStatus.GracePeriod))
            .OrderByDescending(s => s.ExpiresAt)
            .FirstOrDefaultAsync();
    }

    public async Task RestoreTransactions(Guid userId, IEnumerable<AppleTransactionPayload> transactions)
    {
        foreach (var tx in transactions.OrderBy(t => t.PurchaseDate))
        {
            await ProcessVerifiedTransaction(userId, tx);
        }
    }

    private async Task<AppleTransactionPayload?> ParseTransactionFromNotification(AppleNotificationV2Payload notification)
    {
        if (notification.Data?.SignedTransactionInfo is null) return null;
        return await _jwsVerifier.VerifyAndDecodeTransaction(notification.Data.SignedTransactionInfo);
    }

    private async Task SaveAppleTransaction(AppleTransactionPayload tx)
    {
        var exists = await _db.AppleTransactions.AnyAsync(t => t.TransactionId == tx.TransactionId);
        if (exists) return;

        _db.AppleTransactions.Add(new AppleTransaction
        {
            TransactionId = tx.TransactionId,
            OriginalTransactionId = tx.OriginalTransactionId,
            ProductId = tx.ProductId,
            PurchaseDate = DateTimeOffset.FromUnixTimeMilliseconds(tx.PurchaseDate).UtcDateTime,
            ExpiresDate = tx.ExpiresDate.HasValue
                ? DateTimeOffset.FromUnixTimeMilliseconds(tx.ExpiresDate.Value).UtcDateTime
                : null,
            RevocationDate = tx.RevocationDate.HasValue
                ? DateTimeOffset.FromUnixTimeMilliseconds(tx.RevocationDate.Value).UtcDateTime
                : null,
            RevocationReason = tx.RevocationReason?.ToString(),
            Environment = tx.Environment,
            AppAccountToken = Guid.TryParse(tx.AppAccountToken, out var aat) ? aat : null,
        });

        await _db.SaveChangesAsync();
    }
}
