using ReadyRoam.Common.DTOs;
using Microsoft.AspNetCore.Mvc;
using TripService.Data;
using System.Security.Claims;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TripService.Extensions;
using ReadyRoam.Common.Extensions;
using TripService.DTOs;
using TripService.Entities;
using TripService.Clients;
using TripService.Services;
using TripService.Infrastructure;

namespace TripService.Endpoints;

public static class TripEndpoints
{
    public static RouteGroupBuilder MapTripEndpoints(this RouteGroupBuilder group)
    {
        group.WithTags("Trips");

        group.MapGet("/", async (
            [FromQuery] int? limit,
            [FromQuery] int? page,
            [FromQuery] int? offset,
            [FromQuery] bool? isArchived,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            ITripArchiveService archiveService,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();
            await archiveService.AutoArchiveExpiredAsync(userId, ct);

            var baseQuery = db.Trips
                .AsNoTracking()
                .Include(t => t.Stops)
                .Where(t => t.UserId == userId);

            if (isArchived.HasValue)
            {
                baseQuery = baseQuery.Where(t => t.IsArchived == isArchived.Value);
            }

            var totalItems = await baseQuery.CountAsync(ct);

            IQueryable<Trip> query = isArchived == true
                ? baseQuery.OrderByDescending(t => t.ReturnDate)
                : baseQuery.OrderBy(t => t.DepartDate);

            var effectiveLimit = limit is > 0 ? limit.Value : (page is > 1 ? 20 : (int?)null);

            if (offset is > 0)
            {
                query = query.Skip(offset.Value);
            }
            else if (page is > 1 && effectiveLimit.HasValue)
            {
                query = query.Skip((page.Value - 1) * effectiveLimit.Value);
            }

            if (effectiveLimit.HasValue)
            {
                query = query.Take(effectiveLimit.Value);
            }

            var trips = (await query.ToListAsync(ct)).Select(t => t.ToResponse()).ToList();
            return Results.Ok(new PaginatedTripsResponse(totalItems, trips));
        })
        .WithName("GetUserTrips")
        .WithSummary("List all trips for the authenticated user with pagination and optional archive filter")
        .WithDescription("Returns a paginated response containing total trip count and list of trips created by the authenticated user, ordered by departure date. Supports limit, page, offset, and isArchived query parameters.")
        .Produces<PaginatedTripsResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapGet("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            ITripArchiveService archiveService,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips
                .Include(t => t.Stops)
                .FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId, ct);

            if (trip == null)
            {
                return Results.NotFound(new ErrorResponse("Trip was not found"));
            }

            await archiveService.AutoArchiveIfExpiredAsync(trip, ct);
            return Results.Ok(trip.ToResponse());
        })
        .WithName("GetTripById")
        .WithSummary("Get a trip by ID")
        .WithDescription("Retrieves the details of a specific trip belonging to the authenticated user.")
        .Produces<TripResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/", async (
            CreateTripRequest request,
            IValidator<CreateTripRequest> validator,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            ITripConflictChecker conflictChecker
        ) =>
        {
            var validationResult = await validator.ValidateAsync(request);
            if (!validationResult.IsValid)
            {
                return Results.ValidationProblem(validationResult.ToDictionary());
            }

            var userId = userClaims.GetUserId();

            var isMulti = request.TripType == TripTypes.Multi;

            DateOnly effectiveDepartDate;
            DateOnly effectiveReturnDate;
            Destination effectiveDestination;

            if (isMulti)
            {
                if (request.Stops == null || request.Stops.Count < 2)
                    return Results.UnprocessableEntity(
                        TripValidationError.For("stops", "Multi-destination trip requires at least 2 stops"));

                effectiveDepartDate = request.Stops[0].ArrivalDate;
                effectiveReturnDate = request.Stops[^1].DepartureDate;
                effectiveDestination = request.Stops[0].Destination;
            }
            else
            {
                if (request.Destination == null)
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["destination"] = ["Destination is required for single-destination trips"]
                    });
                effectiveDepartDate = request.DepartDate;
                effectiveReturnDate = request.ReturnDate;
                effectiveDestination = request.Destination;
            }

            if (await conflictChecker.HasOverlapAsync(userId, effectiveDepartDate, effectiveReturnDate))
            {
                return Results.BadRequest(new ErrorResponse("Trip dates overlap with an existing trip. Multiple trips cannot cover the same date range."));
            }

            var trip = new Trip
            {
                UserId = userId,
                Destination = effectiveDestination,
                DepartDate = effectiveDepartDate,
                ReturnDate = effectiveReturnDate,
                Tags = request.Tags ?? new List<string>(),
                IsArchived = false,
                TripType = isMulti ? TripTypes.Multi : TripTypes.Single,
                Name = request.Name?.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            db.Trips.Add(trip);

            if (isMulti)
            {
                var stops = request.Stops!.Select((s, idx) => new TripStop
                {
                    TripId = trip.Id,
                    Position = idx,
                    Destination = s.Destination,
                    ArrivalDate = s.ArrivalDate,
                    DepartureDate = s.DepartureDate,
                    Tags = s.Tags ?? new List<string>(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }).ToList();
                db.TripStops.AddRange(stops);
                trip.Stops = stops;
            }

            if (request.Luggage is { Count: > 0 })
            {
                trip.HasLuggageConfig = true;
                var bags = request.Luggage.Select((l, idx) => new TripLuggage
                {
                    TripId = trip.Id,
                    Type = l.Type,
                    Name = string.IsNullOrWhiteSpace(l.Name) ? LuggageType.DefaultName(l.Type) : l.Name.Trim(),
                    WeightLimitGrams = l.WeightLimitGrams,
                    EmptyBagWeightGrams = l.EmptyBagWeightGrams,
                    SortOrder = idx,
                    CreatedAt = DateTime.UtcNow
                }).ToList();
                db.TripLuggages.AddRange(bags);
            }

            await db.SaveChangesAsync();

            return Results.Created($"/trips/{trip.Id}", trip.ToResponse());
        })
        .WithName("CreateTrip")
        .WithSummary("Create a new trip")
        .WithDescription("Creates a new trip destination with departure and return dates for the authenticated user, validating that dates do not overlap with existing trips.")
        .Produces<TripResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPost("/{presetId:guid}", async (
            Guid presetId,
            CreateTripRequest request,
            IValidator<CreateTripRequest> validator,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            ITripConflictChecker conflictChecker,
            IHttpClientFactory httpFactory,
            HttpContext httpContext,
            CancellationToken ct
        ) =>
        {
            var validationResult = await validator.ValidateAsync(request, ct);
            if (!validationResult.IsValid)
            {
                return Results.ValidationProblem(validationResult.ToDictionary());
            }

            var userId = userClaims.GetUserId();

            var authHeader = httpContext.Request.Headers.Authorization.ToString();
            var presetClient = httpFactory.CreateClient("PresetService");
            if (!string.IsNullOrEmpty(authHeader))
            {
                presetClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", authHeader);
            }

            PresetDto? preset = null;
            try
            {
                preset = await presetClient.GetFromJsonAsync<PresetDto>($"/presets/{presetId}", ct);
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return Results.NotFound(new ErrorResponse("Selected preset was not found."));
            }
            catch
            {
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway, detail: "Preset Service is temporarily unavailable.");
            }

            if (preset == null)
            {
                return Results.NotFound(new ErrorResponse("Selected preset was not found."));
            }

            var isMulti = request.TripType == TripTypes.Multi;

            DateOnly effectiveDepartDate;
            DateOnly effectiveReturnDate;
            Destination effectiveDestination;

            if (isMulti)
            {
                if (request.Stops == null || request.Stops.Count < 2)
                    return Results.UnprocessableEntity(
                        TripValidationError.For("stops", "Multi-destination trip requires at least 2 stops"));

                effectiveDepartDate = request.Stops[0].ArrivalDate;
                effectiveReturnDate = request.Stops[^1].DepartureDate;
                effectiveDestination = request.Stops[0].Destination;
            }
            else
            {
                if (request.Destination == null)
                    return Results.ValidationProblem(new Dictionary<string, string[]>
                    {
                        ["destination"] = ["Destination is required for single-destination trips"]
                    });
                effectiveDepartDate = request.DepartDate;
                effectiveReturnDate = request.ReturnDate;
                effectiveDestination = request.Destination;
            }

            if (await conflictChecker.HasOverlapAsync(userId, effectiveDepartDate, effectiveReturnDate, ct: ct))
            {
                return Results.BadRequest(new ErrorResponse("Trip dates overlap with an existing trip. Multiple trips cannot cover the same date range."));
            }

            var trip = new Trip
            {
                UserId = userId,
                Destination = effectiveDestination,
                DepartDate = effectiveDepartDate,
                ReturnDate = effectiveReturnDate,
                Tags = request.Tags ?? new List<string>(),
                IsArchived = false,
                TripType = isMulti ? TripTypes.Multi : TripTypes.Single,
                Name = request.Name?.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            db.Trips.Add(trip);

            if (isMulti)
            {
                var stops = request.Stops!.Select((s, idx) => new TripStop
                {
                    TripId = trip.Id,
                    Position = idx,
                    Destination = s.Destination,
                    ArrivalDate = s.ArrivalDate,
                    DepartureDate = s.DepartureDate,
                    Tags = s.Tags ?? new List<string>(),
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                }).ToList();
                db.TripStops.AddRange(stops);
                trip.Stops = stops;
            }

            if (request.Luggage is { Count: > 0 })
            {
                trip.HasLuggageConfig = true;
                var bags = request.Luggage.Select((l, idx) => new TripLuggage
                {
                    TripId = trip.Id,
                    Type = l.Type,
                    Name = string.IsNullOrWhiteSpace(l.Name) ? LuggageType.DefaultName(l.Type) : l.Name.Trim(),
                    WeightLimitGrams = l.WeightLimitGrams,
                    EmptyBagWeightGrams = l.EmptyBagWeightGrams,
                    SortOrder = idx,
                    CreatedAt = DateTime.UtcNow
                }).ToList();
                db.TripLuggages.AddRange(bags);
            }

            await db.SaveChangesAsync(ct);

            if (preset.Categories != null && preset.Categories.Count > 0)
            {
                var itemsToInsert = preset.Categories.Values
                    .SelectMany(items => items)
                    .Select(i => new CreateTripItemFromPresetDto(
                        Section: i.Section,
                        Title: i.Title,
                        Quantity: i.Quantity > 0 ? i.Quantity : 1,
                        Tag: i.Tag,
                        WeightGrams: i.WeightGrams
                    ))
                    .ToList();

                if (itemsToInsert.Count > 0)
                {
                    try
                    {
                        var tripItemsClient = httpFactory.CreateClient("TripItemsService");
                        if (!string.IsNullOrEmpty(authHeader))
                        {
                            tripItemsClient.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", authHeader);
                        }

                        await tripItemsClient.PostAsJsonAsync($"/trip-items/{trip.Id}/bulk", new BulkCreateTripItemsPayload(itemsToInsert), ct);
                    }
                    catch
                    {
                    }
                }
            }

            return Results.Created($"/trips/{trip.Id}", trip.ToResponse());
        })
        .WithName("CreateTripWithPreset")
        .WithSummary("Create a new trip and populate packing items from a preset")
        .WithDescription("Creates a new trip destination with dates for the authenticated user and automatically populates items from the specified packing preset.")
        .Produces<TripResponse>(StatusCodes.Status201Created)
        .ProducesValidationProblem()
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status502BadGateway);


        group.MapPatch("/{id:guid}", async (
            Guid id,
            UpdateTripRequest request,
            IValidator<UpdateTripRequest> validator,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            ITripConflictChecker conflictChecker
        ) =>
        {
            var validationResult = await validator.ValidateAsync(request);
            if (!validationResult.IsValid)
            {
                return Results.ValidationProblem(validationResult.ToDictionary());
            }

            var userId = userClaims.GetUserId();

            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);
            if (trip == null)
            {
                return Results.NotFound(new ErrorResponse("Trip not found"));
            }

            if (trip.IsArchived && request.IsArchived != false)
            {
                return Results.BadRequest(new ErrorResponse("Archived trips cannot be edited. Please unarchive the trip first."));
            }

            if (request.DepartDate != default || request.ReturnDate != default)
            {
                if (trip.TripType == TripTypes.Multi)
                    return Results.UnprocessableEntity(
                        new ErrorResponse("Dates of multi-destination trips are managed through stops. Use the stops endpoints to update individual stop dates."));

                var targetDepart = request.DepartDate != default ? request.DepartDate : trip.DepartDate;
                var targetReturn = request.ReturnDate != default ? request.ReturnDate : trip.ReturnDate;

                if (await conflictChecker.HasOverlapAsync(userId, targetDepart, targetReturn, excludeId: id))
                {
                    return Results.BadRequest(new ErrorResponse("Trip dates overlap with an existing trip. Multiple trips cannot cover the same date range."));
                }
            }

            if (request.Destination != null) trip.Destination = request.Destination;
            if (request.DepartDate != default) trip.DepartDate = request.DepartDate;
            if (request.ReturnDate != default) trip.ReturnDate = request.ReturnDate;
            if (request.Tags != null) trip.Tags = request.Tags;
            if (request.IsArchived.HasValue) trip.IsArchived = request.IsArchived.Value;
            if (request.Name != null) trip.Name = request.Name.Trim();
            await db.SaveChangesAsync();
            return Results.Ok(trip.ToResponse());
        })
        .WithName("UpdateTrip")
        .WithSummary("Partially update an existing trip")
        .WithDescription("Updates destination, dates, tags, or archived status for an existing trip belonging to the authenticated user, validating date ranges.")
        .Produces<TripResponse>(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/archive", async (
            Guid id,
            ClaimsPrincipal userClaims,
            TripDbContext db
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

            if (trip == null)
            {
                return Results.NotFound(new ErrorResponse("Trip not found"));
            }

            trip.IsArchived = true;
            await db.SaveChangesAsync();
            return Results.Ok(trip.ToResponse());
        })
        .WithName("ArchiveTrip")
        .WithSummary("Archive a trip")
        .WithDescription("Sets isArchived to true for a specific trip belonging to the authenticated user.")
        .Produces<TripResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/unarchive", async (
            Guid id,
            ClaimsPrincipal userClaims,
            TripDbContext db
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

            if (trip == null)
            {
                return Results.NotFound(new ErrorResponse("Trip not found"));
            }

            trip.IsArchived = false;
            await db.SaveChangesAsync();
            return Results.Ok(trip.ToResponse());
        })
        .WithName("UnarchiveTrip")
        .WithSummary("Unarchive a trip")
        .WithDescription("Sets isArchived to false for a specific trip belonging to the authenticated user.")
        .Produces<TripResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/{id:guid}", async (
            Guid id,
            ClaimsPrincipal userClaims,
            TripDbContext db
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);

            if (trip == null)
            {
                return Results.NotFound(new ErrorResponse("Trip not found"));
            }

            db.Trips.Remove(trip);
            await db.SaveChangesAsync();

            return Results.NoContent();
        })
        .WithName("DeleteTrip")
        .WithSummary("Delete a trip by ID")
        .WithDescription("Deletes a trip belonging to the authenticated user.")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{id:guid}/ai-recommendations", async (
            Guid id,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            IHttpClientFactory httpFactory,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();

            var trip = await db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id && t.UserId == userId);
            if (trip == null)
            {
                return Results.NotFound(new ErrorResponse("Trip not found"));
            }

            var tripDays = Math.Max(1, trip.ReturnDate.DayNumber - trip.DepartDate.DayNumber + 1);

            var weatherClient = httpFactory.CreateClient("WeatherService");
            WeatherDto? weather = null;
            try
            {
                var weatherUrl = $"/weather?city={Uri.EscapeDataString(trip.Destination.City)}&country={Uri.EscapeDataString(trip.Destination.Country)}&departDate={trip.DepartDate:yyyy-MM-dd}";
                weather = await weatherClient.GetFromJsonAsync<WeatherDto>(weatherUrl, ct);
            }
            catch
            {
            }
            var itemsClient = httpFactory.CreateClient("TripItemsService");
            var existingItemLabels = new List<string>();
            try
            {
                var itemsResponse = await itemsClient.GetFromJsonAsync<List<TripSectionGroupDto>>($"/trip-items/{trip.Id}", ct);
                if (itemsResponse != null)
                {
                    existingItemLabels = itemsResponse.SelectMany(s => s.Items).Select(i => i.Label).ToList();
                }
            }
            catch
            {
            }
            var aiClient = httpFactory.CreateClient("AIService");
            var aiRequest = new AiRecommendationRequestDto(
                City: trip.Destination.City,
                Country: trip.Destination.Country,
                TripDays: tripDays,
                TripType: trip.Tags != null && trip.Tags.Count > 0 ? string.Join(", ", trip.Tags) : "general",
                WeatherSummary: weather?.ConditionDescription ?? weather?.WeatherToday ?? "Mild",
                CurrentSeason: weather?.CurrentSeason ?? trip.Destination.CurrentSeason ?? "Summer",
                ExistingItems: existingItemLabels
            );
            var aiResponse = await aiClient.PostAsJsonAsync("/ai/recommendations", aiRequest, ct);
            if (!aiResponse.IsSuccessStatusCode)
            {
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway, detail: "AI Service is temporarily unavailable");
            }
            var recommendations = await aiResponse.Content.ReadFromJsonAsync<AiRecommendationResponseDto>(cancellationToken: ct);
            return Results.Ok(recommendations);
        })
        .WithName("GetTripAiRecommendations")
        .WithSummary("Generate AI packing recommendations for trip")
        .WithDescription("Fetches trip weather, aggregates existing items, and requests AI packing recommendations tailored to destination and trip duration.")
        .Produces<AiRecommendationResponseDto>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status502BadGateway);

        return group;
    }
}
