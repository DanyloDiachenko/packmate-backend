using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using TripService.Data;
using TripService.Endpoints;
using TripService.Infrastructure;
using TripService.Services;
using TripService.Workers;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<TripDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddReadyRoamJwt(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Trip Service API",
    "Trip management and AI recommendations service for ReadyRoam.");

builder.Services.AddHttpClient("WeatherService", client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:WeatherService"] ?? "http://weather-service:8080"));

builder.Services.AddHttpClient("TripItemsService", client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:TripItemsService"] ?? "http://trip-items-service:8080"));

builder.Services.AddHttpClient("AIService", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:AIService"] ?? "http://ai-service:8080");
    client.Timeout = TimeSpan.FromSeconds(35);
});

builder.Services.AddHttpClient("PresetService", client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:PresetService"] ?? "http://preset-service:8080"));

builder.Services.AddHttpClient("NotificationService", client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:NotificationService"] ?? "http://notification-service:8080"));

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<AuthPropagatingHandler>();

builder.Services.AddHttpClient<IWeatherServiceClient, WeatherServiceClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:WeatherService"] ?? "http://weather-service:8080"));

builder.Services.AddHttpClient<IAiServiceClient, AiServiceClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:AIService"] ?? "http://ai-service:8080");
    client.Timeout = TimeSpan.FromSeconds(35);
}).AddHttpMessageHandler<AuthPropagatingHandler>();

builder.Services.AddHttpClient<ITripItemsServiceClient, TripItemsServiceClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:TripItemsService"] ?? "http://trip-items-service:8080"))
    .AddHttpMessageHandler<AuthPropagatingHandler>();

builder.Services.AddHttpClient<INotificationServiceClient, NotificationServiceClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:NotificationService"] ?? "http://notification-service:8080"))
    .AddHttpMessageHandler<AuthPropagatingHandler>();

builder.Services.AddScoped<IWeatherIntelligenceService, WeatherIntelligenceService>();
builder.Services.AddScoped<ITripConflictChecker, TripConflictChecker>();
builder.Services.AddScoped<ITripArchiveService, TripArchiveService>();
builder.Services.AddHostedService<WeatherIntelligenceBackgroundWorker>();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MigrateDatabase<TripDbContext>();

app.MapGroup("/trips")
   .RequireAuthorization()
   .MapTripEndpoints()
   .MapWeatherIntelligenceEndpoints()
   .MapLuggageEndpoints()
   .MapTripStopEndpoints();

app.Run();
