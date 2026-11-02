extern alias SubscriptionServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ReadyRoam.E2ETests.Infrastructure;
using SubscriptionServiceAlias::SubscriptionService.Data;
using SubscriptionServiceAlias::SubscriptionService.DTOs;
using SubscriptionServiceAlias::SubscriptionService.Entities;
using SubscriptionServiceAlias::SubscriptionService.Services;
using SubscriptionServiceAlias::SubscriptionService.Settings;
using SubscriptionProgram = SubscriptionServiceAlias::Program;

namespace ReadyRoam.E2ETests;

public class SubscriptionServiceTests : IClassFixture<SubscriptionServiceTests.Factory>
{
    private readonly Factory _factory;

    public SubscriptionServiceTests(Factory factory) => _factory = factory;

    [Fact]
    public async Task Verify_ValidTransaction_ReturnsSubscription()
    {
        var client = _factory.CreateClientWithMock(out var jwsMock);
        client.Authorize();

        jwsMock.Setup(x => x.VerifyAndDecodeTransaction(It.IsAny<string>()))
            .ReturnsAsync(CreateTestPayload());

        var response = await client.PostAsJsonAsync("/subscriptions/apple/verify",
            new VerifyReceiptRequest("valid-signed-tx"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var sub = await response.Content.ReadFromJsonAsync<SubscriptionResponse>();
        sub.Should().NotBeNull();
        sub!.ProductId.Should().Be("com.readyroam.pro.monthly");
        sub.Status.Should().Be(SubscriptionStatus.Active);
        sub.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Verify_InvalidJws_Returns400()
    {
        var client = _factory.CreateClientWithMock(out var jwsMock);
        client.Authorize();

        jwsMock.Setup(x => x.VerifyAndDecodeTransaction(It.IsAny<string>()))
            .ReturnsAsync((AppleTransactionPayload?)null);

        var response = await client.PostAsJsonAsync("/subscriptions/apple/verify",
            new VerifyReceiptRequest("invalid-jws"));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Verify_NoAuth_Returns401()
    {
        var client = _factory.CreateClientWithMock(out _);

        var response = await client.PostAsJsonAsync("/subscriptions/apple/verify",
            new VerifyReceiptRequest("some-tx"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_NoSubscription_ReturnsNullWithEmptyEntitlements()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClientWithMock(out _);
        client.Authorize(userId: userId);

        var response = await client.GetAsync("/subscriptions/me");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = await response.Content.ReadFromJsonAsync<UserSubscriptionInfo>();
        info.Should().NotBeNull();
        info!.Subscription.Should().BeNull();
        info.Entitlements.Should().BeEmpty();
    }

    [Fact]
    public async Task GetMe_AfterVerify_ReturnsActiveSubscription()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClientWithMock(out var jwsMock);
        client.Authorize(userId: userId);

        var payload = CreateTestPayload(originalTxId: $"orig-{userId:N}");
        jwsMock.Setup(x => x.VerifyAndDecodeTransaction(It.IsAny<string>()))
            .ReturnsAsync(payload);

        await client.PostAsJsonAsync("/subscriptions/apple/verify",
            new VerifyReceiptRequest("valid-tx"));

        var response = await client.GetAsync("/subscriptions/me");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var info = await response.Content.ReadFromJsonAsync<UserSubscriptionInfo>();
        info!.Subscription.Should().NotBeNull();
        info.Subscription!.Status.Should().Be(SubscriptionStatus.Active);
    }

    [Fact]
    public async Task Restore_ValidTransactions_RestoresAndReturnsCount()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClientWithMock(out var jwsMock);
        client.Authorize(userId: userId);

        var payload = CreateTestPayload(originalTxId: $"restore-{userId:N}");
        jwsMock.Setup(x => x.VerifyAndDecodeTransaction("valid1"))
            .ReturnsAsync(payload);
        jwsMock.Setup(x => x.VerifyAndDecodeTransaction("invalid1"))
            .ReturnsAsync((AppleTransactionPayload?)null);

        var response = await client.PostAsJsonAsync("/subscriptions/apple/restore",
            new RestoreRequest(["valid1", "invalid1"]));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<RestoreResponse>();
        body!.Restored.Should().Be(1);
        body.Subscription.Should().NotBeNull();
    }

    [Fact]
    public async Task Restore_NoValidTransactions_Returns400()
    {
        var client = _factory.CreateClientWithMock(out var jwsMock);
        client.Authorize();

        jwsMock.Setup(x => x.VerifyAndDecodeTransaction(It.IsAny<string>()))
            .ReturnsAsync((AppleTransactionPayload?)null);

        var response = await client.PostAsJsonAsync("/subscriptions/apple/restore",
            new RestoreRequest(["bad1", "bad2"]));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task GetEntitlements_NewUser_ReturnsNotPro()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClientWithMock(out _);
        client.Authorize(userId: userId);

        var response = await client.GetAsync("/subscriptions/entitlements");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<EntitlementsBody>();
        body!.IsPro.Should().BeFalse();
        body.Entitlements.Should().BeEmpty();
    }

    [Fact]
    public async Task GetEntitlements_AfterVerify_ReturnsIsPro()
    {
        var userId = Guid.NewGuid();
        var client = _factory.CreateClientWithMock(out var jwsMock);
        client.Authorize(userId: userId);

        var payload = CreateTestPayload(originalTxId: $"ent-{userId:N}");
        jwsMock.Setup(x => x.VerifyAndDecodeTransaction(It.IsAny<string>()))
            .ReturnsAsync(payload);

        await client.PostAsJsonAsync("/subscriptions/apple/verify",
            new VerifyReceiptRequest("valid-tx"));

        var response = await client.GetAsync("/subscriptions/entitlements");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<EntitlementsBody>();
        body!.IsPro.Should().BeTrue();
    }

    [Fact]
    public async Task Webhook_AppStoreNotification_Returns200()
    {
        var client = _factory.CreateClientWithMock(out var jwsMock);

        var notificationPayload = new AppleNotificationV2Payload
        {
            NotificationType = "DID_RENEW",
            NotificationUUID = Guid.NewGuid().ToString(),
            Data = new AppleNotificationData
            {
                SignedTransactionInfo = "signed-tx",
                Environment = "Sandbox",
                BundleId = "com.readyroam.app",
            }
        };

        jwsMock.Setup(x => x.VerifyAndDecodeNotification(It.IsAny<string>()))
            .ReturnsAsync(notificationPayload);
        jwsMock.Setup(x => x.VerifyAndDecodeTransaction("signed-tx"))
            .ReturnsAsync((AppleTransactionPayload?)null);

        var response = await client.PostAsJsonAsync("/webhooks/apple/app-store",
            new AppleNotificationPayload("signed-payload"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static AppleTransactionPayload CreateTestPayload(string originalTxId = "orig-tx-1") => new()
    {
        TransactionId = $"tx-{Guid.NewGuid():N}",
        OriginalTransactionId = originalTxId,
        ProductId = "com.readyroam.pro.monthly",
        BundleId = "com.readyroam.app",
        PurchaseDate = DateTimeOffset.UtcNow.AddDays(-1).ToUnixTimeMilliseconds(),
        ExpiresDate = DateTimeOffset.UtcNow.AddDays(30).ToUnixTimeMilliseconds(),
        Environment = "Sandbox",
    };

    private record RestoreResponse(int Restored, SubscriptionResponse? Subscription);
    private record EntitlementsBody(bool IsPro, EntitlementResponse[] Entitlements);

    public class Factory : ServiceFactory<SubscriptionProgram, SubscriptionDbContext>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.AddSingleton(new AppleSettings
                {
                    BundleId = "com.readyroam.app",
                    Environment = "Sandbox",
                    KeyId = "test-key",
                    IssuerId = "test-issuer",
                    PrivateKey = "test-pk",
                });
            });
        }

        public HttpClient CreateClientWithMock(out Mock<IAppleJwsVerifier> mock)
        {
            mock = new Mock<IAppleJwsVerifier>();
            var capturedMock = mock;

            var client = WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    var existing = services.Where(d => d.ServiceType == typeof(IAppleJwsVerifier)).ToList();
                    foreach (var d in existing) services.Remove(d);
                    services.AddSingleton<IAppleJwsVerifier>(capturedMock.Object);
                });
            }).CreateClient();

            return client;
        }
    }
}
