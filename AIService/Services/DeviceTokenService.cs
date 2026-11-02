using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using AIService.Settings;

namespace AIService.Services;

public interface IDeviceTokenService
{
    string? ValidateAndExtractDeviceId(string token);
}

public class DeviceTokenService : IDeviceTokenService
{
    private readonly byte[] _secretKey;

    public DeviceTokenService(IOptions<QuotaSettings> settings)
    {
        _secretKey = Encoding.UTF8.GetBytes(settings.Value.DeviceSecret);
    }

    public string? ValidateAndExtractDeviceId(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 2) return null;

        var deviceId = parts[0];
        var signature = parts[1];

        var expectedSignature = ComputeSignature(deviceId);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(signature),
                Encoding.UTF8.GetBytes(expectedSignature)))
            return null;

        return deviceId;
    }

    private string ComputeSignature(string deviceId)
    {
        using var hmac = new HMACSHA256(_secretKey);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(deviceId));
        return Convert.ToHexStringLower(hash);
    }
}
