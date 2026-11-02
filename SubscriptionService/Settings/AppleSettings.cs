namespace SubscriptionService.Settings;

public class AppleSettings
{
    public string BundleId { get; init; } = string.Empty;
    public string KeyId { get; init; } = string.Empty;
    public string IssuerId { get; init; } = string.Empty;
    public string PrivateKey { get; init; } = string.Empty;
    public string Environment { get; init; } = "Sandbox";
}
