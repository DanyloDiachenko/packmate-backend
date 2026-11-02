extern alias UserServiceAlias;

using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ReadyRoam.E2ETests.Infrastructure;
using UserServiceAlias::UserService.Data;
using UserServiceAlias::UserService.DTOs;
using UserServiceAlias::UserService.Entities;
using UserServiceAlias::UserService.Services;

namespace ReadyRoam.E2ETests;

public class UserServiceFactory : WebApplicationFactory<UserServiceAlias::UserService.UserServiceMarker>
{
    private readonly string _dbName = $"UserTestDb_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Jwt:Key", JwtTestHelper.TestSecret);
        builder.UseSetting("Jwt:Issuer", JwtTestHelper.TestIssuer);
        builder.UseSetting("Jwt:Audience", JwtTestHelper.TestAudience);

        builder.ConfigureServices(services =>
        {
            var descriptorsToRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<UserDbContext>) ||
                            d.ServiceType == typeof(UserDbContext) ||
                            d.ServiceType == typeof(DbContextOptions) ||
                            (d.ServiceType.IsGenericType &&
                             d.ServiceType.GenericTypeArguments.Length == 1 &&
                             d.ServiceType.GenericTypeArguments[0] == typeof(UserDbContext)) ||
                            d.ServiceType.FullName?.Contains("Npgsql") == true ||
                            d.ImplementationType?.FullName?.Contains("Npgsql") == true)
                .ToList();
            foreach (var d in descriptorsToRemove) services.Remove(d);

            services.AddDbContext<UserDbContext>(options =>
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
            foreach (var hs in hostedServices)
                services.Remove(hs);

            var vcsDescriptor = services.SingleOrDefault(
                d => d.ServiceType == typeof(IVerificationCodeService));
            if (vcsDescriptor != null)
                services.Remove(vcsDescriptor);
            services.AddScoped<IVerificationCodeService, FakeVerificationCodeService>();

            services.AddHttpClient("MailService")
                .ConfigurePrimaryHttpMessageHandler(() => new FakeHttpMessageHandler());

            services.AddHttpClient("AIService")
                .ConfigurePrimaryHttpMessageHandler(() => new FakeHttpMessageHandler());
        });

        builder.ConfigureAppConfiguration((context, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Key"] = JwtTestHelper.TestSecret,
                ["Jwt:Issuer"] = JwtTestHelper.TestIssuer,
                ["Jwt:Audience"] = JwtTestHelper.TestAudience,
                ["Jwt:ExpiresInDays"] = "7",
            });
        });
    }

    public UserDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<UserDbContext>();
    }
}

public class FakeVerificationCodeService : IVerificationCodeService
{
    public const string FixedCode = "123456";

    public Task<string> GenerateAndSaveCodeAsync(string email, string purpose, TimeSpan? expiry = null, CancellationToken ct = default)
        => Task.FromResult(FixedCode);

    public Task<bool> ValidateCodeAsync(string email, string code, string purpose, CancellationToken ct = default)
        => Task.FromResult(code == FixedCode);
}

public class FakeHttpMessageHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{}")
        });
    }
}

public class UserServiceTests : IClassFixture<UserServiceFactory>
{
    private readonly UserServiceFactory _factory;
    private readonly HttpClient _client;

