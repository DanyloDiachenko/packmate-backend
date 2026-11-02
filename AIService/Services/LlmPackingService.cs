using System.Text.Json;
using AIService.Domain;
using AIService.DTOs;
using AIService.Infrastructure;
using AIService.Prompts;
using AIService.Settings;
using Microsoft.Extensions.Options;

namespace AIService.Services;

public interface IAIService
{
    Task<AIRecommendationResponse> GenerateRecommendationsAsync(GenerateRecommendationsRequest request, CancellationToken ct = default);
    Task<TripGeneratorResponse> GenerateTripAsync(TripGeneratorRequest request, List<ExistingTripDateDto>? existingTrips = null, CancellationToken ct = default);
    Task<AIPackingCopilotResponse> GeneratePackingCopilotDiffAsync(AIPackingCopilotRequest request, CancellationToken ct = default);
    Task<WeatherRepackResponseDto> GenerateWeatherRepackDiffAsync(WeatherRepackRequestDto request, CancellationToken ct = default);
}

public class LlmPackingService : IAIService
{
    private readonly GeminiClient _gemini;
    private readonly AiSettings _settings;
    private readonly ILogger<LlmPackingService> _logger;
    private static readonly JsonSerializerOptions CaseInsensitive = new() { PropertyNameCaseInsensitive = true };

    public LlmPackingService(GeminiClient gemini, IOptions<AiSettings> options, ILogger<LlmPackingService> logger)
    {
        _gemini = gemini;
        _settings = options.Value;
        _logger = logger;
    }

    public async Task<AIRecommendationResponse> GenerateRecommendationsAsync(GenerateRecommendationsRequest request, CancellationToken ct = default)
    {
        var existingItemsList = request.ExistingItems is { Count: > 0 }
            ? string.Join(", ", request.ExistingItems)
            : "None";

        var systemPrompt = PromptLoader.Load("RecommendationsSystemPrompt")
            .Replace("{MaxRecommendations}", _settings.MaxRecommendations.ToString())
            .Replace("{ExistingItems}", existingItemsList);

        var userMessage = $"""
        Trip Destination: {request.City}, {request.Country}
        Duration: {request.TripDays} days
        Trip Type: {request.TripType}
        Season: {request.CurrentSeason ?? "Not specified"}
        Weather / Forecast: {request.WeatherSummary ?? "Typical for this season"}
        """;

        var content = await _gemini.GenerateContentAsync(systemPrompt, userMessage, temperature: 0.5, ct: ct);
        if (content is null)
        {
            _logger.LogWarning("Gemini returned empty response for recommendations");
            return new AIRecommendationResponse(new(), "Failed to generate recommendations from AI.");
        }

        return JsonSerializer.Deserialize<AIRecommendationResponse>(content, CaseInsensitive)
               ?? new AIRecommendationResponse(new(), string.Empty);
    }

    public async Task<TripGeneratorResponse> GenerateTripAsync(TripGeneratorRequest request, List<ExistingTripDateDto>? existingTrips = null, CancellationToken ct = default)
    {
        var today = DateTime.UtcNow;
        var currentYear = today.Year;

        var relevantTrips = existingTrips?
            .Where(t => t.Id == null || request.Skeleton?.TripId == null || t.Id != request.Skeleton.TripId)
            .ToList() ?? new();

        var bookedTripsSection = BuildBookedTripsSection(relevantTrips);
        var systemPrompt = request.Skeleton != null
            ? BuildTripUpdatePrompt(request.Skeleton, bookedTripsSection, today)
            : BuildTripCreatePrompt(bookedTripsSection, today, currentYear);

        var content = await _gemini.GenerateContentAsync(systemPrompt, request.Message, temperature: 0.4, model: _settings.HeavyModel, ct: ct);
        if (content is null)
        {
            _logger.LogWarning("Gemini returned empty response for trip generator");
            return new TripGeneratorResponse(false, null, "AI Service was unable to process the request.", null, null, null);
        }

        var result = JsonSerializer.Deserialize<TripGeneratorResponse>(content, CaseInsensitive);
        if (result is null)
            return new TripGeneratorResponse(false, null, "Failed to parse AI Trip Generator output.", null, null, null);

        return ValidateConflicts(result, relevantTrips);
    }

