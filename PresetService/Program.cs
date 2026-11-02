using FluentValidation;
using Microsoft.EntityFrameworkCore;
using ReadyRoam.Common.Extensions;
using PresetService.Data;
using PresetService.Endpoints;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<PresetDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddReadyRoamJwt(builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Presets Service API",
    "User packing presets management service for ReadyRoam.");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.UseAuthentication();
app.UseAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PresetDbContext>();
    db.Database.EnsureCreated();
}

app.MapGroup("/presets")
   .RequireAuthorization()
   .MapPresetEndpoints();

app.MapGet("/preset/{id:guid}", (Guid id, HttpContext ctx) => Results.Redirect($"/presets/{id}"))
   .RequireAuthorization()
   .ExcludeFromDescription();

app.Run();
