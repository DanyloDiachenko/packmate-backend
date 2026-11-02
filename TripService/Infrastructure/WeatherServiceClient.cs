using TripService.DTOs;

namespace TripService.Infrastructure;

public interface IWeatherServiceClient
{
    Task<ExternalTripDailyForecastResponse?> GetDailyForecastAsync(
        string city,
        string country,
        DateOnly departDate,
        DateOnly returnDate,
        CancellationToken ct = default);
}

public class WeatherServiceClient : IWeatherServiceClient
{
    private readonly HttpClient _http;

    public WeatherServiceClient(HttpClient http) => _http = http;

    public async Task<ExternalTripDailyForecastResponse?> GetDailyForecastAsync(
        string city,
        string country,
        DateOnly departDate,
        DateOnly returnDate,
        CancellationToken ct = default)
    {
        var url = $"/weather/daily?city={Uri.EscapeDataString(city)}" +
                  $"&country={Uri.EscapeDataString(country)}" +
                  $"&departDate={departDate:yyyy-MM-dd}" +
                  $"&returnDate={returnDate:yyyy-MM-dd}";

        var response = await _http.GetAsync(url, ct);
        if (!response.IsSuccessStatusCode) return null;
        return await response.Content.ReadFromJsonAsync<ExternalTripDailyForecastResponse>(cancellationToken: ct);
    }
}
