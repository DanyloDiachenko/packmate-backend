namespace TripService.Entities;

public static class LuggageType
{
    public const string PersonalItem = "personal_item";
    public const string CarryOn = "carry_on";
    public const string CheckedBaggage = "checked_baggage";

    private static readonly string[] _valid = [PersonalItem, CarryOn, CheckedBaggage];
    public static bool IsValid(string? type) => type != null && _valid.Contains(type);

    public static string DefaultName(string type) => type switch
    {
        PersonalItem => "Personal item",
        CarryOn => "Carry-on",
        CheckedBaggage => "Checked baggage",
        _ => type
    };
}

public class TripLuggage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }
    public Trip Trip { get; set; } = default!;
    public string Type { get; set; } = LuggageType.CarryOn;
    public string Name { get; set; } = string.Empty;
    public int? WeightLimitGrams { get; set; }
    public int? EmptyBagWeightGrams { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
