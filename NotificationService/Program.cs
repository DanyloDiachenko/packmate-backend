using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using NotificationService.Data;
using NotificationService.Endpoints;
using NotificationService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<NotificationDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IPushNotificationService, PushNotificationService>();
builder.Services.AddReadyRoamJwt(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Notification Service API",
    "Notification Center and push notification messaging service for ReadyRoam.");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MigrateDatabase<NotificationDbContext>();

app.MapGroup("/notifications").MapNotificationEndpoints();

app.Run();
