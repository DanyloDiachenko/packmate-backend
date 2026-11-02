extern alias TripServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ReadyRoam.E2ETests.Infrastructure;
using TripServiceAlias::TripService.Data;
using TripServiceAlias::TripService.DTOs;
using TripServiceAlias::TripService.Entities;
using TripServiceAlias::TripService.Infrastructure;
using TripServiceAlias::TripService.Services;
using TripProgram = TripServiceAlias::Program;

namespace ReadyRoam.E2ETests;

public class TripServiceFactory : WebApplicationFactory<TripProgram>
{
    private readonly string _dbName = $"TripTestDb_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", JwtTestHelper.TestSecret);
        builder.UseSetting("Jwt:Issuer", JwtTestHelper.TestIssuer);
        builder.UseSetting("Jwt:Audience", JwtTestHelper.TestAudience);

        builder.ConfigureServices(services =>
        {
            var descriptorsToRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<TripDbContext>) ||
                            d.ServiceType == typeof(TripDbContext) ||
                            d.ServiceType == typeof(DbContextOptions) ||
                            (d.ServiceType.IsGenericType &&
                             d.ServiceType.GenericTypeArguments.Length == 1 &&
                             d.ServiceType.GenericTypeArguments[0] == typeof(TripDbContext)) ||
                            d.ServiceType.FullName?.Contains("Npgsql") == true ||
                            d.ImplementationType?.FullName?.Contains("Npgsql") == true)
                .ToList();
            foreach (var d in descriptorsToRemove) services.Remove(d);

            services.AddDbContext<TripDbContext>(options =>
                options.UseInMemoryDatabase(_dbName)
                    .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)));

            services.PostConfigure<Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerOptions>(
                Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme,
                options =>
                {
                    options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
                    {
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                            System.Text.Encoding.UTF8.GetBytes(JwtTestHelper.TestSecret)),
                        ValidateIssuer = true,
                        ValidIssuer = JwtTestHelper.TestIssuer,
                        ValidateAudience = true,
                        ValidAudience = JwtTestHelper.TestAudience,
                        ValidateLifetime = true,
                    };
                });

            var hostedServices = services
                .Where(d => d.ServiceType == typeof(Microsoft.Extensions.Hosting.IHostedService))
                .ToList();
            foreach (var hs in hostedServices) services.Remove(hs);

            var mockArchive = new Mock<ITripArchiveService>();
            mockArchive.Setup(x => x.AutoArchiveExpiredAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            mockArchive.Setup(x => x.AutoArchiveIfExpiredAsync(It.IsAny<Trip>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            services.AddScoped(_ => mockArchive.Object);

            var mockWeather = new Mock<IWeatherServiceClient>();
            services.AddScoped(_ => mockWeather.Object);

            var mockAi = new Mock<IAiServiceClient>();
            services.AddScoped(_ => mockAi.Object);

            var mockItems = new Mock<ITripItemsServiceClient>();
            services.AddScoped(_ => mockItems.Object);

            var mockNotifications = new Mock<INotificationServiceClient>();
            services.AddScoped(_ => mockNotifications.Object);
        });
    }
}

public class TripServiceTests : IClassFixture<TripServiceFactory>
{
    private readonly HttpClient _client;
    private readonly TripServiceFactory _factory;

    public TripServiceTests(TripServiceFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
        _client.Authorize();
    }

    private static Destination TestDestination => new(
        Country: "Japan",
        CountryFlag: "🇯🇵",
        City: "Tokyo",
        BannerImage: null
    );

