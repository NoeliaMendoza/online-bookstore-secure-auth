using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;

namespace OnlineBookstore.Infraestructura;

public static class ExternalSignIn
{
    public static bool IsSupported(string? scheme) => scheme is GoogleSignIn.Scheme or GitHubSignIn.Scheme;

    public static string ProfileClaim(string scheme, string field) =>
        $"urn:online-bookstore:{scheme.ToLowerInvariant()}:{field}";

    public static string? VerifiedEmail(ClaimsPrincipal principal)
    {
        return bool.TryParse(principal.FindFirstValue("email_verified"), out var verified) && verified
            ? principal.FindFirstValue("email")
            : null;
    }

    public static string? PictureUrl(string scheme, string? url)
    {
        if (url is not { Length: <= 1024 } ||
            !Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        var trustedHost = scheme switch
        {
            GoogleSignIn.Scheme => uri.IdnHost.EndsWith(".googleusercontent.com", StringComparison.OrdinalIgnoreCase),
            GitHubSignIn.Scheme => uri.IdnHost.Equals("avatars.githubusercontent.com", StringComparison.OrdinalIgnoreCase),
            _ => false
        };

        return trustedHost ? uri.AbsoluteUri : null;
    }

    public static Task OnRemoteFailureAsync(RemoteFailureContext context)
    {
        var provider = context.Scheme.Name;
        var reason = ClassifyFailure(context.Failure);
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("ExternalSignIn");

        // Report a known error category without logging provider responses, authorization codes or tokens.
        logger.LogWarning("External sign-in failed. Provider: {Provider}; reason: {Reason}; request: {RequestId}; exception: {ExceptionType}",
            provider, reason, context.HttpContext.TraceIdentifier, context.Failure?.GetType().Name);
        var destination = QueryHelpers.AddQueryString(context.Request.PathBase + "/Identity/Account/Login",
            new Dictionary<string, string?> { ["externalError"] = "true", ["provider"] = provider, ["failureCode"] = reason });
        context.Response.Redirect(destination);
        context.HandleResponse();
        return Task.CompletedTask;
    }

    private static string ClassifyFailure(Exception? failure)
    {
        for (var error = failure; error is not null; error = error.InnerException)
        {
            var protocolError = error.Data["error"] as string;
            switch (protocolError)
            {
                case "incorrect_client_credentials":
                case "invalid_client": return "invalid_client";
                case "redirect_uri_mismatch": return "redirect_uri_mismatch";
                case "bad_verification_code":
                case "invalid_grant": return "invalid_grant";
                case "access_denied": return "access_denied";
                case "unverified_user_email": return "unverified_user_email";
                case "server_error":
                case "temporarily_unavailable": return "provider_unavailable";
            }

            if (error.Data["bookstore_failure"] is string profileFailure &&
                profileFailure is "profile_http" or "profile_invalid") return profileFailure;
            if (error is HttpRequestException or OperationCanceledException) return "provider_unavailable";
            if (error is JsonException) return "profile_invalid";
            if (error is AuthenticationFailureException &&
                (error.Message.Contains("state", StringComparison.OrdinalIgnoreCase) ||
                 error.Message.Contains("correlation failed", StringComparison.OrdinalIgnoreCase))) return "invalid_session";
        }

        return "unknown";
    }

    public static string FailureMessage(string? provider, string? reason)
    {
        var name = provider is GoogleSignIn.Scheme or GitHubSignIn.Scheme or TokenAuthentication.Auth0Web
            ? provider : UiText.T("The identity provider", "El proveedor de identidad");
        return reason switch
        {
            "invalid_client" => UiText.T($"{name} rejected the application's credentials. Verify its Client ID and Client Secret.",
                $"{name} rechazó las credenciales de la aplicación. Verifica el Client ID y Client Secret."),
            "redirect_uri_mismatch" => UiText.T($"{name} rejected the callback URL. Verify the registered redirect address.",
                $"{name} rechazó la URL de retorno. Verifica la dirección registrada."),
            "invalid_grant" => UiText.T("The authorization code was rejected or expired. Start the sign-in process again.",
                "El código de autorización fue rechazado o ha expirado. Inicia sesión de nuevo."),
            "access_denied" => UiText.T($"Authorization with {name} was cancelled or denied.", $"La autorización con {name} fue cancelada o denegada."),
            "unverified_user_email" => UiText.T("GitHub requires a verified primary email address. Verify your email in GitHub settings.",
                "GitHub requiere un correo principal verificado. Verifica tu correo en la configuración de GitHub."),
            "invalid_session" => UiText.T("The sign-in session could not be verified. Start again from the same browser and HTTPS address.",
                "No se pudo verificar la sesión de inicio de sesión. Inténtalo de nuevo desde el mismo navegador y dirección HTTPS."),
            "profile_http" => UiText.T($"{name} authorized the request, but its profile API did not return a successful response.",
                $"{name} autorizó la solicitud, pero su API de perfil no devolvió una respuesta satisfactoria."),
            "profile_invalid" => UiText.T($"{name} returned an unreadable or incomplete authentication response.",
                $"{name} devolvió una respuesta de autenticación incompleta o ilegible."),
            "provider_unavailable" => UiText.T($"The application could not complete its connection to {name}. Please try again.",
                $"La aplicación no pudo completar la conexión con {name}. Inténtalo de nuevo."),
            _ => UiText.T($"External sign-in with {name} could not be completed. Check the server log and try again.",
                $"No se pudo completar el inicio de sesión con {name}. Revisa el registro del servidor e inténtalo de nuevo.")
        };
    }
}
