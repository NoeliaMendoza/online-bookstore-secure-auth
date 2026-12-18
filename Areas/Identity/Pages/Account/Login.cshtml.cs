using OnlineBookstore.Infraestructura;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OnlineBookstore.Areas.Identity.Pages.Account;

public sealed class LoginModel(SignInManager<IdentityUser> signInManager) : PageModel
{
    [BindProperty]
    public Credenciales Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [TempData]
    public string? ExternalSignInError { get; set; }

    public void OnGet(bool externalError = false, string? provider = null, string? failureCode = null)
    {
        if (ExternalSignInError is not null)
        {
            ModelState.AddModelError(string.Empty, UiText.Translate(ExternalSignInError));
        }
        else if (externalError)
        {
            ModelState.AddModelError(string.Empty, ExternalSignIn.FailureMessage(provider, failureCode));
        }
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var destino = Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : Url.Content("~/");
        var resultado = await signInManager.PasswordSignInAsync(
            Input.Correo.Trim(), Input.Contrasena, Input.Recordarme, lockoutOnFailure: true);

        if (resultado.Succeeded)
        {
            return LocalRedirect(destino);
        }

        if (resultado.RequiresTwoFactor)
        {
            return RedirectToPage("./LoginWith2fa", new { ReturnUrl = destino, RememberMe = Input.Recordarme });
        }

        ModelState.AddModelError(string.Empty, UiText.Translate(resultado.IsLockedOut
            ? "Your account is temporarily locked. Please try again later."
            : "The email address or password is incorrect."));
        return Page();
    }

    public sealed class Credenciales
    {
        [Required(ErrorMessage = "Enter your email address.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [Display(Name = "Email address")]
        public string Correo { get; set; } = "";

        [Required(ErrorMessage = "Enter your password.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Contrasena { get; set; } = "";

        [Display(Name = "Remember me")]
        public bool Recordarme { get; set; }
    }
}
