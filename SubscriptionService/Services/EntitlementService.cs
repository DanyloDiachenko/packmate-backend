using Microsoft.EntityFrameworkCore;
using SubscriptionService.Data;
using SubscriptionService.Entities;

namespace SubscriptionService.Services;

public interface IEntitlementService
{
    Task GrantPro(Guid userId, DateTime? validUntil = null);
    Task RevokePro(Guid userId);
    Task<UserEntitlement[]> GetEntitlements(Guid userId);
    Task<bool> HasPro(Guid userId);
}

public class EntitlementService : IEntitlementService
{
    private readonly SubscriptionDbContext _db;

    public EntitlementService(SubscriptionDbContext db)
    {
        _db = db;
    }

    public async Task GrantPro(Guid userId, DateTime? validUntil = null)
    {
        var entitlement = await _db.UserEntitlements
            .FirstOrDefaultAsync(e => e.UserId == userId && e.Entitlement == EntitlementType.Pro);

        if (entitlement is null)
        {
            _db.UserEntitlements.Add(new UserEntitlement
            {
                UserId = userId,
                Entitlement = EntitlementType.Pro,
                IsActive = true,
                ValidUntil = validUntil,
                Source = "apple_subscription",
            });
        }
        else
        {
            entitlement.IsActive = true;
            entitlement.ValidUntil = validUntil;
            entitlement.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync();
    }

    public async Task RevokePro(Guid userId)
    {
        var entitlement = await _db.UserEntitlements
            .FirstOrDefaultAsync(e => e.UserId == userId && e.Entitlement == EntitlementType.Pro);

        if (entitlement is not null)
        {
            entitlement.IsActive = false;
            entitlement.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }
    }

    public async Task<UserEntitlement[]> GetEntitlements(Guid userId)
    {
        return await _db.UserEntitlements
            .Where(e => e.UserId == userId && e.IsActive)
            .ToArrayAsync();
    }

    public async Task<bool> HasPro(Guid userId)
    {
        return await _db.UserEntitlements
            .AnyAsync(e => e.UserId == userId
                && e.Entitlement == EntitlementType.Pro
                && e.IsActive
                && (e.ValidUntil == null || e.ValidUntil > DateTime.UtcNow));
    }
}