    public async Task<AIPackingCopilotResponse> GeneratePackingCopilotDiffAsync(AIPackingCopilotRequest request, CancellationToken ct = default)
    {
        var existingItems = request.ExistingItems ?? new();
        var itemsJson = JsonSerializer.Serialize(existingItems.Select(i => new
        {
            id = i.Id, title = i.Title, section = i.Section,
            quantity = i.Quantity, isPacked = i.IsPacked, tag = i.Tag
        }), new JsonSerializerOptions { WriteIndented = true });

        var contextLines = new System.Text.StringBuilder();
        if (!string.IsNullOrWhiteSpace(request.Destination)) contextLines.AppendLine($"- Destination: {request.Destination}");
        if (!string.IsNullOrWhiteSpace(request.DateRange)) contextLines.AppendLine($"- Travel Dates: {request.DateRange}");
        if (request.NightsCount.HasValue) contextLines.AppendLine($"- Duration: {request.NightsCount.Value} nights");
        var travelContext = contextLines.Length > 0
            ? contextLines.ToString().TrimEnd()
            : "No specific destination details provided. Apply general travel logic.";

        var packedCount = existingItems.Count(i => i.IsPacked);
        var packedPercent = existingItems.Count > 0 ? (int)Math.Round(packedCount * 100.0 / existingItems.Count) : 0;
        var listIsNearlyReady = packedPercent >= 70;

        var packedNote = listIsNearlyReady
            ? "NOTE: The list is 70%+ packed — PRIORITIZE optimization tips and weight/space savings over new additions. Be conservative with additions."
            : "";

        var systemPrompt = PromptLoader.Load("CopilotSystemPrompt")
            .Replace("{TravelContext}", travelContext)
            .Replace("{ItemsJson}", itemsJson)
            .Replace("{PackedCount}", packedCount.ToString())
            .Replace("{TotalCount}", existingItems.Count.ToString())
            .Replace("{PackedPercent}", packedPercent.ToString())
            .Replace("{PackedNote}", packedNote);

        var content = await _gemini.GenerateContentAsync(systemPrompt, request.Prompt, temperature: 0.4, model: _settings.HeavyModel, ct: ct);
        if (content is null)
            return new AIPackingCopilotResponse(false, null, new(), new(), new(), new(), "AI Service was unable to process the Copilot request.");

        var output = JsonSerializer.Deserialize<GeminiCopilotDiffOutput>(content, CaseInsensitive);
        if (output is null)
            return new AIPackingCopilotResponse(false, null, new(), new(), new(), new(), "Failed to parse AI Copilot output.");

        return CopilotDiffReconciler.Reconcile(existingItems, output, request.Prompt);
    }

