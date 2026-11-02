using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ReadyRoam.E2ETests.Infrastructure;

public static class JwtTestHelper
{
    public const string TestSecret = "SuperSecretTestKeyThatIsLongEnoughForHmacSha256!!";
    public const string TestIssuer = "test-issuer";
    public const string TestAudience = "test-audience";

    public static readonly Guid DefaultUserId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

    public static string GenerateToken(Guid? userId = null, bool isPro = false, string? email = null)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSecret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, (userId ?? DefaultUserId).ToString()),
            new("sub", (userId ?? DefaultUserId).ToString()),
            new("is_pro", isPro.ToString().ToLower()),
        };

        if (email is not null)
            claims.Add(new(ClaimTypes.Email, email));

        var token = new JwtSecurityToken(
            issuer: TestIssuer,
            audience: TestAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static HttpClient Authorize(this HttpClient client, Guid? userId = null, bool isPro = false, string? email = null)
    {
        var token = GenerateToken(userId, isPro, email);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return client;
    }
}
