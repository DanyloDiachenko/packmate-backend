using TripService.Entities;

namespace TripService.DTOs;

public record TripStopRequest(
    Destination Destination,
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    List<string>? Tags = null
);

public record UpdateTripStopRequest(
    Destination? Destination,
    DateOnly? ArrivalDate,
    DateOnly? DepartureDate,
    List<string>? Tags = null
);

public record ReorderStopsRequest(List<Guid> StopIds);

public record TripStopResponse(
    Guid Id,
    int Position,
    Destination Destination,
    DateOnly ArrivalDate,
    DateOnly DepartureDate,
    int NightsCount,
    List<string> Tags,
    string? WeatherToday,
    string? CurrentSeason,
    bool HasWeatherImpact
);

public record TripValidationError(string Error, string? Field, string Message)
{
    public static TripValidationError For(string field, string message) =>
        new("validation_error", field, message);
}