    private static CreateTripRequest ValidCreateRequest => new(
        Destination: TestDestination,
        DepartDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
        ReturnDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(37)),
        Tags: new List<string> { "vacation", "city" }
    );

    [Fact]
    public async Task GetTrips_EmptyList_Returns200WithZeroItems()
    {
        var client = _factory.CreateClient();
        var userId = Guid.NewGuid();
        client.Authorize(userId: userId);

        var response = await client.GetAsync("/trips");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<PaginatedTripsResponse>();
        result.Should().NotBeNull();
        result!.TotalItems.Should().Be(0);
        result.Trips.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateTrip_ValidRequest_Returns201()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var response = await client.PostAsJsonAsync("/trips", ValidCreateRequest);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var trip = await response.Content.ReadFromJsonAsync<TripResponse>();
        trip.Should().NotBeNull();
        trip!.Destination.City.Should().Be("Tokyo");
        trip.Destination.Country.Should().Be("Japan");
        trip.Tags.Should().Contain("vacation");
        trip.IsArchived.Should().BeFalse();
        trip.TripType.Should().Be("single");
    }

    [Fact]
    public async Task CreateTrip_ReturnBeforeDepart_ReturnsValidationError()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var request = new CreateTripRequest(
            Destination: TestDestination,
            DepartDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            ReturnDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(25)),
            Tags: new List<string>()
        );

        var response = await client.PostAsJsonAsync("/trips", request);

        response.StatusCode.Should().BeOneOf(
            HttpStatusCode.BadRequest,
            HttpStatusCode.UnprocessableEntity
        );
    }

    [Fact]
    public async Task GetTripById_ExistingTrip_ReturnsTrip()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var createResponse = await client.PostAsJsonAsync("/trips", ValidCreateRequest);
        var created = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        var response = await client.GetAsync($"/trips/{created!.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var trip = await response.Content.ReadFromJsonAsync<TripResponse>();
        trip.Should().NotBeNull();
        trip!.Id.Should().Be(created.Id);
        trip.Destination.City.Should().Be("Tokyo");
    }

    [Fact]
    public async Task GetTripById_NonexistentId_Returns404()
    {
        var response = await _client.GetAsync($"/trips/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UpdateTrip_ChangeDestination_Returns200()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var createResponse = await client.PostAsJsonAsync("/trips", ValidCreateRequest);
        var created = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        var updateRequest = new UpdateTripRequest(
            Destination: new Destination("France", "🇫🇷", "Paris", null),
            DepartDate: default,
            ReturnDate: default,
            Tags: null
        );

        var response = await client.PatchAsJsonAsync($"/trips/{created!.Id}", updateRequest);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<TripResponse>();
        updated!.Destination.City.Should().Be("Paris");
        updated.Destination.Country.Should().Be("France");
    }

    [Fact]
    public async Task ArchiveTrip_ValidTrip_SetsIsArchivedTrue()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var createResponse = await client.PostAsJsonAsync("/trips", ValidCreateRequest);
        var created = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        var response = await client.PostAsync($"/trips/{created!.Id}/archive", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var archived = await response.Content.ReadFromJsonAsync<TripResponse>();
        archived!.IsArchived.Should().BeTrue();
    }

    [Fact]
    public async Task UnarchiveTrip_ArchivedTrip_SetsIsArchivedFalse()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var createResponse = await client.PostAsJsonAsync("/trips", ValidCreateRequest);
        var created = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        await client.PostAsync($"/trips/{created!.Id}/archive", null);
        var response = await client.PostAsync($"/trips/{created.Id}/unarchive", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var unarchived = await response.Content.ReadFromJsonAsync<TripResponse>();
        unarchived!.IsArchived.Should().BeFalse();
    }

    [Fact]
    public async Task DeleteTrip_ExistingTrip_Returns204AndSubsequentGet404()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var createResponse = await client.PostAsJsonAsync("/trips", ValidCreateRequest);
        var created = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        var deleteResponse = await client.DeleteAsync($"/trips/{created!.Id}");
        deleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getResponse = await client.GetAsync($"/trips/{created.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetTrips_FilterByIsArchived_ReturnsCorrectSubset()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var trip1Response = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            Destination: TestDestination,
            DepartDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            ReturnDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(15)),
            Tags: new List<string>()
        ));
        var trip1 = await trip1Response.Content.ReadFromJsonAsync<TripResponse>();

        var trip2Response = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            Destination: new Destination("Italy", "🇮🇹", "Rome", null),
            DepartDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(50)),
            ReturnDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(55)),
            Tags: new List<string>()
        ));
        var trip2 = await trip2Response.Content.ReadFromJsonAsync<TripResponse>();

        await client.PostAsync($"/trips/{trip1!.Id}/archive", null);

        var activeResponse = await client.GetAsync("/trips?isArchived=false");
        activeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var activeResult = await activeResponse.Content.ReadFromJsonAsync<PaginatedTripsResponse>();
        activeResult!.Trips.Should().OnlyContain(t => !t.IsArchived);
        activeResult.Trips.Should().Contain(t => t.Id == trip2!.Id);

        var archivedResponse = await client.GetAsync("/trips?isArchived=true");
        var archivedResult = await archivedResponse.Content.ReadFromJsonAsync<PaginatedTripsResponse>();
        archivedResult!.Trips.Should().OnlyContain(t => t.IsArchived);
        archivedResult.Trips.Should().Contain(t => t.Id == trip1.Id);
    }

    [Fact]
    public async Task GetTrips_Unauthorized_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/trips");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task CreateTrip_WithName_PreservesName()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var request = new CreateTripRequest(
            Destination: TestDestination,
            DepartDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(60)),
            ReturnDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(67)),
            Tags: new List<string>(),
            Name: "Summer Vacation"
        );

        var response = await client.PostAsJsonAsync("/trips", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var trip = await response.Content.ReadFromJsonAsync<TripResponse>();
        trip!.Name.Should().Be("Summer Vacation");
    }

    [Fact]
    public async Task CreateTrip_OverlappingDates_Returns400()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var depart = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(80));
        var ret = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(87));

        var request1 = new CreateTripRequest(
            Destination: TestDestination,
            DepartDate: depart,
            ReturnDate: ret,
            Tags: new List<string>()
        );

        var first = await client.PostAsJsonAsync("/trips", request1);
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var request2 = new CreateTripRequest(
            Destination: new Destination("Spain", "🇪🇸", "Madrid", null),
            DepartDate: depart.AddDays(2),
            ReturnDate: ret.AddDays(2),
            Tags: new List<string>()
        );

        var response = await client.PostAsJsonAsync("/trips", request2);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateTrip_ArchivedTrip_Returns400()
    {
        var client = _factory.CreateClient();
        client.Authorize(userId: Guid.NewGuid());

        var createResponse = await client.PostAsJsonAsync("/trips", new CreateTripRequest(
            Destination: TestDestination,
            DepartDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(90)),
            ReturnDate: DateOnly.FromDateTime(DateTime.UtcNow.AddDays(95)),
            Tags: new List<string>()
        ));
        var created = await createResponse.Content.ReadFromJsonAsync<TripResponse>();

        await client.PostAsync($"/trips/{created!.Id}/archive", null);

        var updateRequest = new UpdateTripRequest(
            Destination: new Destination("Germany", "🇩🇪", "Berlin", null),
            DepartDate: default,
            ReturnDate: default,
            Tags: null
        );

        var response = await client.PatchAsJsonAsync($"/trips/{created.Id}", updateRequest);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
