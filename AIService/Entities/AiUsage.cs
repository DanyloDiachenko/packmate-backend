namespace AIService.Entities;

public class AiUsage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string? DeviceId { get; set; }
    public string Feature { get; set; } = string.Empty;
    public int CreditsUsed { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class AiFeature
{
    public const string Recommendations = "recommendations";
    public const string TripGenerator = "trip_generator";
    public const string PackingCopilot = "packing_copilot";
    public const string WeatherRepack = "weather_repack";

    public static readonly Dictionary<string, int> CreditCosts = new()
    {
        [Recommendations] = 1,
        [TripGenerator] = 3,
        [PackingCopilot] = 1,
        [WeatherRepack] = 2,
    };
}
