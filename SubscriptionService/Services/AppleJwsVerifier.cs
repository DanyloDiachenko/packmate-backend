using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using SubscriptionService.Settings;

namespace SubscriptionService.Services;

public interface IAppleJwsVerifier
{
    Task<AppleTransactionPayload?> VerifyAndDecodeTransaction(string signedTransaction);
    Task<AppleNotificationV2Payload?> VerifyAndDecodeNotification(string signedPayload);
}

public class AppleJwsVerifier : IAppleJwsVerifier
{
    private const string AppleRootCertUrl = "https://www.apple.com/certificateauthority/AppleRootCA-G3.cer";
    private static X509Certificate2? _cachedRootCert;
    private static readonly SemaphoreSlim _certLock = new(1, 1);
    private readonly AppleSettings _settings;
    private readonly HttpClient _httpClient;

    public AppleJwsVerifier(AppleSettings settings, HttpClient httpClient)
    {
        _settings = settings;
        _httpClient = httpClient;
    }

    public async Task<AppleTransactionPayload?> VerifyAndDecodeTransaction(string signedTransaction)
    {
        var json = await VerifyAndDecode(signedTransaction);
        if (json is null) return null;

        var payload = JsonSerializer.Deserialize<AppleTransactionPayload>(json, JsonOpts);
        if (payload is null) return null;

        if (payload.BundleId != _settings.BundleId)
            return null;

        var expectedEnv = _settings.Environment.Equals("Production", StringComparison.OrdinalIgnoreCase)
            ? "Production" : "Sandbox";
        if (payload.Environment != expectedEnv)
            return null;

        return payload;
    }

    public async Task<AppleNotificationV2Payload?> VerifyAndDecodeNotification(string signedPayload)
    {
        var json = await VerifyAndDecode(signedPayload);
        if (json is null) return null;

        var payload = JsonSerializer.Deserialize<AppleNotificationV2Payload>(json, JsonOpts);
        if (payload?.Data?.SignedTransactionInfo is null) return null;

        return payload;
    }

    private async Task<string?> VerifyAndDecode(string signedJws)
    {
        try
        {
            var handler = new JwtSecurityTokenHandler();
            var jwtToken = handler.ReadJwtToken(signedJws);

            var x5cHeader = jwtToken.Header["x5c"] as List<object>;
            if (x5cHeader is null || x5cHeader.Count == 0) return null;

            var leafCertBytes = Convert.FromBase64String(x5cHeader[0].ToString()!);
            var leafCert = X509CertificateLoader.LoadCertificate(leafCertBytes);

            if (!await VerifyCertificateChain(x5cHeader)) return null;

            var ecdsaKey = leafCert.GetECDsaPublicKey();
            if (ecdsaKey is null) return null;

            var validationParams = new TokenValidationParameters
            {
                ValidateIssuer = false,
                ValidateAudience = false,
                ValidateLifetime = false,
                IssuerSigningKey = new ECDsaSecurityKey(ecdsaKey),
            };

            handler.ValidateToken(signedJws, validationParams, out _);
            return jwtToken.Payload.SerializeToJson();
        }
        catch
        {
            return null;
        }
    }

    private async Task<bool> VerifyCertificateChain(List<object> x5cChain)
    {
        try
        {
            var rootCert = await GetAppleRootCert();
            if (rootCert is null) return false;

            var chain = new X509Chain();
            chain.ChainPolicy.ExtraStore.Add(rootCert);

            for (int i = 1; i < x5cChain.Count; i++)
            {
                var certBytes = Convert.FromBase64String(x5cChain[i].ToString()!);
                chain.ChainPolicy.ExtraStore.Add(X509CertificateLoader.LoadCertificate(certBytes));
            }

            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;

            var leafBytes = Convert.FromBase64String(x5cChain[0].ToString()!);
            var leafCert = X509CertificateLoader.LoadCertificate(leafBytes);

            if (!chain.Build(leafCert)) return false;

            var chainRoot = chain.ChainElements[^1].Certificate;
            return chainRoot.RawData.SequenceEqual(rootCert.RawData);
        }
        catch
        {
            return false;
        }
    }

    private async Task<X509Certificate2?> GetAppleRootCert()
    {
        if (_cachedRootCert is not null) return _cachedRootCert;

        await _certLock.WaitAsync();
        try
        {
            if (_cachedRootCert is not null) return _cachedRootCert;

            var certBytes = await _httpClient.GetByteArrayAsync(AppleRootCertUrl);
            _cachedRootCert = X509CertificateLoader.LoadCertificate(certBytes);
            return _cachedRootCert;
        }
        catch
        {
            return null;
        }
        finally
        {
            _certLock.Release();
        }
    }

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };
}

public class AppleTransactionPayload
{
    public string TransactionId { get; set; } = string.Empty;
    public string OriginalTransactionId { get; set; } = string.Empty;
    public string ProductId { get; set; } = string.Empty;
    public string BundleId { get; set; } = string.Empty;
    public long PurchaseDate { get; set; }
    public long? ExpiresDate { get; set; }
    public long? RevocationDate { get; set; }
    public int? RevocationReason { get; set; }
    public string Environment { get; set; } = string.Empty;
    public string? AppAccountToken { get; set; }
    public bool? IsUpgraded { get; set; }
    public string? OfferType { get; set; }
}

public class AppleNotificationV2Payload
{
    public string NotificationType { get; set; } = string.Empty;
    public string? Subtype { get; set; }
    public string NotificationUUID { get; set; } = string.Empty;
    public AppleNotificationData? Data { get; set; }
}

public class AppleNotificationData
{
    public string? SignedTransactionInfo { get; set; }
    public string? SignedRenewalInfo { get; set; }
    public string Environment { get; set; } = string.Empty;
    public string? BundleId { get; set; }
}