    public UserServiceTests(UserServiceFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    private async Task<User> SeedConfirmedUserAsync(string email = "test@example.com", string password = "Password123!")
    {
        await using var db = _factory.CreateDbContext();
        var user = new User
        {
            Id = Guid.NewGuid(),
            FirstName = "Test",
            LastName = "User",
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
            IsEmailConfirmed = true,
            CreatedAt = DateTime.UtcNow
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task SignUp_ValidRequest_ReturnsOkWithEmail()
    {
        var request = new SignUpRequest("John", "Doe", $"signup-{Guid.NewGuid():N}@test.com", "StrongPass1!");

        var response = await _client.PostAsJsonAsync("/auth/sign-up", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<SignUpSuccessResponse>();
        body!.Email.Should().Be(request.Email.ToLowerInvariant());
    }

    [Fact]
    public async Task SignUp_DuplicateEmail_Returns409()
    {
        var email = $"dup-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email);

        var request = new SignUpRequest("John", "Doe", email, "StrongPass1!");
        var response = await _client.PostAsJsonAsync("/auth/sign-up", request);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task SignUp_InvalidEmail_ReturnsValidationError()
    {
        var request = new SignUpRequest("John", "Doe", "not-an-email", "StrongPass1!");

        var response = await _client.PostAsJsonAsync("/auth/sign-up", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SignIn_WrongPassword_Returns401()
    {
        var email = $"signin-wrong-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email, "CorrectPassword1!");

        var request = new SignInRequest(email, "WrongPassword!");
        var response = await _client.PostAsJsonAsync("/auth/sign-in", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SignIn_ValidCredentials_ReturnsTwoFactorResponse()
    {
        var email = $"signin-ok-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email, "ValidPass1!");

        var request = new SignInRequest(email, "ValidPass1!");
        var response = await _client.PostAsJsonAsync("/auth/sign-in", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<LoginTwoFactorResponse>();
        body!.RequiresTwoFactor.Should().BeTrue();
        body.Email.Should().Be(email);
    }

    [Fact]
    public async Task ConfirmEmail_InvalidCode_Returns400()
    {
        var email = $"confirm-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email);

        var request = new ConfirmEmailRequest(email, "000000");
        var response = await _client.PostAsJsonAsync("/auth/confirm-email", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ConfirmEmail_ValidCode_ReturnsAuthResponse()
    {
        var email = $"confirm-ok-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email);

        var request = new ConfirmEmailRequest(email, FakeVerificationCodeService.FixedCode);
        var response = await _client.PostAsJsonAsync("/auth/confirm-email", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<AuthResponse>();
        body!.Email.Should().Be(email);
        body.Token.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ForgotPassword_UnknownEmail_StillReturns200()
    {
        var request = new ForgotPasswordRequest("nobody-here@nowhere.com");

        var response = await _client.PostAsJsonAsync("/auth/forgot-password", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ResetPassword_InvalidCode_Returns400()
    {
        var email = $"reset-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email);

        var request = new ResetPasswordRequest(email, "000000", "NewPassword1!");
        var response = await _client.PostAsJsonAsync("/auth/reset-password", request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ResendCode_UnknownEmail_Returns404()
    {
        var request = new ResendCodeRequest("ghost@nowhere.com", "register");

        var response = await _client.PostAsJsonAsync("/auth/resend-code", request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetProfile_Authenticated_ReturnsUserData()
    {
        var email = $"profile-{Guid.NewGuid():N}@test.com";
        var user = await SeedConfirmedUserAsync(email);

        var client = _factory.CreateClient();
        client.Authorize(userId: user.Id, email: email);

        var response = await client.PostAsync("/auth/profile", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<UserProfileResponse>();
        body!.Email.Should().Be(email);
        body.FirstName.Should().Be("Test");
    }

    [Fact]
    public async Task GetProfile_Unauthenticated_Returns401()
    {
        var response = await _client.PostAsync("/auth/profile", null);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UpdateProfile_ValidRequest_UpdatesNameFields()
    {
        var email = $"update-{Guid.NewGuid():N}@test.com";
        var user = await SeedConfirmedUserAsync(email);

        var client = _factory.CreateClient();
        client.Authorize(userId: user.Id, email: email);

        var request = new UpdateProfileRequest("Updated", "Name");
        var response = await client.PutAsJsonAsync("/auth/profile", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<UserProfileResponse>();
        body!.FirstName.Should().Be("Updated");
        body.LastName.Should().Be("Name");
    }

    [Fact]
    public async Task UpdateProfile_Unauthenticated_Returns401()
    {
        var request = new UpdateProfileRequest("Hack", "Attempt");
        var response = await _client.PutAsJsonAsync("/auth/profile", request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task VerifyLogin_ValidCode_ReturnsAuthToken()
    {
        var email = $"verify-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email);

        var request = new VerifyLoginRequest(email, FakeVerificationCodeService.FixedCode);
        var response = await _client.PostAsJsonAsync("/auth/verify-login", request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<AuthResponse>();
        body!.Token.Should().NotBeNullOrEmpty();
        body.Email.Should().Be(email);
    }

    [Fact]
    public async Task ResetPassword_ValidCode_PasswordUpdated()
    {
        var email = $"reset-ok-{Guid.NewGuid():N}@test.com";
        await SeedConfirmedUserAsync(email, "OldPassword1!");

        var resetRequest = new ResetPasswordRequest(email, FakeVerificationCodeService.FixedCode, "NewPassword1!");
        var resetResponse = await _client.PostAsJsonAsync("/auth/reset-password", resetRequest);
        resetResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var signInRequest = new SignInRequest(email, "NewPassword1!");
        var signInResponse = await _client.PostAsJsonAsync("/auth/sign-in", signInRequest);
        signInResponse.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private record SignUpSuccessResponse(string Message, string Email);
}
