using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace OnlineBookstore.Infraestructura;

public static class TokenAuthentication
{
    public const string Auth0Web = "Auth0";
    public const string Auth0Session = "Auth0Session";
    public const string Auth0Bearer = "Auth0Bearer";
    public const string ApiScheme = "BookstoreBearer";
    public const string ProfilePolicy = "ReadApiProfile";
    public const string OrdersPolicy = "ReadApiOrders";
    public const string ManageCatalogPolicy = "ManageApiCatalog";
    public const string ManageOrdersPolicy = "ManageApiOrders";

    public static void AddTokenAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var local = new LocalTokens(configuration);
        services.AddSingleton(local);
        var authentication = services.AddAuthentication();
        authentication.AddJwtBearer(LocalTokens.Scheme, options =>
        {
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = local.Issuer,
                ValidAudience = local.Audience,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                IssuerSigningKey = local.Key,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                ValidTypes = ["at+jwt"],
                ValidateIssuerSigningKey = true,
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                RequireSignedTokens = true,
                RequireExpirationTime = true,
                ClockSkew = TimeSpan.Zero
            };
            options.Events = new JwtBearerEvents { OnTokenValidated = ValidateSubjectAsync };
        });

        var domain = configuration["Auth0:Domain"];
        var clientId = configuration["Auth0:ClientId"];
        var secret = configuration["Auth0:ClientSecret"];
        var audience = configuration["Auth0:Audience"];
        string? authority = null;
        if (!string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(clientId) &&
            !string.IsNullOrWhiteSpace(secret) && !string.IsNullOrWhiteSpace(audience))
        {
            if (Uri.CheckHostName(domain) != UriHostNameType.Dns || audience == clientId)
                throw new InvalidOperationException("Auth0 requires a bare DNS domain and a separate API identifier.");
            authority = $"https://{domain}/";
            if (local.Issuer == authority)
                throw new InvalidOperationException("Local and Auth0 JWT issuers must be distinct.");
            authentication.AddCookie(Auth0Session, options =>
            {
                options.Cookie.Name = "Bookstore.Auth0";
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                options.SlidingExpiration = false;
            });
            authentication.AddOpenIdConnect(Auth0Web, "Auth0", options =>
            {
                options.Authority = authority;
                options.ClientId = clientId;
                options.ClientSecret = secret;
                options.SignInScheme = Auth0Session;
                options.SignOutScheme = Auth0Session;
                options.CallbackPath = "/signin-auth0";
                options.SignedOutCallbackPath = "/signout-callback-auth0";
                options.ResponseType = OpenIdConnectResponseType.Code;
                options.UsePkce = true;
                options.SaveTokens = true;
                options.MapInboundClaims = false;
                options.GetClaimsFromUserInfoEndpoint = true;
                options.Scope.Add("email");
                options.Scope.Add("read:profile");
                options.Scope.Add("read:orders");
                options.ClaimActions.MapUniqueJsonKey("picture", "picture");
                options.TokenValidationParameters.NameClaimType = "name";
                options.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
                options.Events.OnRedirectToIdentityProvider = context =>
                {
                    context.ProtocolMessage.SetParameter("audience", audience);
                    return Task.CompletedTask;
                };
                options.Events.OnRemoteFailure = ExternalSignIn.OnRemoteFailureAsync;
            });
            authentication.AddJwtBearer(Auth0Bearer, options =>
            {
                options.Authority = authority;
                options.Audience = audience;
                options.RequireHttpsMetadata = true;
                options.MapInboundClaims = false;
                options.IncludeErrorDetails = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = authority,
                    ValidAudience = audience,
                    IgnoreTrailingSlashWhenValidatingAudience = false,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                    ValidateIssuerSigningKey = true,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.Zero
                };
                options.Events = new JwtBearerEvents { OnTokenValidated = ValidateSubjectAsync };
            });
        }

        authentication.AddPolicyScheme(ApiScheme, "Bookstore access token", options =>
        {
            options.ForwardDefaultSelector = context =>
            {
                // The unverified issuer only selects a handler. That handler independently validates the token.
                var header = context.Request.Headers.Authorization.ToString();
                var reader = new JwtSecurityTokenHandler();
                if (authority is not null && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                {
                    var raw = header[7..].Trim();
                    try
                    {
                        if (reader.CanReadToken(raw) && reader.ReadJwtToken(raw).Issuer == authority)
                            return Auth0Bearer;
                    }
                    catch (Exception exception) when (exception is ArgumentException or SecurityTokenException)
                    {
                        // Let the local JWT handler reject malformed input.
                    }
                }
                return LocalTokens.Scheme;
            };
        });

        services.AddAuthorizationBuilder()
            .AddPolicy(ProfilePolicy, policy => RequireScope(policy, "read:profile", authority))
            .AddPolicy(OrdersPolicy, policy => RequireScope(policy, "read:orders", authority))
            .AddPolicy(ManageCatalogPolicy, policy => RequireScope(policy, "manage:catalog", authority))
            .AddPolicy(ManageOrdersPolicy, policy => RequireScope(policy, "manage:orders", authority));
    }

    private static Task ValidateSubjectAsync(Microsoft.AspNetCore.Authentication.JwtBearer.TokenValidatedContext context)
    {
        if (string.IsNullOrWhiteSpace(context.Principal?.FindFirst("sub")?.Value) ||
            !long.TryParse(context.Principal?.FindFirst("iat")?.Value, out _))
            context.Fail("Required access token claims are missing.");
        return Task.CompletedTask;
    }

    private static void RequireScope(AuthorizationPolicyBuilder policy, string scope, string? auth0Authority)
    {
        policy.AddAuthenticationSchemes(ApiScheme).RequireAuthenticatedUser()
            .RequireAssertion(context =>
            {
                var hasScope = context.User.FindAll("scope")
                    .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                    .Contains(scope, StringComparer.Ordinal);
                var isAuth0 = auth0Authority is not null && context.User.FindFirst("iss")?.Value == auth0Authority;
                return hasScope && (!isAuth0 || context.User.HasClaim("permissions", scope));
            });
    }
}
