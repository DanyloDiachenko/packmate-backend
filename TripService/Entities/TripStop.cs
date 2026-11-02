namespace TripService.Entities;

public static class TripTypes
{
    public const string Single = "single";
    public const string Multi = "multi";
    public static bool IsValid(string? t) => t == Single || t == Multi;
}

public class TripStop
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = default!;
    public int Position { get; set; }
    public Destination Destination { get; set; } = default!;
    public DateOnly ArrivalDate { get; set; }
    public DateOnly DepartureDate { get; set; }
    public List<string> Tags { get; set; } = new();
    public string? WeatherToday { get; set; }
    public string? CurrentSeason { get; set; }
    public bool HasWeatherImpact { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public int NightsCount => DepartureDate.DayNumber - ArrivalDate.DayNumber;
}
