extern alias FeedbackServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.E2ETests.Infrastructure;
using FeedbackServiceAlias::FeedbackService.Data;
using FeedbackServiceAlias::FeedbackService.DTOs;
using FeedbackProgram = FeedbackServiceAlias::Program;

namespace ReadyRoam.E2ETests;

public class FeedbackServiceTests : IClassFixture<ServiceFactory<FeedbackProgram, FeedbackDbContext>>
{
    private readonly ServiceFactory<FeedbackProgram, FeedbackDbContext> _factory;

    public FeedbackServiceTests(ServiceFactory<FeedbackProgram, FeedbackDbContext> factory) => _factory = factory;

    [Fact]
    public async Task ReportIssue_Authenticated_Returns200()
    {
        var client = _factory.CreateClient().Authorize(email: "test@example.com");

        var response = await client.PostAsJsonAsync("/feedback/report-issue",
            new ReportIssueRequest("This is a detailed bug report about the app crashing"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ReportIssueResponse>();
        body.Should().NotBeNull();
        body!.Id.Should().NotBeEmpty();
        body.Message.Should().Contain("Thank you");
    }

    [Fact]
    public async Task ReportIssue_AnonymousWithEmail_Returns200()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/feedback/report-issue",
            new ReportIssueRequest(
                "Anonymous feedback about the application behavior",
                Email: "anon@example.com"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ReportIssueResponse>();
        body.Should().NotBeNull();
        body!.Id.Should().NotBeEmpty();

        var db = _factory.CreateDbContext();
        var report = await db.IssueReports.FirstAsync(r => r.Id == body.Id);
        report.Email.Should().Be("anon@example.com");
        report.UserId.Should().BeNull();
    }

    [Fact]
    public async Task ReportIssue_MissingMessage_ReturnsValidationError()
    {
        var client = _factory.CreateClient().Authorize();

        var response = await client.PostAsJsonAsync("/feedback/report-issue",
            new ReportIssueRequest(""));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ReportIssue_InvalidCategory_DefaultsToOther()
    {
        var client = _factory.CreateClient().Authorize();

        var response = await client.PostAsJsonAsync("/feedback/report-issue",
            new ReportIssueRequest(
                "Report with an unknown category for testing",
                Category: "nonexistent_category"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ReportIssueResponse>();

        var db = _factory.CreateDbContext();
        var report = await db.IssueReports.FirstAsync(r => r.Id == body!.Id);
        report.Category.Should().Be("other");
    }

    [Fact]
    public async Task ReportIssue_WithRatingAndAppVersion_StoredCorrectly()
    {
        var client = _factory.CreateClient().Authorize();

        var response = await client.PostAsJsonAsync("/feedback/report-issue",
            new ReportIssueRequest(
                "Detailed feedback with rating and version info",
                Category: "bug",
                AppVersion: "2.1.0",
                Rating: 4));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<ReportIssueResponse>();

        var db = _factory.CreateDbContext();
        var report = await db.IssueReports.FirstAsync(r => r.Id == body!.Id);
        report.Rating.Should().Be(4);
        report.AppVersion.Should().Be("2.1.0");
        report.Category.Should().Be("bug");
    }
}
