using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;

namespace OnlineBookstore.Areas.Identity.Pages.Account;

[AllowAnonymous]
public sealed class ExternalLoginModel(
    IAuthenticationSchemeProvider schemes,
    SignInManager<IdentityUser> signIn,
    UserManager<IdentityUser> users,
    IdentidadDbContext database) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [TempData]
    public string? ExternalSignInError { get; set; }

    public string? Email { get; private set; }
    public string? DisplayName { get; private set; }
    public string? Picture { get; private set; }
    public string? Provider { get; private set; }

    public IActionResult OnGet() => RedirectToPage("./Login");

    public async Task<IActionResult> OnPostAsync(string? provider)
    {
        if (provider is null || !ExternalSignIn.IsSupported(provider) ||
            await schemes.GetSchemeAsync(provider) is null)
        {
            return await BackToLoginAsync("This sign-in provider is unavailable.");
        }

        var callback = Url.Page("./ExternalLogin", "Callback", new { returnUrl = Destination() });
        return Challenge(signIn.ConfigureExternalAuthenticationProperties(provider, callback), provider);
    }

    public async Task<IActionResult> OnGetCallbackAsync(CancellationToken cancellationToken)
    {
        var login = await signIn.GetExternalLoginInfoAsync();
        if (login is null || !ExternalSignIn.IsSupported(login.LoginProvider))
        {
            return await BackToLoginAsync("External sign-in could not be completed. Please try again.");
        }

        var linked = await users.FindByLoginAsync(login.LoginProvider, login.ProviderKey);
        if (linked is not null)
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            // Serialize profile writes when the same linked account signs in concurrently.
            await database.Database.ExecuteSqlInterpolatedAsync(
                $"""SELECT 1 FROM "AspNetUsers" WHERE "Id" = {linked.Id} FOR UPDATE""", cancellationToken);
            await SaveProfileAsync(linked.Id, login, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return await SignInAsync(login);
        }

        Provider = login.LoginProvider;
        Email = ExternalSignIn.VerifiedEmail(login.Principal);
        if (!ValidEmail(Email))
        {
            return await BackToLoginAsync(
                UiText.T($"{Provider} did not provide a verified email address. Verify an email with {Provider} or link this provider from an existing OnlineBookstore account.", $"{Provider} no proporcionó un correo verificado. Verifica tu correo con {Provider} o vincula el proveedor desde una cuenta existente."));
        }

        if (await EmailInUseAsync(Email!, cancellationToken))
        {
            return await ExistingAccountAsync(Provider);
        }

        DisplayName = login.Principal.FindFirstValue("name");
        Picture = ExternalSignIn.PictureUrl(Provider, login.Principal.FindFirstValue("picture"));
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmationAsync(CancellationToken cancellationToken)
    {
        var login = await signIn.GetExternalLoginInfoAsync();
        if (login is null || !ExternalSignIn.IsSupported(login.LoginProvider))
        {
            return await BackToLoginAsync("Your external sign-in session expired. Please try again.");
        }

        var email = ExternalSignIn.VerifiedEmail(login.Principal);
        if (email is null || !ValidEmail(email))
        {
            return await BackToLoginAsync("The provider did not supply a verified email address. Please sign in again.");
        }
        if (await EmailInUseAsync(email, cancellationToken))
        {
            return await ExistingAccountAsync(login.LoginProvider);
        }

        var user = new IdentityUser { UserName = email, Email = email, EmailConfirmed = true };
        try
        {
            // Create the account and its provider link together.
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
            var created = await users.CreateAsync(user);
            if (!created.Succeeded)
            {
                return await BackToLoginAsync("The account could not be registered. If you already have an account, sign in and link the provider from your profile.");
            }

            var linked = await users.AddLoginAsync(user, login);
            if (!linked.Succeeded)
            {
                return await BackToLoginAsync("The external account could not be linked. Please try signing in again.");
            }

            await SaveProfileAsync(user.Id, login, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return await BackToLoginAsync("The account was created or linked by another request. Please sign in again.");
        }

        return await SignInAsync(login);
    }

    private async Task SaveProfileAsync(string userId, ExternalLoginInfo login, CancellationToken cancellationToken)
    {
        var scheme = login.LoginProvider;
        var principal = login.Principal;
        var displayName = principal.FindFirstValue("name");
        var values = new Dictionary<string, string?>
        {
            [ExternalSignIn.ProfileClaim(scheme, "name")] = displayName is { Length: <= 256 } ? displayName : null,
            [ExternalSignIn.ProfileClaim(scheme, "email")] = ExternalSignIn.VerifiedEmail(principal) is { Length: <= 256 } email
                ? email
                : null,
            [ExternalSignIn.ProfileClaim(scheme, "picture")] = ExternalSignIn.PictureUrl(scheme, principal.FindFirstValue("picture"))
        };
        var types = values.Keys.ToArray();
        var current = await database.UserClaims
            .Where(claim => claim.UserId == userId && types.Contains(claim.ClaimType!))
            .ToListAsync(cancellationToken);

        foreach (var (type, value) in values)
        {
            var matches = current.Where(claim => claim.ClaimType == type).ToList();
            if (value is null)
            {
                database.UserClaims.RemoveRange(matches);
            }
            else if (matches.Count == 0)
            {
                database.UserClaims.Add(new IdentityUserClaim<string>
                    { UserId = userId, ClaimType = type, ClaimValue = value });
            }
            else
            {
                matches[0].ClaimValue = value;
                database.UserClaims.RemoveRange(matches.Skip(1));
            }
        }

        await database.SaveChangesAsync(cancellationToken);
    }

    private async Task<IActionResult> SignInAsync(ExternalLoginInfo login)
    {
        var result = await signIn.ExternalLoginSignInAsync(
            login.LoginProvider, login.ProviderKey, isPersistent: false, bypassTwoFactor: false);
        if (result.Succeeded)
        {
            return LocalRedirect(Destination());
        }

        if (result.RequiresTwoFactor)
        {
            return RedirectToPage("./LoginWith2fa", new { ReturnUrl = Destination(), RememberMe = false });
        }

        return await BackToLoginAsync(result.IsLockedOut
            ? "Your account is temporarily locked. Please try again later."
            : "This account cannot sign in.");
    }

    private Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken)
    {
        var normalizedEmail = users.NormalizeEmail(email);
        return database.Users.AnyAsync(user => user.NormalizedEmail == normalizedEmail, cancellationToken);
    }

    private static bool ValidEmail(string? email) =>
        email is { Length: > 0 and <= 256 } && new EmailAddressAttribute().IsValid(email);

    private string Destination() => Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : Url.Page("./Profile")!;

    private Task<IActionResult> ExistingAccountAsync(string provider) => BackToLoginAsync(
        UiText.T($"An account already uses this email. Sign in to that account and link {provider} under Profile.", $"Una cuenta ya utiliza este correo. Inicia sesión y vincula {provider} desde Perfil."));

    private async Task<IActionResult> BackToLoginAsync(string message)
    {
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        ExternalSignInError = UiText.Translate(message);
        return RedirectToPage("./Login", new { ReturnUrl });
    }
}
