using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using FeedbackService.Data;
using FeedbackService.Endpoints;
using FeedbackService.DTOs;
using FeedbackService.Validators;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<FeedbackDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IValidator<ReportIssueRequest>, ReportIssueRequestValidator>();
builder.Services.AddReadyRoamJwt(builder.Configuration, optionalAuth: true);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Feedback Service API",
    "Issue reporting and user feedback service for ReadyRoam.");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MigrateDatabase<FeedbackDbContext>();

app.MapGroup("/feedback").MapFeedbackEndpoints();

app.Run();
