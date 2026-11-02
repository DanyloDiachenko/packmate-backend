namespace FeedbackService.DTOs;

public record ReportIssueRequest(
    string Message,
    string? Email = null,
    string? Category = null,
    string? AppVersion = null,
    int? Rating = null
);

public record ReportIssueResponse(
    Guid Id,
    string Message
);

