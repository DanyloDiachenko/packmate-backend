using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using TripItemsService.Data;
using TripItemsService.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<TripItemsDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddReadyRoamJwt(builder.Configuration);
builder.Services.AddAuthorization();

builder.Services.AddHttpClient("TripService", client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:TripService"] ?? "http://trip-service:8080"));

builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Trip Items Service API",
    "Packing items and checklist management service for ReadyRoam.");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();
app.MigrateDatabase<TripItemsDbContext>();

app.MapGroup("/trip-items")
   .RequireAuthorization()
   .MapTripItemEndpoints();

app.Run();
