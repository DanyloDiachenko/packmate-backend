using SubscriptionService.DTOs;
using SubscriptionService.Services;

namespace SubscriptionService.Endpoints;

public static class WebhookEndpoints
{
    public static void MapWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/webhooks/apple/app-store", HandleAppStoreNotification)
            .AllowAnonymous();
    }

    private static async Task<IResult> HandleAppStoreNotification(
        AppleNotificationPayload payload,
        IAppleJwsVerifier jwsVerifier,
        ISubscriptionManager subscriptionManager,
        ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger("WebhookEndpoints");
        try
        {
            var notification = await jwsVerifier.VerifyAndDecodeNotification(payload.SignedPayload);
            if (notification is null)
            {
                logger.LogWarning("Invalid Apple notification signature");
                return Results.BadRequest();
            }

            await subscriptionManager.ProcessNotification(notification);
            return Results.Ok();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error processing Apple notification");
            return Results.StatusCode(500);
        }
    }
}
