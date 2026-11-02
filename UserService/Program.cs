using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using UserService.Data;
using UserService.Endpoints;
using UserService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<UserDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddDistributedMemoryCache();
builder.Services.AddScoped<IVerificationCodeService, VerificationCodeService>();
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddReadyRoamJwt(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam User Service API",
    "Authentication and user management service for ReadyRoam.");

builder.Services.AddHttpClient("MailService", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:MailService"] ?? "http://mail-service:8080");
    client.Timeout = TimeSpan.FromSeconds(15);
});

builder.Services.AddHttpClient("AIService", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:AIService"] ?? "http://ai-service:8080");
    client.Timeout = TimeSpan.FromSeconds(10);
});

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MigrateDatabase<UserDbContext>();

app.MapGroup("/auth").MapAuthEndpoints();

app.Run();
