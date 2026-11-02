using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace ReadyRoam.Common.Extensions;

public static class JwtExtensions
{
    public static IServiceCollection AddReadyRoamJwt(
        this IServiceCollection services,
        IConfiguration configuration,
        bool optionalAuth = false)
    {
        var jwtSection = configuration.GetSection("Jwt");
        var rawKey = jwtSection["Key"];

        if (string.IsNullOrEmpty(rawKey))
        {
            if (optionalAuth)
            {
                services.AddAuthentication();
                return services;
            }
            throw new InvalidOperationException("Jwt:Key is required");
        }

        var secretKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(rawKey));

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwtSection["Issuer"],
                    ValidAudience = jwtSection["Audience"],
                    IssuerSigningKey = secretKey
                };

                if (optionalAuth)
                {
                    options.Events = new JwtBearerEvents
                    {
                        OnChallenge = ctx =>
                        {
                            ctx.HandleResponse();
                            return Task.CompletedTask;
                        }
                    };
                }
            });

        return services;
    }
}
