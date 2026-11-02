extern alias TripItemsServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ReadyRoam.E2ETests.Infrastructure;
using TripItemsServiceAlias::TripItemsService.Data;
using TripItemsServiceAlias::TripItemsService.DTOs;

namespace ReadyRoam.E2ETests;

public class TripItemsServiceTests : IClassFixture<TripItemsServiceTests.TripItemsFactory>
{
    private readonly TripItemsFactory _factory;

    public TripItemsServiceTests(TripItemsFactory factory) => _factory = factory;

    private HttpClient CreateAuthorizedClient() => _factory.CreateClient().Authorize();

    [Fact]
    public async Task GetTripItems_EmptyTrip_ReturnsEmptyList()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();

        var response = await client.GetAsync($"/trip-items/{tripId}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var groups = await response.Content.ReadFromJsonAsync<List<TripSectionGroupResponse>>();
        groups.Should().NotBeNull().And.BeEmpty();
    }

    [Fact]
    public async Task CreateTripItem_ValidRequest_Returns201()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();
        var request = new CreateTripItemRequest("Clothing", "T-Shirt", Quantity: 2, Tag: "essential");

        var response = await client.PostAsJsonAsync($"/trip-items/{tripId}", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var item = await response.Content.ReadFromJsonAsync<TripItemResponse>();
        item.Should().NotBeNull();
        item!.Title.Should().Be("T-Shirt");
        item.Quantity.Should().Be(2);
        item.Section.Should().Be("clothing");
        item.TripId.Should().Be(tripId);
        item.IsTaken.Should().BeFalse();
    }

    [Fact]
    public async Task CreateTripItem_DuplicateTitle_Returns400()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();
        var request = new CreateTripItemRequest("Clothing", "Jacket");

        var first = await client.PostAsJsonAsync($"/trip-items/{tripId}", request);
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await client.PostAsJsonAsync($"/trip-items/{tripId}", request);
        second.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BulkCreate_ValidItems_ReturnsAll()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();
        var request = new BulkCreateTripItemsRequest(new List<CreateTripItemRequest>
        {
            new("Toiletries", "Toothbrush"),
            new("Toiletries", "Shampoo"),
            new("Electronics", "Charger", Quantity: 2)
        });

        var response = await client.PostAsJsonAsync($"/trip-items/{tripId}/bulk", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var items = await response.Content.ReadFromJsonAsync<List<TripItemResponse>>();
        items.Should().HaveCount(3);
        items!.Select(i => i.Title).Should().Contain("Toothbrush").And.Contain("Shampoo").And.Contain("Charger");
    }

    [Fact]
    public async Task BulkCreate_EmptyList_Returns400()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();
        var request = new BulkCreateTripItemsRequest(new List<CreateTripItemRequest>());

        var response = await client.PostAsJsonAsync($"/trip-items/{tripId}/bulk", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UpdateTripItem_TitleAndQuantity_Works()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();

        var createResp = await client.PostAsJsonAsync($"/trip-items/{tripId}",
            new CreateTripItemRequest("Clothing", "Socks", Quantity: 2));
        var created = await createResp.Content.ReadFromJsonAsync<TripItemResponse>();

        var updateResp = await client.PatchAsJsonAsync($"/trip-items/{created!.Id}",
            new UpdateTripItemRequest(null, "Warm Socks", 5, null, null));

        updateResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await updateResp.Content.ReadFromJsonAsync<TripItemResponse>();
        updated!.Title.Should().Be("Warm Socks");
        updated.Quantity.Should().Be(5);
    }

    [Fact]
    public async Task UpdateTripItem_MarkAsTaken_Works()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();

        var createResp = await client.PostAsJsonAsync($"/trip-items/{tripId}",
            new CreateTripItemRequest("Documents", "Passport"));
        var created = await createResp.Content.ReadFromJsonAsync<TripItemResponse>();
        created!.IsTaken.Should().BeFalse();

        var patchResp = await client.PatchAsJsonAsync($"/trip-items/{created.Id}",
            new UpdateTripItemRequest(null, null, null, true, null));

        patchResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var patched = await patchResp.Content.ReadFromJsonAsync<TripItemResponse>();
        patched!.IsTaken.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteTripItem_ExistingItem_ReturnsNoContentAndRemovesIt()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();

        var createResp = await client.PostAsJsonAsync($"/trip-items/{tripId}",
            new CreateTripItemRequest("Misc", "Umbrella"));
        var created = await createResp.Content.ReadFromJsonAsync<TripItemResponse>();

        var deleteResp = await client.DeleteAsync($"/trip-items/{created!.Id}");
        deleteResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getResp = await client.GetFromJsonAsync<List<TripSectionGroupResponse>>($"/trip-items/{tripId}");
        getResp.Should().NotBeNull();
        getResp!.SelectMany(g => g.Items).Should().NotContain(i => i.Id == created.Id);
    }

    [Fact]
    public async Task DeleteTripItem_NonExistent_Returns404()
    {
        var client = CreateAuthorizedClient();

        var response = await client.DeleteAsync($"/trip-items/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SyncTripItems_AddRemoveUpdate_Atomically()
    {
        var client = CreateAuthorizedClient();
        var tripId = Guid.NewGuid();

        var bulk = new BulkCreateTripItemsRequest(new List<CreateTripItemRequest>
        {
            new("Clothing", "Hat"),
            new("Clothing", "Belt")
        });
        var bulkResp = await client.PostAsJsonAsync($"/trip-items/{tripId}/bulk", bulk);
        var seeded = await bulkResp.Content.ReadFromJsonAsync<List<TripItemResponse>>();
        var hatId = seeded!.First(i => i.Title == "Hat").Id;
        var beltId = seeded.First(i => i.Title == "Belt").Id;

        var sync = new SyncTripItemsRequest(
            ItemsToAdd: new List<CreateTripItemRequest> { new("Electronics", "Power Bank") },
            ItemIdsToRemove: new List<Guid> { beltId },
            ItemsToUpdate: new List<SyncUpdateItemRequest> { new(hatId, Title: "Sun Hat", Quantity: 2) }
        );

        var syncResp = await client.PostAsJsonAsync($"/trip-items/{tripId}/sync", sync);

        syncResp.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await syncResp.Content.ReadFromJsonAsync<List<TripItemResponse>>();
        result.Should().NotBeNull();
        result!.Should().NotContain(i => i.Id == beltId);
        result.Should().Contain(i => i.Title == "Sun Hat" && i.Quantity == 2);
        result.Should().Contain(i => i.Title == "Power Bank");
    }

    [Fact]
    public async Task CreateTripItem_Unauthenticated_Returns401()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync($"/trip-items/{Guid.NewGuid()}",
            new CreateTripItemRequest("Clothing", "Scarf"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    public class TripItemsFactory : ServiceFactory<TripItemsServiceAlias::Program, TripItemsDbContext>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Jwt:Key", JwtTestHelper.TestSecret);
            builder.UseSetting("Jwt:Issuer", JwtTestHelper.TestIssuer);
            builder.UseSetting("Jwt:Audience", JwtTestHelper.TestAudience);
            builder.UseSetting("Services:TripService", "http://fake-trip-service");

            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.AddHttpClient("TripService", client =>
                        client.BaseAddress = new Uri("http://fake-trip-service"))
                    .ConfigurePrimaryHttpMessageHandler(() => new FakeTripServiceHandler());
            });
        }
    }

    private class FakeTripServiceHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { id = Guid.NewGuid(), isArchived = false })
            };
            return Task.FromResult(response);
        }
    }
}
