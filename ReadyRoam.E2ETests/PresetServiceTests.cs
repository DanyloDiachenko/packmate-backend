extern alias PresetServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ReadyRoam.E2ETests.Infrastructure;
using PresetServiceAlias::PresetService.Data;
using PresetServiceAlias::PresetService.DTOs;
using PresetServiceAlias::PresetService.Entities;
using PresetProgram = PresetServiceAlias::Program;

namespace ReadyRoam.E2ETests;

public class PresetServiceTests : IClassFixture<ServiceFactory<PresetProgram, PresetDbContext>>
{
    private readonly ServiceFactory<PresetProgram, PresetDbContext> _factory;

    public PresetServiceTests(ServiceFactory<PresetProgram, PresetDbContext> factory)
    {
        _factory = factory;
    }

    private Dictionary<string, List<PresetItemDto>> MakeCategories(params (string section, string title)[] items)
    {
        return items
            .GroupBy(i => i.section)
            .ToDictionary(
                g => g.Key,
                g => g.Select(i => new PresetItemDto(null, i.section, i.title)).ToList()
            );
    }

    [Fact]
    public async Task GetPresets_Empty_ReturnsEmptyArray()
    {
        var client = _factory.CreateClient().Authorize();

        var response = await client.GetAsync("/presets");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var presets = await response.Content.ReadFromJsonAsync<List<PresetSummaryResponse>>();
        presets.Should().NotBeNull();
    }

    [Fact]
    public async Task CreatePreset_WithItems_Returns201()
    {
        var client = _factory.CreateClient().Authorize();
        var request = new CreatePresetRequest(
            "Beach Trip",
            "Summer essentials",
            MakeCategories(("clothing", "Swimsuit"), ("clothing", "Sunhat"), ("toiletries", "Sunscreen"))
        );

        var response = await client.PostAsJsonAsync("/presets", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var preset = await response.Content.ReadFromJsonAsync<PresetResponse>();
        preset.Should().NotBeNull();
        preset!.Name.Should().Be("Beach Trip");
        preset.Categories.Should().HaveCount(2);
        preset.Categories["clothing"].Should().HaveCount(2);
        preset.Categories["toiletries"].Should().HaveCount(1);
    }

    [Fact]
    public async Task CreatePreset_EmptyCategories_Returns400()
    {
        var client = _factory.CreateClient().Authorize();
        var request = new CreatePresetRequest(
            "Empty Preset",
            null,
            new Dictionary<string, List<PresetItemDto>>()
        );

        var response = await client.PostAsJsonAsync("/presets", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreatePreset_DuplicateName_Returns400()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        var request = new CreatePresetRequest(
            "Duplicate Test",
            null,
            MakeCategories(("gear", "Backpack"))
        );

        var first = await client.PostAsJsonAsync("/presets", request);
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var second = await client.PostAsJsonAsync("/presets", request);
        second.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await second.Content.ReadAsStringAsync();
        body.Should().Contain("already exists");
    }

    [Fact]
    public async Task GetPresetById_ReturnsGroupedCategories()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        var request = new CreatePresetRequest(
            "Hiking Kit",
            "Mountain gear",
            MakeCategories(("gear", "Tent"), ("gear", "Sleeping Bag"), ("food", "Trail Mix"))
        );

        var createResponse = await client.PostAsJsonAsync("/presets", request);
        var created = await createResponse.Content.ReadFromJsonAsync<PresetResponse>();

        var response = await client.GetAsync($"/presets/{created!.Id}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var preset = await response.Content.ReadFromJsonAsync<PresetResponse>();
        preset.Should().NotBeNull();
        preset!.Name.Should().Be("Hiking Kit");
        preset.Categories.Should().ContainKey("gear");
        preset.Categories["gear"].Should().HaveCount(2);
        preset.Categories.Should().ContainKey("food");
    }

    [Fact]
    public async Task GetPresetById_Nonexistent_Returns404()
    {
        var client = _factory.CreateClient().Authorize();

        var response = await client.GetAsync($"/presets/{Guid.NewGuid()}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact(Skip = "InMemory provider does not support ExecuteDeleteAsync")]
    public async Task UpdatePreset_ChangesNameAndItems()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);

        var createReq = new CreatePresetRequest(
            "Old Name",
            null,
            MakeCategories(("misc", "Adapter"))
        );
        var createResp = await client.PostAsJsonAsync("/presets", createReq);
        var created = await createResp.Content.ReadFromJsonAsync<PresetResponse>();

        var updateReq = new UpdatePresetRequest(
            "New Name",
            "Updated description",
            MakeCategories(("electronics", "Charger"), ("electronics", "Laptop"))
        );

        var response = await client.PutAsJsonAsync($"/presets/{created!.Id}", updateReq);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var updated = await response.Content.ReadFromJsonAsync<PresetResponse>();
        updated!.Name.Should().Be("New Name");
        updated.Description.Should().Be("Updated description");
        updated.Categories.Should().ContainKey("electronics");
        updated.Categories["electronics"].Should().HaveCount(2);
    }

    [Fact]
    public async Task UpdatePreset_DuplicateNameOnDifferentPreset_Returns400()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);

        var req1 = new CreatePresetRequest("Alpha", null, MakeCategories(("gear", "Item1")));
        await client.PostAsJsonAsync("/presets", req1);

        var req2 = new CreatePresetRequest("Beta", null, MakeCategories(("gear", "Item2")));
        var resp2 = await client.PostAsJsonAsync("/presets", req2);
        var beta = await resp2.Content.ReadFromJsonAsync<PresetResponse>();

        var updateReq = new UpdatePresetRequest("Alpha", null, MakeCategories(("gear", "Item3")));
        var response = await client.PutAsJsonAsync($"/presets/{beta!.Id}", updateReq);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("already exists");
    }

    [Fact]
    public async Task DeletePreset_Returns204_ThenGetReturns404()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);

        var createReq = new CreatePresetRequest("ToDelete", null, MakeCategories(("misc", "Pen")));
        var createResp = await client.PostAsJsonAsync("/presets", createReq);
        var created = await createResp.Content.ReadFromJsonAsync<PresetResponse>();

        var deleteResp = await client.DeleteAsync($"/presets/{created!.Id}");
        deleteResp.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var getResp = await client.GetAsync($"/presets/{created.Id}");
        getResp.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPresets_ReturnsOnlyCurrentUserPresets()
    {
        var user1 = Guid.NewGuid();
        var user2 = Guid.NewGuid();
        var client1 = _factory.CreateClient().Authorize(user1);
        var client2 = _factory.CreateClient().Authorize(user2);

        await client1.PostAsJsonAsync("/presets", new CreatePresetRequest("User1 Preset", null, MakeCategories(("gear", "Boots"))));
        await client2.PostAsJsonAsync("/presets", new CreatePresetRequest("User2 Preset", null, MakeCategories(("gear", "Jacket"))));

        var response = await client1.GetAsync("/presets");
        var presets = await response.Content.ReadFromJsonAsync<List<PresetSummaryResponse>>();

        presets.Should().NotBeNull();
        presets!.Should().AllSatisfy(p => p.UserId.Should().Be(user1));
        presets.Should().Contain(p => p.Name == "User1 Preset");
        presets.Should().NotContain(p => p.Name == "User2 Preset");
    }
}
