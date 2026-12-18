using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Identity;

namespace OnlineBookstore.Infraestructura;

public static class GitHubSignIn
{
    public const string Scheme = "GitHub";

    public static AuthenticationBuilder AddGitHubSignIn(
        this AuthenticationBuilder authentication, IConfiguration configuration)
    {
        var clientId = configuration["Authentication:GitHub:ClientId"];
        var clientSecret = configuration["Authentication:GitHub:ClientSecret"];
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return authentication;
        }

        return authentication.AddOAuth(Scheme, Scheme, options =>
        {
            options.ClientId = clientId;
            options.ClientSecret = clientSecret;
            options.SignInScheme = IdentityConstants.ExternalScheme;
            options.CallbackPath = "/signin-github";
            options.AuthorizationEndpoint = "https://github.com/login/oauth/authorize";
            options.TokenEndpoint = "https://github.com/login/oauth/access_token";
            options.UserInformationEndpoint = "https://api.github.com/user";
            options.UsePkce = true;
            options.SaveTokens = false;
            options.Scope.Add("read:user");
            options.Scope.Add("user:email");
            options.Events.OnCreatingTicket = LoadProfileAsync;
            options.Events.OnRemoteFailure = ExternalSignIn.OnRemoteFailureAsync;
        });
    }

    private static async Task LoadProfileAsync(OAuthCreatingTicketContext context)
    {
        var cancellationToken = context.HttpContext.RequestAborted;
        using var profileRequest = CreateApiRequest(context.Options.UserInformationEndpoint, context.AccessToken!);
        using var profileResponse = await context.Backchannel.SendAsync(profileRequest, cancellationToken);
        if (!profileResponse.IsSuccessStatusCode)
        {
            context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GitHubSignIn")
                .LogWarning("GitHub profile request failed with HTTP {StatusCode}.", (int)profileResponse.StatusCode);
            var failure = new AuthenticationFailureException("GitHub did not return the authenticated profile.");
            failure.Data["bookstore_failure"] = "profile_http";
            throw failure;
        }

        using var profile = await JsonDocument.ParseAsync(
            await profileResponse.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var user = profile.RootElement;
        if (user.ValueKind != JsonValueKind.Object || !user.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out var accountId) || accountId <= 0 ||
            context.Identity is not { } identity)
        {
            var failure = new AuthenticationFailureException("GitHub did not return a valid account identifier.");
            failure.Data["bookstore_failure"] = "profile_invalid";
            throw failure;
        }

        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, accountId.ToString(CultureInfo.InvariantCulture)));
        context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GitHubSignIn")
            .LogInformation("GitHub authorization callback completed: access token obtained and authenticated profile retrieved.");
        if ((ReadString(user, "name") ?? ReadString(user, "login")) is { } name)
        {
            identity.AddClaim(new Claim("name", name));
        }
        if (ReadString(user, "avatar_url") is { } picture)
        {
            identity.AddClaim(new Claim("picture", picture));
        }

        // The public profile email does not indicate whether it has been verified.
        using var emailRequest = CreateApiRequest("https://api.github.com/user/emails?per_page=100", context.AccessToken!);
        using var emailResponse = await context.Backchannel.SendAsync(emailRequest, cancellationToken);
        if (!emailResponse.IsSuccessStatusCode)
        {
            context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GitHubSignIn")
                .LogWarning("GitHub email request failed with HTTP {StatusCode}.", (int)emailResponse.StatusCode);
            return;
        }

        using var emails = await JsonDocument.ParseAsync(
            await emailResponse.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        var email = FindVerifiedEmail(emails.RootElement);
        if (email is not null)
        {
            identity.AddClaim(new Claim("email", email));
            identity.AddClaim(new Claim("email_verified", "true", ClaimValueTypes.Boolean));
        }
    }

    private static HttpRequestMessage CreateApiRequest(string endpoint, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("OnlineBookstore");
        request.Headers.Add("X-GitHub-Api-Version", "2026-03-10");
        return request;
    }

    private static string? FindVerifiedEmail(JsonElement emails)
    {
        string? firstVerified = null;
        foreach (var entry in emails.EnumerateArray())
        {
            if (!IsTrue(entry, "verified") || ReadString(entry, "email") is not { } email)
            {
                continue;
            }

            if (IsTrue(entry, "primary"))
            {
                return email;
            }

            firstVerified ??= email;
        }

        return firstVerified;
    }

    private static string? ReadString(JsonElement entry, string property) =>
        entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { Length: > 0 } text ? text : null;

    private static bool IsTrue(JsonElement entry, string property) =>
        entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;
}
