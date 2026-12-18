using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace OnlineBookstore.Infraestructura;

public static class GoogleSignIn
{
    public const string Scheme = "Google";

    public static AuthenticationBuilder AddGoogleSignIn(
        this AuthenticationBuilder authentication, IConfiguration configuration)
    {
        var clientId = configuration["Authentication:Google:ClientId"];
        var clientSecret = configuration["Authentication:Google:ClientSecret"];
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return authentication;
        }

        return authentication.AddOpenIdConnect(Scheme, "Google", options =>
        {
            options.Authority = "https://accounts.google.com";
            options.ClientId = clientId;
            options.ClientSecret = clientSecret;
            options.SignInScheme = IdentityConstants.ExternalScheme;
            options.CallbackPath = "/signin-google";
            options.ResponseType = OpenIdConnectResponseType.Code;
            options.ResponseMode = OpenIdConnectResponseMode.Query;
            options.UsePkce = true;
            options.SaveTokens = false;
            options.MapInboundClaims = false;
            options.GetClaimsFromUserInfoEndpoint = true;
            options.Scope.Add("email");
            options.ClaimActions.MapUniqueJsonKey("picture", "picture");
            options.ClaimActions.MapUniqueJsonKey("email_verified", "email_verified");
            options.TokenValidationParameters.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];

            options.Events.OnTokenValidated = context =>
            {
                // Preserve the Google subject as the key consumed by ASP.NET Core Identity.
                if (context.SecurityToken is not { Header.Alg: SecurityAlgorithms.RsaSha256 } token ||
                    string.IsNullOrEmpty(token.RawSignature) ||
                    context.Principal?.Identity is not ClaimsIdentity identity ||
                    identity.FindFirst("sub") is not { Value.Length: > 0 } subject)
                {
                    context.Fail("Google did not return a signed ID token with a subject.");
                    return Task.CompletedTask;
                }

                identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, subject.Value));
                context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GoogleSignIn")
                    .LogInformation("Google authorization callback completed: signed ID token validated.");
                return Task.CompletedTask;
            };
            options.Events.OnRemoteFailure = ExternalSignIn.OnRemoteFailureAsync;
        });
    }
}
