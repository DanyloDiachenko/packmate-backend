using System;
using System.Text.Json.Serialization;
using TripService.Entities;

namespace TripService.DTOs;








public record CreateTripRequest(
    Destination? Destination,
    DateOnly DepartDate,
    DateOnly ReturnDate,
    List<string> Tags,
    List<CreateLuggageRequest>? Luggage = null,
    string TripType = TripTypes.Single,
    string? Name = null,
    List<TripStopRequest>? Stops = null
);









public record UpdateTripRequest(
    Destination? Destination,
    DateOnly DepartDate,
    DateOnly ReturnDate,
    List<string>? Tags,
    bool? IsArchived = null,
    string? Name = null
);





public record SetTripArchivedRequest(bool IsArchived);












public record TripResponse(
    Guid Id,
    Guid UserId,
    Destination Destination,
    DateOnly DepartDate,
    DateOnly ReturnDate,
    List<string> Tags,
    bool IsArchived,
    DateTime CreatedAt,
    bool HasLuggageConfig = false,
    string TripType = TripTypes.Single,
    string? Name = null,
    List<TripStopResponse>? Stops = null
);






public record PaginatedTripsResponse(
    [property: JsonPropertyName("totalItems")] int TotalItems,
    [property: JsonPropertyName("trips")] IReadOnlyList<TripResponse> Trips
);





