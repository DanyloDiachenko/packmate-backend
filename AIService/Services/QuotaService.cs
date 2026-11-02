using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using AIService.Data;
using AIService.DTOs;
using AIService.Entities;
using AIService.Settings;

namespace AIService.Services;

public enum UserTier { Guest, Free, Pro }

public interface IQuotaService
{
    Task<QuotaCheckResult> CheckQuotaAsync(Guid? userId, string? deviceId, bool isPro, string feature, CancellationToken ct);
    Task RecordUsageAsync(Guid? userId, string? deviceId, string feature, CancellationToken ct);
    Task<QuotaInfoResponse> GetQuotaInfoAsync(Guid? userId, string? deviceId, bool isPro, CancellationToken ct);
}

public record QuotaCheckResult(bool Allowed, string? Reason = null);

public class QuotaService : IQuotaService
{
    private readonly AiDbContext _db;
    private readonly QuotaSettings _settings;

    public QuotaService(AiDbContext db, IOptions<QuotaSettings> settings)
    {
        _db = db;
        _settings = settings.Value;
    }

    public async Task<QuotaCheckResult> CheckQuotaAsync(Guid? userId, string? deviceId, bool isPro, string feature, CancellationToken ct)
    {
        var tier = ResolveTier(userId, isPro);
        var limits = GetLimits(tier);
        var cost = AiFeature.CreditCosts.GetValueOrDefault(feature, 1);

        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthlyUsed = await GetUsedCredits(userId, deviceId, monthStart, ct);

        if (monthlyUsed + cost > limits.MonthlyCredits)
            return new QuotaCheckResult(false, $"Monthly credit limit reached ({limits.MonthlyCredits} credits). Resets on the 1st of next month.");

        var oneMinuteAgo = DateTime.UtcNow.AddMinutes(-1);
        var minuteCount = await GetRequestCount(userId, deviceId, oneMinuteAgo, ct);
        if (minuteCount >= limits.RequestsPerMinute)
            return new QuotaCheckResult(false, "Rate limit exceeded. Please wait a moment before trying again.");

        var oneHourAgo = DateTime.UtcNow.AddHours(-1);
        var hourCount = await GetRequestCount(userId, deviceId, oneHourAgo, ct);
        if (hourCount >= limits.RequestsPerHour)
            return new QuotaCheckResult(false, "Hourly rate limit exceeded. Please try again later.");

        return new QuotaCheckResult(true);
    }

    public async Task RecordUsageAsync(Guid? userId, string? deviceId, string feature, CancellationToken ct)
    {
        var cost = AiFeature.CreditCosts.GetValueOrDefault(feature, 1);

        _db.AiUsages.Add(new AiUsage
        {
            UserId = userId,
            DeviceId = deviceId,
            Feature = feature,
            CreditsUsed = cost,
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);
    }

    public async Task<QuotaInfoResponse> GetQuotaInfoAsync(Guid? userId, string? deviceId, bool isPro, CancellationToken ct)
    {
        var tier = ResolveTier(userId, isPro);
        var limits = GetLimits(tier);

        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var monthlyUsed = await GetUsedCredits(userId, deviceId, monthStart, ct);

        return new QuotaInfoResponse(
            Tier: tier.ToString().ToLowerInvariant(),
            MonthlyCredits: limits.MonthlyCredits,
            CreditsUsed: monthlyUsed,
            CreditsRemaining: Math.Max(0, limits.MonthlyCredits - monthlyUsed),
            RequestsPerMinute: limits.RequestsPerMinute,
            RequestsPerHour: limits.RequestsPerHour,
            ResetsAt: new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1),
            FeatureCosts: AiFeature.CreditCosts
        );
    }

    private UserTier ResolveTier(Guid? userId, bool isPro)
    {
        if (userId == null) return UserTier.Guest;
        return isPro ? UserTier.Pro : UserTier.Free;
    }

    private TierLimits GetLimits(UserTier tier) => tier switch
    {
        UserTier.Guest => _settings.Guest,
        UserTier.Free => _settings.Free,
        UserTier.Pro => _settings.Pro,
        _ => _settings.Guest
    };

    private async Task<int> GetUsedCredits(Guid? userId, string? deviceId, DateTime since, CancellationToken ct)
    {
        var query = _db.AiUsages.Where(u => u.CreatedAt >= since);

        if (userId != null)
            query = query.Where(u => u.UserId == userId);
        else if (deviceId != null)
            query = query.Where(u => u.DeviceId == deviceId && u.UserId == null);
        else
            return 0;

        return await query.SumAsync(u => u.CreditsUsed, ct);
    }

    private async Task<int> GetRequestCount(Guid? userId, string? deviceId, DateTime since, CancellationToken ct)
    {
        var query = _db.AiUsages.Where(u => u.CreatedAt >= since);

        if (userId != null)
            query = query.Where(u => u.UserId == userId);
        else if (deviceId != null)
            query = query.Where(u => u.DeviceId == deviceId && u.UserId == null);
        else
            return 0;

        return await query.CountAsync(ct);
    }
}
