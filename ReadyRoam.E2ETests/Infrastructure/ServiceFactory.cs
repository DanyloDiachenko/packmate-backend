using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace ReadyRoam.E2ETests.Infrastructure;

public class ServiceFactory<TProgram, TDbContext> : WebApplicationFactory<TProgram>
    where TProgram : class
    where TDbContext : DbContext
{
    private readonly string _dbName = $"TestDb_{Guid.NewGuid():N}";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.UseSetting("Jwt:Key", JwtTestHelper.TestSecret);
        builder.UseSetting("Jwt:Issuer", JwtTestHelper.TestIssuer);
        builder.UseSetting("Jwt:Audience", JwtTestHelper.TestAudience);

        builder.ConfigureServices(services =>
        {
            var descriptorsToRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<TDbContext>) ||
                            d.ServiceType == typeof(TDbContext) ||
                            d.ServiceType == typeof(DbContextOptions) ||
                            (d.ServiceType.IsGenericType &&
                             d.ServiceType.GenericTypeArguments.Length == 1 &&
                             d.ServiceType.GenericTypeArguments[0] == typeof(TDbContext)) ||
                            d.ServiceType.FullName?.Contains("Npgsql") == true ||
                            d.ImplementationType?.FullName?.Contains("Npgsql") == true)
                .ToList();
            foreach (var d in descriptorsToRemove)
                services.Remove(d);

            services.AddDbContext<TDbContext>(options =>
                options.UseInMemoryDatabase(_dbName)
                    .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));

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

    public TDbContext CreateDbContext()
    {
        var scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<TDbContext>();
    }
}
