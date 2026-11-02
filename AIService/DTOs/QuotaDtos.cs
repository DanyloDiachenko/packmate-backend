namespace AIService.DTOs;

public record QuotaInfoResponse(
    string Tier,
    int MonthlyCredits,
    int CreditsUsed,
    int CreditsRemaining,
    int RequestsPerMinute,
    int RequestsPerHour,
    DateTime ResetsAt,
    Dictionary<string, int> FeatureCosts
);

public record QuotaErrorResponse(string Message, int? CreditsRemaining = null);
