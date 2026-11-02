using ReadyRoam.Common.DTOs;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TripService.Data;
using TripService.DTOs;
using TripService.Entities;
using TripService.Extensions;
using ReadyRoam.Common.Extensions;
using TripService.Infrastructure;

namespace TripService.Endpoints;

public static class LuggageEndpoints
{
    public static RouteGroupBuilder MapLuggageEndpoints(this RouteGroupBuilder group)
    {
        group.WithTags("Luggage");

        group.MapGet("/{tripId:guid}/luggage", async (
            Guid tripId,
            ClaimsPrincipal user,
            TripDbContext db,
            ITripItemsServiceClient tripItemsClient,
            CancellationToken ct
        ) =>
        {
            var userId = user.GetUserId();
            var tripExists = await db.Trips.AnyAsync(t => t.Id == tripId && t.UserId == userId, ct);
            if (!tripExists) return Results.NotFound(new ErrorResponse("Trip not found"));

            var bags = await db.TripLuggages
                .AsNoTracking()
                .Where(l => l.TripId == tripId)
                .OrderBy(l => l.SortOrder)
                .ToListAsync(ct);

            var stats = await tripItemsClient.GetLuggageStatsAsync(tripId, ct);

            var bagResponses = bags.Select(b =>
            {
                var s = stats?.BagStats.FirstOrDefault(x => x.LuggageId == b.Id);
                return new LuggageBagResponse(
                    Id: b.Id,
                    Type: b.Type,
                    Name: b.Name,
                    WeightLimitGrams: b.WeightLimitGrams,
                    EmptyBagWeightGrams: b.EmptyBagWeightGrams,
                    SortOrder: b.SortOrder,
                    Stats: new LuggageStatsDto(
                        AssignedItemsCount: s?.ItemCount ?? 0,
                        KnownWeightGrams: s?.KnownWeightGrams,
                        UnknownWeightItemsCount: s?.UnknownItemCount ?? 0,
                        Status: ComputeStatus(b, s)
                    )
                );
            }).ToList();

            return Results.Ok(new TripLuggageListResponse(
                Bags: bagResponses,
                UnassignedItemsCount: stats?.UnassignedCount ?? 0
            ));
        })
        .WithName("GetTripLuggage")
        .WithSummary("Get luggage configuration for a trip")
        .Produces<TripLuggageListResponse>(StatusCodes.Status200OK)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPost("/{tripId:guid}/luggage", async (
            Guid tripId,
            CreateLuggageRequest request,
            ClaimsPrincipal user,
            TripDbContext db,
            CancellationToken ct
        ) =>
        {
            var userId = user.GetUserId();
            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId, ct);
            if (trip is null) return Results.NotFound(new ErrorResponse("Trip not found"));

            if (!LuggageType.IsValid(request.Type))
                return Results.BadRequest(new ErrorResponse($"Invalid luggage type. Allowed: personal_item, carry_on, checked_baggage"));

            var maxOrder = await db.TripLuggages
                .Where(l => l.TripId == tripId)
                .Select(l => (int?)l.SortOrder)
                .MaxAsync(ct) ?? -1;

            var bag = new TripLuggage
            {
                TripId = tripId,
                Type = request.Type,
                Name = string.IsNullOrWhiteSpace(request.Name) ? LuggageType.DefaultName(request.Type) : request.Name.Trim(),
                WeightLimitGrams = request.WeightLimitGrams,
                EmptyBagWeightGrams = request.EmptyBagWeightGrams,
                SortOrder = maxOrder + 1,
                CreatedAt = DateTime.UtcNow
            };

            db.TripLuggages.Add(bag);
            trip.HasLuggageConfig = true;
            await db.SaveChangesAsync(ct);

            return Results.Created($"/trips/{tripId}/luggage/{bag.Id}", ToBagResponse(bag, null));
        })
        .WithName("AddLuggageBag")
        .WithSummary("Add a luggage bag to a trip")
        .Produces<LuggageBagResponse>(StatusCodes.Status201Created)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPatch("/{tripId:guid}/luggage/{bagId:guid}", async (
            Guid tripId,
            Guid bagId,
            UpdateLuggageRequest request,
            ClaimsPrincipal user,
            TripDbContext db,
            CancellationToken ct
        ) =>
        {
            var userId = user.GetUserId();
            var tripExists = await db.Trips.AnyAsync(t => t.Id == tripId && t.UserId == userId, ct);
            if (!tripExists) return Results.NotFound(new ErrorResponse("Trip not found"));

            var bag = await db.TripLuggages.FirstOrDefaultAsync(l => l.Id == bagId && l.TripId == tripId, ct);
            if (bag is null) return Results.NotFound(new ErrorResponse("Luggage bag not found"));

            if (!string.IsNullOrWhiteSpace(request.Name)) bag.Name = request.Name.Trim();
            if (request.WeightLimitGrams.HasValue) bag.WeightLimitGrams = request.WeightLimitGrams.Value;
            if (request.EmptyBagWeightGrams.HasValue) bag.EmptyBagWeightGrams = request.EmptyBagWeightGrams.Value;

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToBagResponse(bag, null));
        })
        .WithName("UpdateLuggageBag")
        .WithSummary("Update a luggage bag")
        .Produces<LuggageBagResponse>(StatusCodes.Status200OK)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapDelete("/{tripId:guid}/luggage/{bagId:guid}", async (
            Guid tripId,
            Guid bagId,
            ClaimsPrincipal user,
            TripDbContext db,
            ITripItemsServiceClient tripItemsClient,
            CancellationToken ct
        ) =>
        {
            var userId = user.GetUserId();
            var tripExists = await db.Trips.AnyAsync(t => t.Id == tripId && t.UserId == userId, ct);
            if (!tripExists) return Results.NotFound(new ErrorResponse("Trip not found"));

            var bag = await db.TripLuggages.FirstOrDefaultAsync(l => l.Id == bagId && l.TripId == tripId, ct);
            if (bag is null) return Results.NotFound(new ErrorResponse("Luggage bag not found"));

            await tripItemsClient.UnassignBagAsync(tripId, bagId, ct);

            db.TripLuggages.Remove(bag);

            var remainingCount = await db.TripLuggages.CountAsync(l => l.TripId == tripId && l.Id != bagId, ct);
            if (remainingCount == 0)
            {
                var trip = await db.Trips.FindAsync([tripId], ct);
                if (trip is not null) trip.HasLuggageConfig = false;
            }

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        })
        .WithName("DeleteLuggageBag")
        .WithSummary("Remove a luggage bag from a trip")
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        group.MapPut("/{tripId:guid}/luggage", async (
            Guid tripId,
            ReplaceLuggageRequest request,
            ClaimsPrincipal user,
            TripDbContext db,
            ITripItemsServiceClient tripItemsClient,
            CancellationToken ct
        ) =>
        {
            var userId = user.GetUserId();
            var trip = await db.Trips.FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId, ct);
            if (trip is null) return Results.NotFound(new ErrorResponse("Trip not found"));

            if (request.Bags.Any(b => !LuggageType.IsValid(b.Type)))
                return Results.BadRequest(new ErrorResponse("Invalid luggage type. Allowed: personal_item, carry_on, checked_baggage"));

            await tripItemsClient.UnassignAllLuggageAsync(tripId, ct);

            var existingBags = await db.TripLuggages.Where(l => l.TripId == tripId).ToListAsync(ct);
            db.TripLuggages.RemoveRange(existingBags);

            var newBags = request.Bags.Select((b, idx) => new TripLuggage
            {
                TripId = tripId,
                Type = b.Type,
                Name = string.IsNullOrWhiteSpace(b.Name) ? LuggageType.DefaultName(b.Type) : b.Name.Trim(),
                WeightLimitGrams = b.WeightLimitGrams,
                EmptyBagWeightGrams = b.EmptyBagWeightGrams,
                SortOrder = idx,
                CreatedAt = DateTime.UtcNow
            }).ToList();

            db.TripLuggages.AddRange(newBags);
            trip.HasLuggageConfig = newBags.Count > 0;
            await db.SaveChangesAsync(ct);

            var stats = await tripItemsClient.GetLuggageStatsAsync(tripId, ct);
            var bagResponses = newBags.Select(b => ToBagResponse(b, stats?.BagStats.FirstOrDefault(s => s.LuggageId == b.Id))).ToList();
            return Results.Ok(new TripLuggageListResponse(bagResponses, UnassignedItemsCount: stats?.UnassignedCount ?? 0));
        })
        .WithName("ReplaceTripLuggage")
        .WithSummary("Replace all luggage bags for a trip")
        .Produces<TripLuggageListResponse>(StatusCodes.Status200OK)
        .Produces<ErrorResponse>(StatusCodes.Status400BadRequest)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound);

        return group;
    }

    private static LuggageBagResponse ToBagResponse(TripLuggage bag, LuggageBagStat? stat) =>
        new(
            Id: bag.Id,
            Type: bag.Type,
            Name: bag.Name,
            WeightLimitGrams: bag.WeightLimitGrams,
            EmptyBagWeightGrams: bag.EmptyBagWeightGrams,
            SortOrder: bag.SortOrder,
            Stats: new LuggageStatsDto(
                AssignedItemsCount: stat?.ItemCount ?? 0,
                KnownWeightGrams: stat?.KnownWeightGrams,
                UnknownWeightItemsCount: stat?.UnknownItemCount ?? 0,
                Status: ComputeStatus(bag, stat)
            )
        );

    private static string ComputeStatus(TripLuggage bag, LuggageBagStat? stat)
    {
        if (stat is null || stat.ItemCount == 0) return "ok";
        if (bag.WeightLimitGrams.HasValue && stat.KnownWeightGrams.HasValue
            && stat.KnownWeightGrams.Value > bag.WeightLimitGrams.Value)
            return "overweight";
        if (stat.UnknownItemCount > 0) return "estimate_incomplete";
        return "ok";
    }
}
