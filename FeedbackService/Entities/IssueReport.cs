namespace FeedbackService.Entities;

public class IssueReport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string? Email { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Category { get; set; }
    public string? AppVersion { get; set; }
    public int? Rating { get; set; }
    public string Status { get; set; } = IssueStatus.Open;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public static class IssueStatus
{
    public const string Open = "open";
    public const string Reviewed = "reviewed";
    public const string Closed = "closed";
}

public static class IssueCategory
{
    public const string Bug = "bug";
    public const string Ui = "ui";
    public const string Feature = "feature";
    public const string Other = "other";

    public static readonly string[] All = [Bug, Ui, Feature, Other];
}
