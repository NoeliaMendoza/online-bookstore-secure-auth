using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.IdentityModel.Tokens;
using OnlineBookstore.Infraestructura;

namespace OnlineBookstore.Areas.Identity.Pages.Account;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TokenLabModel(LocalTokens tokens, UserManager<IdentityUser> users,
    IAuthenticationSchemeProvider schemes, IHttpClientFactory clients, IConfiguration configuration,
    IWebHostEnvironment environment, TimeProvider clock) : PageModel
{
    public bool LocalReady => tokens.Key is not null;
    public bool LocalSignedIn { get; private set; }
    public bool Auth0Ready { get; private set; }
    public bool Auth0SignedIn { get; private set; }
    public string? Auth0Name { get; private set; }
    public string? Auth0Email { get; private set; }
    public bool Development => environment.IsDevelopment();
    public string? TokenDetails { get; private set; }
    public string? Result { get; private set; }
    public int? Status { get; private set; }
    public string? Scenario { get; private set; }
    public string? Resource { get; private set; }

    public async Task OnGetAsync() => await LoadSessionAsync();

    public async Task<IActionResult> OnPostDownloadLocalTokenAsync()
    {
        if (!Development || !LocalReady) return NotFound();
        var local = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!local.Succeeded || local.Principal is null) return Challenge(IdentityConstants.ApplicationScheme);
        var account = await users.GetUserAsync(local.Principal);
        if (account is null) return Challenge(IdentityConstants.ApplicationScheme);
        var admin = await users.IsInRoleAsync(account, AdministracionCuentas.Rol);
        var token = tokens.Issue(account.Id, admin, clock.GetUtcNow());
        return File(System.Text.Encoding.UTF8.GetBytes(token), "application/octet-stream", "tokens.txt");
    }

    public async Task<IActionResult> OnPostAuth0LoginAsync()
    {
        if (await schemes.GetSchemeAsync(TokenAuthentication.Auth0Web) is null) return NotFound();
        return Challenge(new AuthenticationProperties { RedirectUri = Url.Page("./TokenLab") }, TokenAuthentication.Auth0Web);
    }

    public async Task<IActionResult> OnPostAuth0LogoutAsync()
    {
        if (await schemes.GetSchemeAsync(TokenAuthentication.Auth0Web) is null) return NotFound();
        return SignOut(new AuthenticationProperties { RedirectUri = Url.Page("./TokenLab") },
            TokenAuthentication.Auth0Session, TokenAuthentication.Auth0Web);
    }

    public async Task<IActionResult> OnPostTestAsync(string resource, string scenario, CancellationToken cancellationToken)
    {
        await LoadSessionAsync();
        if (resource is not ("profile" or "orders")) return BadRequest();
        Scenario = scenario;
        Resource = $"GET /api/secure/{resource}";
        string? token = null;
        switch (scenario)
        {
            case "none": break;
            case "invalid": token = "invalid-token"; break;
            case "auth0":
            case "auth0-tampered":
            case "auth0-id-token":
                if (!Auth0SignedIn) return new UnauthorizedResult();
                var tokenType = scenario == "auth0-id-token" ? "id_token" : "access_token";
                token = await HttpContext.GetTokenAsync(TokenAuthentication.Auth0Session, tokenType);
                if (string.IsNullOrEmpty(token)) { Result = UiText.T("Auth0 did not return the selected token.", "Auth0 no devolvió el token seleccionado."); return Page(); }
                break;
            case "local":
            case "local-tampered":
            case "local-modified-payload":
            case "local-expired":
            case "local-wrong-issuer":
            case "local-wrong-audience":
                if (!LocalReady || !LocalSignedIn) return Challenge(IdentityConstants.ApplicationScheme);
                if (!Development && scenario is ("local-expired" or "local-wrong-issuer" or "local-wrong-audience"))
                    return NotFound();
                var user = await users.GetUserAsync(User);
                if (user is null) return Challenge(IdentityConstants.ApplicationScheme);
                var admin = await users.IsInRoleAsync(user, AdministracionCuentas.Rol);
                // Invalid but signed variants are available exclusively in Development for lab evidence.
                token = tokens.Issue(user.Id, admin, clock.GetUtcNow(), scenario == "local-expired",
                    scenario == "local-wrong-issuer" ? "invalid-issuer" : null,
                    scenario == "local-wrong-audience" ? "invalid-audience" : null);
                break;
            default: return BadRequest();
        }
        if (scenario.EndsWith("-tampered", StringComparison.Ordinal) && token is not null)
        {
            var parts = token.Split('.');
            if (parts.Length == 3 && parts[2].Length > 0)
                parts[2] = (parts[2][0] == 'A' ? "B" : "A") + parts[2][1..];
            token = string.Join('.', parts);
        }
        if (scenario == "local-modified-payload" && token is not null)
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            jwt.Payload["sub"] = "modified-subject";
            token = $"{jwt.RawHeader}.{Base64UrlEncoder.Encode(jwt.Payload.SerializeToJson())}.{jwt.RawSignature}";
        }
        TokenDetails = DescribeToken(token);
        var baseUrl = configuration["AuthenticationLab:ApiBaseUrl"] ?? "https://localhost:7276/";
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var api) || api.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("AuthenticationLab:ApiBaseUrl must be a fixed HTTPS URL.");
        using var client = clients.CreateClient("AuthenticationLab");
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(api, $"/api/secure/{resource}"));
        request.Headers.AcceptLanguage.ParseAdd(UiText.IsSpanish ? "es-EC" : "en-US");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            Status = (int)response.StatusCode;
            Result = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.Content.Headers.ContentType?.MediaType is "application/json" or "application/problem+json")
            {
                try
                {
                    using var json = JsonDocument.Parse(Result);
                    Result = JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
                }
                catch (JsonException) { }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException ||
            exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            Result = UiText.T("The API connection failed. Check the HTTPS profile, trusted certificate, and configured API URL.", "La conexión con la API falló. Verifica el perfil HTTPS, el certificado y la URL configurada.");
        }
        return Page();
    }

    private async Task LoadSessionAsync()
    {
        LocalSignedIn = (await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Succeeded;
        Auth0Ready = await schemes.GetSchemeAsync(TokenAuthentication.Auth0Session) is not null;
        if (!Auth0Ready) return;
        var session = await HttpContext.AuthenticateAsync(TokenAuthentication.Auth0Session);
        Auth0SignedIn = session.Succeeded;
        Auth0Name = session.Principal?.FindFirst("name")?.Value;
        Auth0Email = session.Principal?.FindFirst("email")?.Value;
    }

    private static string? DescribeToken(string? raw)
    {
        if (raw is null) return null;
        var reader = new JwtSecurityTokenHandler();
        if (!reader.CanReadToken(raw)) return UiText.T("The supplied value is not a readable JWT.", "El valor proporcionado no es un JWT legible.");
        try
        {
            var jwt = reader.ReadJwtToken(raw);
            return JsonSerializer.Serialize(new
            {
                header = new { alg = jwt.Header.Alg, typ = jwt.Header.Typ, kid = jwt.Header.Kid },
                payload = new { sub = jwt.Subject, iss = jwt.Issuer, aud = jwt.Audiences,
                    iat = jwt.Payload.TryGetValue("iat", out var issuedAt) ? issuedAt : null,
                    exp = jwt.Payload.Expiration, scope = jwt.Payload.TryGetValue("scope", out var scope) ? scope : null,
                    permissions = jwt.Payload.TryGetValue("permissions", out var permissions) ? permissions : null },
                signature = UiText.T($"Redacted ({jwt.RawSignature?.Length ?? 0} Base64url characters)", $"Oculta ({jwt.RawSignature?.Length ?? 0} caracteres Base64url)")
            }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }
        catch (Exception exception) when (exception is ArgumentException or SecurityTokenException)
        {
            return UiText.T("The supplied JWT could not be decoded.", "No se pudo decodificar el JWT proporcionado.");
        }
    }
}
