using ReadyRoam.Common.DTOs;
using System.Security.Claims;
using FeedbackService.Data;
using FeedbackService.DTOs;
using FeedbackService.Entities;
using ReadyRoam.Common.Extensions;
using FluentValidation;

namespace FeedbackService.Endpoints;

public static class FeedbackEndpoints
{
    public static RouteGroupBuilder MapFeedbackEndpoints(this RouteGroupBuilder group)
    {
        group.WithTags("Feedback");

        group.MapPost("/report-issue", async (
            ReportIssueRequest request,
            IValidator<ReportIssueRequest> validator,
            ClaimsPrincipal userClaims,
            FeedbackDbContext db,
            CancellationToken ct
        ) =>
        {
            var validationResult = await validator.ValidateAsync(request, ct);
            if (!validationResult.IsValid)
                return Results.ValidationProblem(validationResult.ToDictionary());

            var userId = userClaims.TryGetUserId();
            var emailFromToken = userClaims.TryGetEmail();

            var category = request.Category?.Trim().ToLowerInvariant();
            if (category != null && !IssueCategory.All.Contains(category))
                category = IssueCategory.Other;

            var report = new IssueReport
            {
                UserId = userId,
                Email = !string.IsNullOrWhiteSpace(request.Email) ? request.Email.Trim() : emailFromToken,
                Message = request.Message.Trim(),
                Category = category,
                AppVersion = request.AppVersion?.Trim(),
                Rating = request.Rating,
                Status = IssueStatus.Open,
                CreatedAt = DateTime.UtcNow
            };

            db.IssueReports.Add(report);
            await db.SaveChangesAsync(ct);

            return Results.Ok(new ReportIssueResponse(report.Id, "Thank you for your report. We'll look into it!"));
        })
        .WithName("ReportIssue")
        .WithSummary("Submit a bug report or feedback")
        .WithDescription("Creates an issue report. Works for both authenticated and anonymous users. If a valid JWT is provided, userId and email are extracted automatically.")
        .Produces<ReportIssueResponse>(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest);

        return group;
    }
}
