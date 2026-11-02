using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using SubscriptionService.Data;
using SubscriptionService.Endpoints;
using SubscriptionService.Services;
using SubscriptionService.Settings;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<SubscriptionDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

var appleSettings = builder.Configuration.GetSection("Apple").Get<AppleSettings>() ?? new AppleSettings();
builder.Services.AddSingleton(appleSettings);

builder.Services.AddHttpClient<IAppleJwsVerifier, AppleJwsVerifier>();
builder.Services.AddScoped<ISubscriptionManager, SubscriptionManager>();
builder.Services.AddScoped<IEntitlementService, EntitlementService>();

builder.Services.AddReadyRoamJwt(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Subscription Service API",
    "Apple In-App Purchase subscription management for ReadyRoam.");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MigrateDatabase<SubscriptionDbContext>();

app.MapSubscriptionEndpoints();
app.MapWebhookEndpoints();

app.Run();
