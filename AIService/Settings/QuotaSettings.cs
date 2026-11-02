namespace AIService.Settings;

public class QuotaSettings
{
    public string DeviceSecret { get; init; } = string.Empty;

    public TierLimits Guest { get; init; } = new()
    {
        MonthlyCredits = 5,
        RequestsPerMinute = 2,
        RequestsPerHour = 10
    };

    public TierLimits Free { get; init; } = new()
    {
        MonthlyCredits = 20,
        RequestsPerMinute = 3,
        RequestsPerHour = 20
    };

    public TierLimits Pro { get; init; } = new()
    {
        MonthlyCredits = 150,
        RequestsPerMinute = 5,
        RequestsPerHour = 60
    };
}

public class TierLimits
{
    public int MonthlyCredits { get; init; }
    public int RequestsPerMinute { get; init; }
    public int RequestsPerHour { get; init; }
}
