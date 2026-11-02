using System;

namespace TripItemsService.Entities;

public class TripItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TripId { get; set; }

    public string Section { get; set; } = string.Empty;
    public string Title { get; set; } = String.Empty;
    public int Quantity { get; set; } = 1;
    public bool IsTaken { get; set; } = false;
    public string? Tag { get; set; } = "important";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public Guid? StopId { get; set; }
    public Guid? LuggageId { get; set; }
    public int? WeightGrams { get; set; }
    public int? EstimatedWeightGrams { get; set; }
    public string WeightSource { get; set; } = "unknown";
    public double? WeightConfidence { get; set; }
}