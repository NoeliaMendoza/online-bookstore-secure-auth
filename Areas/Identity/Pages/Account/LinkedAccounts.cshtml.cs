using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;

namespace OnlineBookstore.Areas.Identity.Pages.Account;

[Authorize]
public sealed class LinkedAccountsModel(UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn,
    IdentidadDbContext database) : PageModel
{
    public IReadOnlyList<UserLoginInfo> Linked { get; private set; } = [];
    public IReadOnlyList<AuthenticationScheme> Available { get; private set; } = [];
    public bool CanRemove { get; private set; }
    [TempData] public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        Linked = (await users.GetLoginsAsync(user)).ToArray();
        Available = (await signIn.GetExternalAuthenticationSchemesAsync()).Where(scheme =>
            ExternalSignIn.IsSupported(scheme.Name) && !Linked.Any(login => login.LoginProvider == scheme.Name)).ToArray();
        CanRemove = await users.HasPasswordAsync(user) || Linked.Count > 1;
        return Page();
    }

    public async Task<IActionResult> OnPostLinkAsync(string provider)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (!ExternalSignIn.IsSupported(provider) || !(await signIn.GetExternalAuthenticationSchemesAsync()).Any(scheme => scheme.Name == provider))
            return BadRequest();
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        var callback = Url.Page("./LinkedAccounts", "LinkCallback");
        return Challenge(signIn.ConfigureExternalAuthenticationProperties(provider, callback, user.Id), provider);
    }

    public async Task<IActionResult> OnGetLinkCallbackAsync()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        var login = await signIn.GetExternalLoginInfoAsync(user.Id);
        if (login is null || !ExternalSignIn.IsSupported(login.LoginProvider))
        {
            StatusMessage = UiText.T("The external sign-in could not be linked.", "No se pudo vincular el inicio de sesión externo.");
            return RedirectToPage();
        }
        var result = await users.AddLoginAsync(user, login);
        await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
        StatusMessage = result.Succeeded
            ? UiText.T("Account linked. Sign in with this provider to refresh its profile.", "Cuenta vinculada. Inicia sesión con este proveedor para actualizar su perfil.")
            : UiText.T("This provider account could not be linked. It may already belong to another account.", "No se pudo vincular esta cuenta. Puede pertenecer a otra cuenta.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemoveAsync(string provider, string providerKey, CancellationToken cancellationToken)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        await database.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "AspNetUsers" WHERE "Id" = {user.Id} FOR UPDATE""", cancellationToken);
        var logins = await users.GetLoginsAsync(user);
        if (!logins.Any(login => login.LoginProvider == provider && login.ProviderKey == providerKey) ||
            (!await users.HasPasswordAsync(user) && logins.Count <= 1))
        {
            StatusMessage = UiText.T("Keep at least one sign-in method for your account.", "Conserva al menos un método de acceso para tu cuenta.");
            return RedirectToPage();
        }
        var removed = await users.RemoveLoginAsync(user, provider, providerKey);
        if (!removed.Succeeded)
        {
            StatusMessage = UiText.T("The provider could not be removed.", "No se pudo eliminar el proveedor.");
            return RedirectToPage();
        }
        var profileTypes = new[] { "name", "email", "picture" }.Select(field => ExternalSignIn.ProfileClaim(provider, field)).ToArray();
        database.UserClaims.RemoveRange(await database.UserClaims.Where(claim => claim.UserId == user.Id && profileTypes.Contains(claim.ClaimType!)).ToListAsync(cancellationToken));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await signIn.RefreshSignInAsync(user);
        StatusMessage = UiText.T("Provider removed.", "Proveedor eliminado.");
        return RedirectToPage();
    }
}
