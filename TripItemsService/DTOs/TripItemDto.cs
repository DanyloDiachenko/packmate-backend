namespace TripItemsService.DTOs;








public record CreateTripItemRequest(
    string Section,
    string Title,
    int Quantity = 1,
    string? Tag = null,
    int? WeightGrams = null
);





public record BulkCreateTripItemsRequest(
    List<CreateTripItemRequest> Items
);









public record UpdateTripItemRequest(
    string? Section,
    string? Title,
    int? Quantity,
    bool? IsTaken,
    string? Tag
);











public record TripItemResponse(
    Guid Id,
    Guid TripId,
    string Section,
    string Title,
    int Quantity,
    bool IsTaken,
    string? Tag,
    Guid? LuggageId = null,
    int? WeightGrams = null,
    int? EstimatedWeightGrams = null,
    string? WeightSource = null,
    double? WeightConfidence = null
);






public record TripSectionGroupResponse(
    string Section,
    List<TripItemResponse> Items
);






public record SetWeightRequest(int? WeightGrams, string? Source = null);

public record AssignLuggageRequest(Guid? LuggageId);

public record BatchAssignLuggageRequest(List<Guid> ItemIds, Guid? LuggageId);

public record LuggageBagStatDto(
    Guid LuggageId,
    int ItemCount,
    int? KnownWeightGrams,
    int UnknownItemCount
);

public record TripLuggageStatsResponse(
    List<LuggageBagStatDto> BagStats,
    int UnassignedCount
);




public record TripSummaryDto(
    Guid Id,
    bool IsArchived
);

public record SyncUpdateItemRequest(
    Guid Id,
    string? Section = null,
    string? Title = null,
    int? Quantity = null,
    string? Tag = null
);

public record SyncTripItemsRequest(
    List<CreateTripItemRequest>? ItemsToAdd = null,
    List<Guid>? ItemIdsToRemove = null,
    List<SyncUpdateItemRequest>? ItemsToUpdate = null
);