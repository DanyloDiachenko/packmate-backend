extern alias NotificationServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NotificationServiceAlias::NotificationService.Data;
using NotificationServiceAlias::NotificationService.DTOs;
using NotificationServiceAlias::NotificationService.Entities;
using NotificationServiceAlias::NotificationService.Services;
using ReadyRoam.E2ETests.Infrastructure;
using NotificationProgram = NotificationServiceAlias::Program;

namespace ReadyRoam.E2ETests;

public class NotificationServiceFactory : WebApplicationFactory<NotificationProgram>
{
    private readonly string _dbName = $"TestDb_{Guid.NewGuid():N}";
    public Mock<IPushNotificationService> PushServiceMock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", JwtTestHelper.TestSecret);
        builder.UseSetting("Jwt:Issuer", JwtTestHelper.TestIssuer);
        builder.UseSetting("Jwt:Audience", JwtTestHelper.TestAudience);

        builder.ConfigureServices(services =>
        {
            var descriptorsToRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<NotificationDbContext>) ||
                            d.ServiceType == typeof(NotificationDbContext) ||
                            d.ServiceType == typeof(DbContextOptions) ||
                            (d.ServiceType.IsGenericType &&
                             d.ServiceType.GenericTypeArguments.Length == 1 &&
                             d.ServiceType.GenericTypeArguments[0] == typeof(NotificationDbContext)) ||
                            d.ServiceType.FullName?.Contains("Npgsql") == true ||
                            d.ImplementationType?.FullName?.Contains("Npgsql") == true)
                .ToList();
            foreach (var d in descriptorsToRemove) services.Remove(d);

            services.AddDbContext<NotificationDbContext>(options =>
                options.UseInMemoryDatabase(_dbName)
                    .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)));

            var pushDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(IPushNotificationService));
            if (pushDescriptor != null)
                services.Remove(pushDescriptor);
            services.AddScoped<IPushNotificationService>(_ => PushServiceMock.Object);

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
            foreach (var hs in hostedServices)
                services.Remove(hs);
        });
    }

    public NotificationDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<NotificationDbContext>();
    }
}

public class NotificationServiceTests : IClassFixture<NotificationServiceFactory>
{
    private readonly NotificationServiceFactory _factory;

    public NotificationServiceTests(NotificationServiceFactory factory)
    {
        _factory = factory;
    }

    private CreateNotificationRequestDto MakeRequest(Guid userId, string title = "Test", string body = "Body", bool sendPush = true)
    {
        return new CreateNotificationRequestDto(userId, null, "general", title, body, null, null, null, sendPush);
    }

    [Fact]
    public async Task GetNotifications_Empty_Returns200WithEmptyItems()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);

        var response = await client.GetAsync("/notifications");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<UserNotificationsListResponseDto>();
        result.Should().NotBeNull();
        result!.Items.Should().BeEmpty();
        result.UnreadCount.Should().Be(0);
    }

    [Fact]
    public async Task CreateNotification_Returns201()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        var request = MakeRequest(userId, "Weather Alert", "Rain expected tomorrow");

        var response = await client.PostAsJsonAsync("/notifications", request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var item = await response.Content.ReadFromJsonAsync<UserNotificationItemDto>();
        item.Should().NotBeNull();
        item!.Title.Should().Be("Weather Alert");
        item.Body.Should().Be("Rain expected tomorrow");
        item.IsRead.Should().BeFalse();
    }

    [Fact]
    public async Task CreateNotification_EmptyUserIdNoAuth_Returns400()
    {
        var client = _factory.CreateClient();
        var request = new CreateNotificationRequestDto(Guid.Empty, null, null, "Title", "Body", null, null, null, false);

        var response = await client.PostAsJsonAsync("/notifications", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetNotifications_ReturnsCreatedNotification()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "Pack Reminder", "Don't forget your charger"));

        var response = await client.GetAsync("/notifications");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<UserNotificationsListResponseDto>();
        result!.Items.Should().Contain(i => i.Title == "Pack Reminder");
        result.UnreadCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetNotifications_WithLimit_ReturnsPaginatedResults()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "Notif 1", "Body 1"));
        await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "Notif 2", "Body 2"));
        await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "Notif 3", "Body 3"));

        var response = await client.GetAsync("/notifications?limit=1");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<UserNotificationsListResponseDto>();
        result!.Items.Should().HaveCount(1);
    }

    [Fact]
    public async Task MarkNotificationAsRead_ReturnsOk()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        var createResp = await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "Read Me", "Please"));
        var created = await createResp.Content.ReadFromJsonAsync<UserNotificationItemDto>();

        var response = await client.PatchAsync($"/notifications/{created!.Id}/read", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var item = await response.Content.ReadFromJsonAsync<UserNotificationItemDto>();
        item!.IsRead.Should().BeTrue();
    }

    [Fact]
    public async Task MarkNotificationAsRead_Nonexistent_Returns404()
    {
        var client = _factory.CreateClient().Authorize();

        var response = await client.PatchAsync($"/notifications/{Guid.NewGuid()}/read", null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact(Skip = "InMemory provider does not support ExecuteUpdateAsync")]
    public async Task MarkAllAsRead_ReturnsMarkedCount()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "N1", "B1"));
        await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "N2", "B2"));

        var response = await client.PostAsync("/notifications/read-all", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<MarkAllReadResponseDto>();
        result!.MarkedCount.Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact]
    public async Task GetNotifications_UnreadCountDecreasesAfterMarkRead()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        var createResp = await client.PostAsJsonAsync("/notifications", MakeRequest(userId, "Unread Check", "Body"));
        var created = await createResp.Content.ReadFromJsonAsync<UserNotificationItemDto>();

        var before = await client.GetAsync("/notifications");
        var beforeResult = await before.Content.ReadFromJsonAsync<UserNotificationsListResponseDto>();
        var unreadBefore = beforeResult!.UnreadCount;

        await client.PatchAsync($"/notifications/{created!.Id}/read", null);

        var after = await client.GetAsync("/notifications");
        var afterResult = await after.Content.ReadFromJsonAsync<UserNotificationsListResponseDto>();
        afterResult!.UnreadCount.Should().BeLessThan(unreadBefore);
    }

    [Fact]
    public async Task CreateNotification_SendPushFalse_DoesNotCallPushService()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClient().Authorize(userId);
        _factory.PushServiceMock.Invocations.Clear();

        var request = MakeRequest(userId, "Silent", "No push", sendPush: false);
        await client.PostAsJsonAsync("/notifications", request);

        _factory.PushServiceMock.Verify(
            s => s.SendPushNotificationAsync(
                It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
