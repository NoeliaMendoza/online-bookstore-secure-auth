using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace OnlineBookstore.Infraestructura;

public sealed class LocalTokens
{
    public const string Scheme = "LocalJwt";
    public string Issuer { get; }
    public string Audience { get; }
    public SymmetricSecurityKey? Key { get; }
    private readonly int expirationMinutes;

    public LocalTokens(IConfiguration configuration)
    {
        Issuer = configuration["Jwt:Issuer"] ?? "online-bookstore-local";
        Audience = configuration["Jwt:Audience"] ?? "online-bookstore-api";
        expirationMinutes = configuration.GetValue("Jwt:ExpirationMinutes", 15);
        if (expirationMinutes is < 1 or > 60 || string.IsNullOrWhiteSpace(Issuer) || string.IsNullOrWhiteSpace(Audience))
            throw new InvalidOperationException("Invalid local JWT configuration.");

        var encoded = configuration["Jwt:SigningKey"];
        if (!string.IsNullOrWhiteSpace(encoded))
        {
            var bytes = Convert.FromBase64String(encoded);
            if (bytes.Length < 32)
                throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 random bytes encoded as Base64.");
            Key = new SymmetricSecurityKey(bytes);
        }
    }

    public string Issue(string subject, bool administrator, DateTimeOffset now, bool expired = false,
        string? issuer = null, string? audience = null)
    {
        if (Key is null) throw new InvalidOperationException("Local JWT signing is not configured.");
        var issued = expired ? now.AddMinutes(-2) : now;
        var expires = expired ? now.AddMinutes(-1) : now.AddMinutes(expirationMinutes);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, subject),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Iat, issued.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new("scope", administrator ? "read:profile read:orders manage:catalog manage:orders" : "read:profile")
        };
        var token = new JwtSecurityToken(issuer ?? Issuer, audience ?? Audience, claims,
            issued.UtcDateTime, expires.UtcDateTime, new SigningCredentials(Key, SecurityAlgorithms.HmacSha256));
        token.Header["typ"] = "at+jwt";
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
