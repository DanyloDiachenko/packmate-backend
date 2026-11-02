using System.Security.Claims;
using AIService.Services;

namespace AIService.Extensions;

public record CallerIdentity(Guid? UserId, string? DeviceId, bool IsPro);

public static class IdentityExtensions
{
    public static CallerIdentity ResolveCallerIdentity(HttpContext httpContext, IDeviceTokenService deviceTokenService)
    {
        var userIdClaim = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
                          ?? httpContext.User.FindFirstValue("sub");
        Guid? userId = Guid.TryParse(userIdClaim, out var uid) ? uid : null;

        var isProClaim = httpContext.User.FindFirstValue("is_pro");
        var isPro = isProClaim == "true" || isProClaim == "True";

        string? deviceId = null;
        var deviceToken = httpContext.Request.Headers["X-Device-Token"].FirstOrDefault();
        if (!string.IsNullOrEmpty(deviceToken))
        {
            deviceId = deviceTokenService.ValidateAndExtractDeviceId(deviceToken);
        }

        return new CallerIdentity(userId, deviceId, isPro);
    }
}
