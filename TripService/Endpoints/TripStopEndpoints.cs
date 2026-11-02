using ReadyRoam.Common.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TripService.Data;
using TripService.DTOs;
using TripService.Entities;
using TripService.Extensions;
using ReadyRoam.Common.Extensions;

namespace TripService.Endpoints;

public static class TripStopEndpoints
{
    public static RouteGroupBuilder MapTripStopEndpoints(this RouteGroupBuilder group)
    {
        group.WithTags("Trip Stops");

        group.MapPost("/{tripId:guid}/stops", async (
            Guid tripId,
            TripStopRequest request,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips
                .Include(t => t.Stops)
                .FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId, ct);

            if (trip == null)
                return Results.NotFound(new ErrorResponse("Trip not found"));

            if (request.ArrivalDate >= request.DepartureDate)
                return Results.UnprocessableEntity(
                    TripValidationError.For("departureDate", "Departure date must be after arrival date"));

            var position = (trip.Stops?.Count ?? 0);
            var stop = new TripStop
            {
                TripId = tripId,
                Position = position,
                Destination = request.Destination,
                ArrivalDate = request.ArrivalDate,
                DepartureDate = request.DepartureDate,
                Tags = request.Tags ?? new List<string>(),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            db.TripStops.Add(stop);

            var stops = (trip.Stops ?? new List<TripStop>()).Append(stop).ToList();
            SyncTripFromStops(trip, stops);
            trip.TripType = TripTypes.Multi;

            await db.SaveChangesAsync(ct);
            return Results.Created($"/trips/{tripId}/stops/{stop.Id}", stop.ToResponse());
        })
        .WithName("AddTripStop")
        .WithSummary("Add a stop to a multi-destination trip")
        .Produces<TripStopResponse>(StatusCodes.Status201Created)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPatch("/{tripId:guid}/stops/{stopId:guid}", async (
            Guid tripId,
            Guid stopId,
            UpdateTripStopRequest request,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips
                .Include(t => t.Stops)
                .FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId, ct);

            if (trip == null)
                return Results.NotFound(new ErrorResponse("Trip not found"));

            var stop = trip.Stops?.FirstOrDefault(s => s.Id == stopId);
            if (stop == null)
                return Results.NotFound(new ErrorResponse("Stop not found"));

            if (request.Destination != null) stop.Destination = request.Destination;
            if (request.ArrivalDate.HasValue) stop.ArrivalDate = request.ArrivalDate.Value;
            if (request.DepartureDate.HasValue) stop.DepartureDate = request.DepartureDate.Value;
            if (request.Tags != null) stop.Tags = request.Tags;
            stop.UpdatedAt = DateTime.UtcNow;

            if (stop.ArrivalDate >= stop.DepartureDate)
                return Results.UnprocessableEntity(
                    TripValidationError.For("departureDate", "Departure date must be after arrival date"));

            SyncTripFromStops(trip, trip.Stops!.OrderBy(s => s.Position).ToList());
            await db.SaveChangesAsync(ct);
            return Results.Ok(stop.ToResponse());
        })
        .WithName("UpdateTripStop")
        .WithSummary("Update a specific stop in a multi-destination trip")
        .Produces<TripStopResponse>(StatusCodes.Status200OK)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapDelete("/{tripId:guid}/stops/{stopId:guid}", async (
            Guid tripId,
            Guid stopId,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips
                .Include(t => t.Stops)
                .FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId, ct);

            if (trip == null)
                return Results.NotFound(new ErrorResponse("Trip not found"));

            var stop = trip.Stops?.FirstOrDefault(s => s.Id == stopId);
            if (stop == null)
                return Results.NotFound(new ErrorResponse("Stop not found"));

            db.TripStops.Remove(stop);

            var remaining = trip.Stops!.Where(s => s.Id != stopId).OrderBy(s => s.Position).ToList();
            for (var i = 0; i < remaining.Count; i++)
                remaining[i].Position = i;

            if (remaining.Count > 0)
                SyncTripFromStops(trip, remaining);

            if (remaining.Count < 2)
                trip.TripType = TripTypes.Single;

            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        })
        .WithName("DeleteTripStop")
        .WithSummary("Remove a stop from a multi-destination trip")
        .Produces(StatusCodes.Status204NoContent)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        group.MapPut("/{tripId:guid}/stops/reorder", async (
            Guid tripId,
            ReorderStopsRequest request,
            ClaimsPrincipal userClaims,
            TripDbContext db,
            CancellationToken ct
        ) =>
        {
            var userId = userClaims.GetUserId();
            var trip = await db.Trips
                .Include(t => t.Stops)
                .FirstOrDefaultAsync(t => t.Id == tripId && t.UserId == userId, ct);

            if (trip == null)
                return Results.NotFound(new ErrorResponse("Trip not found"));

            var stops = trip.Stops ?? new List<TripStop>();
            if (request.StopIds.Count != stops.Count ||
                !request.StopIds.All(id => stops.Any(s => s.Id == id)))
                return Results.UnprocessableEntity(
                    TripValidationError.For("stopIds", "StopIds must match all existing stop IDs exactly"));

            var reordered = request.StopIds
                .Select((id, idx) =>
                {
                    var s = stops.First(s => s.Id == id);
                    s.Position = idx;
                    s.UpdatedAt = DateTime.UtcNow;
                    return s;
                })
                .ToList();

            SyncTripFromStops(trip, reordered);
            await db.SaveChangesAsync(ct);

            return Results.Ok(reordered.Select(s => s.ToResponse()).ToList());
        })
        .WithName("ReorderTripStops")
        .WithSummary("Reorder stops in a multi-destination trip")
        .Produces<List<TripStopResponse>>(StatusCodes.Status200OK)
        .Produces<ErrorResponse>(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status401Unauthorized);

        return group;
    }

    private static void SyncTripFromStops(Trip trip, List<TripStop> orderedStops)
    {
        if (orderedStops.Count == 0) return;

        var first = orderedStops[0];
        var last = orderedStops[^1];

        trip.Destination = first.Destination;
        trip.DepartDate = first.ArrivalDate;
        trip.ReturnDate = last.DepartureDate;
    }
}
