using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using AIService.Data;
using AIService.Endpoints;
using AIService.Infrastructure;
using AIService.Services;
using AIService.Settings;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AiSettings>(builder.Configuration.GetSection("AiSettings"));
builder.Services.Configure<QuotaSettings>(builder.Configuration.GetSection("QuotaSettings"));

builder.Services.AddDbContext<AiDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

var geminiBase = builder.Configuration["AiSettings:BaseUrl"] ?? "https://generativelanguage.googleapis.com/v1beta/";
builder.Services.AddHttpClient<GeminiClient>(client =>
{
    client.BaseAddress = new Uri(geminiBase.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(90);
});

builder.Services.AddScoped<IAIService, LlmPackingService>();
builder.Services.AddSingleton<IDeviceTokenService, DeviceTokenService>();
builder.Services.AddScoped<IQuotaService, QuotaService>();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddReadyRoamJwt(builder.Configuration, optionalAuth: true);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam AI Service API",
    "AI-powered packing recommendation service for ReadyRoam.");

var app = builder.Build();

app.MigrateDatabase<AiDbContext>();
app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();

app.MapGroup("/ai").MapAIEndpoints();

app.Run();

public partial class Program { }
