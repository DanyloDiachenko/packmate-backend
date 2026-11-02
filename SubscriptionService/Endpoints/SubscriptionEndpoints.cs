using System.Security.Claims;
using SubscriptionService.DTOs;
using SubscriptionService.Entities;
using SubscriptionService.Services;

namespace SubscriptionService.Endpoints;

public static class SubscriptionEndpoints
{
    public static void MapSubscriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/subscriptions").RequireAuthorization();

        group.MapPost("/apple/verify", VerifyApplePurchase);
        group.MapGet("/me", GetMySubscription);
        group.MapPost("/apple/restore", RestorePurchases);
        group.MapGet("/entitlements", GetEntitlements);
    }

    private static async Task<IResult> VerifyApplePurchase(
        VerifyReceiptRequest request,
        IAppleJwsVerifier jwsVerifier,
        ISubscriptionManager subscriptionManager,
        HttpContext httpContext)
    {
        var userId = GetUserId(httpContext);
        if (userId is null) return Results.Unauthorized();

        var transaction = await jwsVerifier.VerifyAndDecodeTransaction(request.SignedTransactionInfo);
        if (transaction is null)
            return Results.BadRequest(new { message = "Invalid transaction signature" });

        var subscription = await subscriptionManager.ProcessVerifiedTransaction(userId.Value, transaction);

        return Results.Ok(MapToResponse(subscription));
    }

    private static async Task<IResult> GetMySubscription(
        ISubscriptionManager subscriptionManager,
        IEntitlementService entitlementService,
        HttpContext httpContext)
    {
        var userId = GetUserId(httpContext);
        if (userId is null) return Results.Unauthorized();

        var subscription = await subscriptionManager.GetActiveSubscription(userId.Value);
        var entitlements = await entitlementService.GetEntitlements(userId.Value);

        return Results.Ok(new UserSubscriptionInfo(
            subscription is not null ? MapToResponse(subscription) : null,
            entitlements.Select(e => new EntitlementResponse(e.Entitlement, e.IsActive, e.ValidUntil)).ToArray()));
    }

    private static async Task<IResult> RestorePurchases(
        RestoreRequest request,
        IAppleJwsVerifier jwsVerifier,
        ISubscriptionManager subscriptionManager,
        HttpContext httpContext)
    {
        var userId = GetUserId(httpContext);
        if (userId is null) return Results.Unauthorized();

        var verified = new List<AppleTransactionPayload>();
        foreach (var signed in request.SignedTransactions)
        {
            var tx = await jwsVerifier.VerifyAndDecodeTransaction(signed);
            if (tx is not null) verified.Add(tx);
        }

        if (verified.Count == 0)
            return Results.BadRequest(new { message = "No valid transactions found" });

        await subscriptionManager.RestoreTransactions(userId.Value, verified);

        var subscription = await subscriptionManager.GetActiveSubscription(userId.Value);
        return Results.Ok(new { restored = verified.Count, subscription = subscription is not null ? MapToResponse(subscription) : null });
    }

    private static async Task<IResult> GetEntitlements(
        IEntitlementService entitlementService,
        HttpContext httpContext)
    {
        var userId = GetUserId(httpContext);
        if (userId is null) return Results.Unauthorized();

        var hasPro = await entitlementService.HasPro(userId.Value);
        var entitlements = await entitlementService.GetEntitlements(userId.Value);

        return Results.Ok(new
        {
            isPro = hasPro,
            entitlements = entitlements.Select(e => new EntitlementResponse(e.Entitlement, e.IsActive, e.ValidUntil)).ToArray(),
        });
    }

    private static Guid? GetUserId(HttpContext httpContext)
    {
        var claim = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? httpContext.User.FindFirstValue("sub");
        return Guid.TryParse(claim, out var id) ? id : null;
    }

    private static SubscriptionResponse MapToResponse(Subscription s) => new(
        s.Id, s.ProductId, s.Status, s.StartedAt, s.ExpiresAt, s.AutoRenewEnabled,
        s.Status is SubscriptionStatus.Active or SubscriptionStatus.GracePeriod && s.ExpiresAt > DateTime.UtcNow);
}
