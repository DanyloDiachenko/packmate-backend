extern alias AIServiceAlias;

using System.Net;
using System.Net.Http.Json;
using AIServiceAlias::AIService.Data;
using AIServiceAlias::AIService.DTOs;
using AIServiceAlias::AIService.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ReadyRoam.E2ETests.Infrastructure;

namespace ReadyRoam.E2ETests;

public class AIServiceTests : IClassFixture<AIServiceTests.AIServiceFactory>
{
    private readonly AIServiceFactory _factory;

    public AIServiceTests(AIServiceFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateAuthedClient() => _factory.CreateClient().Authorize();
    private HttpClient CreateAnonymousClient() => _factory.CreateClient();

    [Fact]
    public async Task Quota_Authenticated_ReturnsQuotaInfo()
    {
        var client = CreateAuthedClient();

        var response = await client.GetAsync("/ai/quota");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<QuotaInfoResponse>();
        result.Should().NotBeNull();
        result!.Tier.Should().Be("free");
        result.MonthlyCredits.Should().BeGreaterThan(0);
        result.FeatureCosts.Should().ContainKey("recommendations");
    }

    [Fact]
    public async Task Quota_NoAuthNoDeviceToken_Returns400()
    {
        var client = CreateAnonymousClient();

        var response = await client.GetAsync("/ai/quota");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Recommendations_ValidRequest_Returns200()
    {
        var client = CreateAuthedClient();

        var request = new GenerateRecommendationsRequest(
            City: "Tokyo",
            Country: "Japan",
            TripDays: 7,
            TripType: "leisure",
            WeatherSummary: "Warm and humid",
            CurrentSeason: "Summer",
            ExistingItems: new List<string> { "Passport" }
        );

        var response = await client.PostAsJsonAsync("/ai/recommendations", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<AIRecommendationResponse>();
        result.Should().NotBeNull();
        result!.Recommendations.Should().NotBeNull();
    }

    [Fact]
    public async Task Recommendations_MissingCity_ReturnsValidationError()
    {
        var client = CreateAuthedClient();

        var request = new GenerateRecommendationsRequest(
            City: "",
            Country: "Japan",
            TripDays: 7,
            TripType: "leisure",
            WeatherSummary: null,
            CurrentSeason: null,
            ExistingItems: null
        );

        var response = await client.PostAsJsonAsync("/ai/recommendations", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Recommendations_QuotaExceeded_Returns429()
    {
        var factory = new AIServiceFactory(quotaAllowed: false);
        await using var _ = factory;
        var client = factory.CreateClient().Authorize();

        var request = new GenerateRecommendationsRequest(
            City: "Paris",
            Country: "France",
            TripDays: 5,
            TripType: "business",
            WeatherSummary: null,
            CurrentSeason: null,
            ExistingItems: null
        );

        var response = await client.PostAsJsonAsync("/ai/recommendations", request);

        response.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task TripGenerator_ValidRequest_Returns200()
    {
        var client = CreateAuthedClient();

        var request = new TripGeneratorRequest(
            Message: "Plan a 5-day trip to Barcelona in March"
        );

        var response = await client.PostAsJsonAsync("/ai/trip-generator", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<TripGeneratorResponse>();
        result.Should().NotBeNull();
        result!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task TripGenerator_EmptyMessage_ReturnsValidationError()
    {
        var client = CreateAuthedClient();

        var request = new TripGeneratorRequest(Message: "");

        var response = await client.PostAsJsonAsync("/ai/trip-generator", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task PackingCopilot_ValidRequest_Returns200()
    {
        var client = CreateAuthedClient();

        var request = new AIPackingCopilotRequest(
            TripId: Guid.NewGuid(),
            Prompt: "What else should I pack for a beach vacation?",
            Destination: "Bali, Indonesia",
            DateRange: "Dec 1 - Dec 10",
            NightsCount: 9,
            ExistingItems: new List<CopilotExistingItemDto>
            {
                new(Guid.NewGuid(), "Sunscreen", "Essentials", 1, false, null),
                new(Guid.NewGuid(), "Swimsuit", "Clothing", 2, true, null)
            }
        );

        var response = await client.PostAsJsonAsync("/ai/packing-copilot", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<AIPackingCopilotResponse>();
        result.Should().NotBeNull();
        result!.Success.Should().BeTrue();
    }

    [Fact]
    public async Task WeatherRepack_ValidRequest_Returns200()
    {
        var client = CreateAuthedClient();

        var request = new WeatherRepackRequestDto(
            Destination: "London, UK",
            Dates: "Nov 15 - Nov 20",
            ForecastDelta: new List<WeatherRepackForecastDeltaDto>
            {
                new("Nov 15", 80, 5, 10, 2, 25, "Rainy", "Temperature dropped 5C, rain expected")
            },
            ExistingTripItems: new List<string> { "T-shirt", "Shorts" }
        );

        var response = await client.PostAsJsonAsync("/ai/weather-repack", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<WeatherRepackResponseDto>();
        result.Should().NotBeNull();
        result!.Highlights.Should().NotBeNull();
    }

    [Fact]
    public async Task Recommendations_AIServiceThrows_Returns502()
    {
        var factory = new AIServiceFactory(aiServiceThrows: true);
        await using var _ = factory;
        var client = factory.CreateClient().Authorize();

        var request = new GenerateRecommendationsRequest(
            City: "Berlin",
            Country: "Germany",
            TripDays: 3,
            TripType: "adventure",
            WeatherSummary: null,
            CurrentSeason: null,
            ExistingItems: null
        );

        var response = await client.PostAsJsonAsync("/ai/recommendations", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    public class AIServiceFactory : ServiceFactory<AIServiceAlias::AIService.AIServiceMarker, AiDbContext>
    {
        private readonly bool _quotaAllowed;
        private readonly bool _aiServiceThrows;

        public AIServiceFactory() : this(true, false) { }

        internal AIServiceFactory(bool quotaAllowed = true, bool aiServiceThrows = false)
        {
            _quotaAllowed = quotaAllowed;
            _aiServiceThrows = aiServiceThrows;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureAppConfiguration((_, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["AiSettings:ApiKey"] = "test-key",
                    ["AiSettings:Model"] = "gemini-2.0-flash",
                    ["AiSettings:HeavyModel"] = "gemini-2.5-flash",
                    ["AiSettings:BaseUrl"] = "https://generativelanguage.googleapis.com/v1beta",
                    ["AiSettings:MaxRecommendations"] = "5",
                    ["QuotaSettings:DeviceSecret"] = "test-device-secret-key-for-hmac",
                });
            });

            builder.ConfigureServices(services =>
            {
                var aiDesc = services.SingleOrDefault(d => d.ServiceType == typeof(IAIService));
                if (aiDesc != null) services.Remove(aiDesc);

                var mockAI = new Mock<IAIService>();

                if (_aiServiceThrows)
                {
                    mockAI.Setup(x => x.GenerateRecommendationsAsync(It.IsAny<GenerateRecommendationsRequest>(), It.IsAny<CancellationToken>()))
                        .ThrowsAsync(new HttpRequestException("Gemini API unavailable"));
                    mockAI.Setup(x => x.GenerateTripAsync(It.IsAny<TripGeneratorRequest>(), It.IsAny<List<ExistingTripDateDto>?>(), It.IsAny<CancellationToken>()))
                        .ThrowsAsync(new HttpRequestException("Gemini API unavailable"));
                    mockAI.Setup(x => x.GeneratePackingCopilotDiffAsync(It.IsAny<AIPackingCopilotRequest>(), It.IsAny<CancellationToken>()))
                        .ThrowsAsync(new HttpRequestException("Gemini API unavailable"));
                    mockAI.Setup(x => x.GenerateWeatherRepackDiffAsync(It.IsAny<WeatherRepackRequestDto>(), It.IsAny<CancellationToken>()))
                        .ThrowsAsync(new HttpRequestException("Gemini API unavailable"));
                }
                else
                {
                    mockAI.Setup(x => x.GenerateRecommendationsAsync(It.IsAny<GenerateRecommendationsRequest>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new AIRecommendationResponse(
                            new List<RecommendationItemDto>
                            {
                                new("Clothing", "Rain jacket", 1, "essential", "🧥", "Recommended for weather")
                            },
                            "Pack light and stay dry."
                        ));

                    mockAI.Setup(x => x.GenerateTripAsync(It.IsAny<TripGeneratorRequest>(), It.IsAny<List<ExistingTripDateDto>?>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new TripGeneratorResponse(
                            Success: true,
                            SuccessMessage: "Trip planned!",
                            ErrorMessage: null,
                            MissingFields: null,
                            Skeleton: new TripSkeletonDto(
                                "Barcelona", "Spain", "🇪🇸", null,
                                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
                                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(35)),
                                5, new List<string> { "leisure" },
                                "Mild", "Spring", null
                            ),
                            NextPossibleActions: null
                        ));

                    mockAI.Setup(x => x.GeneratePackingCopilotDiffAsync(It.IsAny<AIPackingCopilotRequest>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new AIPackingCopilotResponse(
                            Success: true,
                            Explanation: "Added beach essentials",
                            Additions: new List<CopilotAdditionDto>
                            {
                                new(Guid.NewGuid(), "Accessories", "Beach towel", 1, null, "Essential for beach")
                            },
                            Removals: new List<CopilotRemovalDto>(),
                            Modifications: new List<CopilotModificationDto>(),
                            NextActions: new List<string> { "Review additions" },
                            ErrorMessage: null
                        ));

                    mockAI.Setup(x => x.GenerateWeatherRepackDiffAsync(It.IsAny<WeatherRepackRequestDto>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new WeatherRepackResponseDto(
                            Highlights: new List<WeatherHighlightDto>
                            {
                                new("⛈️", "#4A90D9", "Rain Expected", "80% chance of rain on Nov 15")
                            },
                            Proposals: new List<WeatherProposalDto>
                            {
                                new(Guid.NewGuid(), "Umbrella", "Accessories", 1, "essential", "Rain protection")
                            },
                            ExistingMatchedNotice: null
                        ));
                }

                services.AddSingleton(mockAI.Object);

                var quotaDesc = services.SingleOrDefault(d => d.ServiceType == typeof(IQuotaService));
                if (quotaDesc != null) services.Remove(quotaDesc);

                var mockQuota = new Mock<IQuotaService>();
                if (_quotaAllowed)
                {
                    mockQuota.Setup(x => x.CheckQuotaAsync(It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new QuotaCheckResult(true));
                }
                else
                {
                    mockQuota.Setup(x => x.CheckQuotaAsync(It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new QuotaCheckResult(false, "Monthly credit limit reached (20 credits). Resets on the 1st of next month."));
                }
                mockQuota.Setup(x => x.RecordUsageAsync(It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
                mockQuota.Setup(x => x.GetQuotaInfoAsync(It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new QuotaInfoResponse(
                        Tier: "free",
                        MonthlyCredits: 20,
                        CreditsUsed: 5,
                        CreditsRemaining: 15,
                        RequestsPerMinute: 3,
                        RequestsPerHour: 20,
                        ResetsAt: new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1),
                        FeatureCosts: new Dictionary<string, int>
                        {
                            ["recommendations"] = 1,
                            ["trip_generator"] = 3,
                            ["packing_copilot"] = 1,
                            ["weather_repack"] = 2
                        }
                    ));
                services.AddSingleton(mockQuota.Object);

                var deviceDesc = services.SingleOrDefault(d => d.ServiceType == typeof(IDeviceTokenService));
                if (deviceDesc != null) services.Remove(deviceDesc);

                var mockDevice = new Mock<IDeviceTokenService>();
                mockDevice.Setup(x => x.ValidateAndExtractDeviceId(It.IsAny<string>()))
                    .Returns((string?)null);
                services.AddSingleton(mockDevice.Object);
            });
        }
    }
}
