using TripService.DTOs;
using TripService.Entities;

namespace TripService.Extensions;

public static class TripMappingExtensions
{
    public static TripResponse ToResponse(this Trip trip) =>
        new(trip.Id, trip.UserId, trip.Destination, trip.DepartDate, trip.ReturnDate,
            trip.Tags, trip.IsArchived, trip.CreatedAt, trip.HasLuggageConfig,
            trip.TripType, trip.Name,
            trip.Stops?.OrderBy(s => s.Position).Select(s => s.ToResponse()).ToList());

    public static TripStopResponse ToResponse(this TripStop s) =>
        new(s.Id, s.Position, s.Destination, s.ArrivalDate, s.DepartureDate,
            s.NightsCount, s.Tags, s.WeatherToday, s.CurrentSeason, s.HasWeatherImpact);
}
