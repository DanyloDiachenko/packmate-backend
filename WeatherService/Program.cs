using Microsoft.Extensions.Options;
using ReadyRoam.Common.Extensions;
using WeatherService.Endpoints;
using WeatherService.Services;
using WeatherService.Settings;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<RedisSettings>(builder.Configuration.GetSection("Redis"));

builder.Services.AddHttpClient<OpenMeteoWeatherService>(client =>
    client.Timeout = TimeSpan.FromSeconds(10));

builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration["Redis:Configuration"] ?? "localhost:6379";
    options.InstanceName = "ReadyRoam_";
});

builder.Services.AddScoped<IWeatherProviderService>(sp =>
{
    var openMeteo = sp.GetRequiredService<OpenMeteoWeatherService>();
    var cache = sp.GetRequiredService<Microsoft.Extensions.Caching.Distributed.IDistributedCache>();
    var redisOptions = sp.GetRequiredService<IOptions<RedisSettings>>();
    return new CachedWeatherService(openMeteo, cache, redisOptions);
});

builder.Services.AddReadyRoamSwagger(
    "ReadyRoam Weather Service API",
    "Weather forecast and climate condition service for ReadyRoam.");

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.MapGroup("/weather").MapWeatherEndpoints();

app.Run();