    public async Task<WeatherRepackResponseDto> GenerateWeatherRepackDiffAsync(WeatherRepackRequestDto request, CancellationToken ct = default)
    {
        var systemPrompt = PromptLoader.Load("WeatherRepackSystemPrompt");

        var forecastLines = string.Join("\n", request.ForecastDelta.Select(f =>
        {
            var parts = new List<string>();
            if (f.DayTemp.HasValue) parts.Add($"day {f.DayTemp}°C");
            if (f.NightTemp.HasValue) parts.Add($"night {f.NightTemp}°C");
            if (f.RainProbability.HasValue) parts.Add($"rain {f.RainProbability}%");
            if (f.UvIndex.HasValue) parts.Add($"UV {f.UvIndex}");
            if (f.WindSpeed.HasValue) parts.Add($"wind {f.WindSpeed} km/h");
            if (!string.IsNullOrWhiteSpace(f.Condition)) parts.Add(f.Condition);
            var details = parts.Count > 0 ? $" ({string.Join(", ", parts)})" : string.Empty;
            return $"  - {f.Date}: {f.Delta}{details}";
        }));

        var existingItemsList = request.ExistingTripItems.Count > 0
            ? string.Join(", ", request.ExistingTripItems)
            : "None";

        var userMessage = $"""
        Trip destination: {request.Destination}
        Travel dates: {request.Dates}

        Weather forecast changes:
        {forecastLines}

        Traveler's current packing list (do NOT propose any of these as new items):
        {existingItemsList}
        """;

        try
        {
            var content = await _gemini.GenerateContentAsync(
                systemPrompt,
                userMessage,
                temperature: 0.3, ct: ct);

            if (content is not null)
            {
                var output = JsonSerializer.Deserialize<GeminiWeatherRepackOutput>(content, CaseInsensitive);
                if (output is not null)
                    return WeatherRepackReconciler.Reconcile(request, output);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to call Gemini API for Weather Repack");
        }

        return WeatherRepackReconciler.Fallback(request);
    }


    private static string BuildBookedTripsSection(List<ExistingTripDateDto> trips)
    {
        if (trips.Count == 0) return string.Empty;

        var list = string.Join("\n", trips.Select(t =>
            $"- \"{t.Destination}\": {t.DepartDate:yyyy-MM-dd} to {t.ReturnDate:yyyy-MM-dd}"));

        return $"""

            EXISTING BOOKED TRIPS & DATE AVAILABILITY RULES:
            The traveler already has the following trips booked:
            {list}

            AVAILABILITY VALIDATION RULES:
            - You MUST ensure the proposed trip dates do NOT conflict or overlap with any of the traveler's existing booked trips.
            - Overlap definition: A new trip overlaps with an existing trip if (NewDepart < ExistingReturn && NewReturn > ExistingDepart) or if both trips are single-day trips on the exact same date. Adjacent dates are ALLOWED.
            - If the traveler specifies EXACT dates that conflict: set success=false, provide errorMessage explaining the conflict, set missingFields=["DepartDate","ReturnDate"], skeleton=null.
            - If the traveler specifies an APPROXIMATE timeframe, choose concrete dates that avoid all booked trips. If the entire timeframe is blocked, set success=false.
            """;
    }

    private static string BuildTripUpdatePrompt(TripSkeletonDto skeleton, string bookedSection, DateTime today)
    {
        var existingJson = JsonSerializer.Serialize(skeleton, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        return PromptLoader.Load("TripUpdateSystemPrompt")
            .Replace("{Today}", today.ToString("yyyy-MM-dd"))
            .Replace("{ExistingJson}", existingJson)
            .Replace("{BookedTripsSection}", bookedSection);
    }

    private static string BuildTripCreatePrompt(string bookedSection, DateTime today, int currentYear)
    {
        return PromptLoader.Load("TripCreateSystemPrompt")
            .Replace("{Today}", today.ToString("yyyy-MM-dd"))
            .Replace("{CurrentYear}", currentYear.ToString())
            .Replace("{NextYear}", (currentYear + 1).ToString())
            .Replace("{BookedTripsSection}", bookedSection);
    }

    private static TripGeneratorResponse ValidateConflicts(TripGeneratorResponse result, List<ExistingTripDateDto> trips)
    {
        if (!result.Success || result.Skeleton is null || trips.Count == 0) return result;

        var skeleton = result.Skeleton;

        if (skeleton.TripType == "multi" && skeleton.Stops is { Count: > 0 })
        {
            foreach (var stop in skeleton.Stops)
            {
                var conflict = trips.FirstOrDefault(t =>
                    (stop.ArrivalDate < t.ReturnDate && stop.DepartureDate > t.DepartDate) ||
                    (stop.ArrivalDate == stop.DepartureDate && t.DepartDate == t.ReturnDate && stop.ArrivalDate == t.DepartDate));

                if (conflict is null) continue;

                return new TripGeneratorResponse(
                    Success: false,
                    SuccessMessage: null,
                    ErrorMessage: $"Stop in {stop.City}, {stop.Country} ({stop.ArrivalDate:yyyy-MM-dd} to {stop.DepartureDate:yyyy-MM-dd}) conflicts with your existing trip to '{conflict.Destination}' ({conflict.DepartDate:yyyy-MM-dd} to {conflict.ReturnDate:yyyy-MM-dd}).",
                    MissingFields: new() { "DepartDate", "ReturnDate" },
                    Skeleton: null,
                    NextPossibleActions: new() { "Adjust dates for the conflicting stop", "Shorten duration to avoid overlap" }
                );
            }
            return result;
        }

        var singleConflict = trips.FirstOrDefault(t =>
            (skeleton.DepartDate < t.ReturnDate && skeleton.ReturnDate > t.DepartDate) ||
            (skeleton.DepartDate == skeleton.ReturnDate && t.DepartDate == t.ReturnDate && skeleton.DepartDate == t.DepartDate));

        if (singleConflict is null) return result;

        return new TripGeneratorResponse(
            Success: false,
            SuccessMessage: null,
            ErrorMessage: $"The requested dates ({skeleton.DepartDate:yyyy-MM-dd} to {skeleton.ReturnDate:yyyy-MM-dd}) conflict with your existing trip to '{singleConflict.Destination}' ({singleConflict.DepartDate:yyyy-MM-dd} to {singleConflict.ReturnDate:yyyy-MM-dd}). Multiple trips cannot cover the same date range.",
            MissingFields: new() { "DepartDate", "ReturnDate" },
            Skeleton: null,
            NextPossibleActions: new() { "Choose a different date range", "Reschedule conflicting trip", "Adjust duration to avoid date collision" }
        );
    }
}
