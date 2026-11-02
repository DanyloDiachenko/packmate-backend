namespace TripService.DTOs;

public record CreateLuggageRequest(
    string Type,
    string? Name = null,
    int? WeightLimitGrams = null,
    int? EmptyBagWeightGrams = null
);

public record UpdateLuggageRequest(
    string? Name,
    int? WeightLimitGrams,
    int? EmptyBagWeightGrams
);

public record ReplaceLuggageRequest(
    List<CreateLuggageRequest> Bags
);

public record LuggageBagResponse(
    Guid Id,
    string Type,
    string Name,
    int? WeightLimitGrams,
    int? EmptyBagWeightGrams,
    int SortOrder,
    LuggageStatsDto Stats
);

public record LuggageStatsDto(
    int AssignedItemsCount,
    int? KnownWeightGrams,
    int UnknownWeightItemsCount,
    string Status
);

public record TripLuggageListResponse(
    List<LuggageBagResponse> Bags,
    int UnassignedItemsCount
);

public record LuggageBagStat(
    Guid LuggageId,
    int ItemCount,
    int? KnownWeightGrams,
    int UnknownItemCount
);

public record LuggageStatsPayload(
    List<LuggageBagStat> BagStats,
    int UnassignedCount
);
