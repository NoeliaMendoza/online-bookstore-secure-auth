using OnlineBookstore.Infraestructura;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace OnlineBookstore.Areas.Identity.Pages.Account;

public sealed class RegisterModel(UserManager<IdentityUser> userManager, SignInManager<IdentityUser> signInManager) : PageModel
{
    [BindProperty]
    public DatosRegistro Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var correo = Input.Correo.Trim();
        var usuario = new IdentityUser { UserName = correo, Email = correo };
        var resultado = await userManager.CreateAsync(usuario, Input.Contrasena);
        if (!resultado.Succeeded)
        {
            foreach (var error in resultado.Errors)
            {
                ModelState.AddModelError(string.Empty, UiText.Translate(error.Code switch
                {
                    "DuplicateEmail" or "DuplicateUserName" => "This email is already associated with an account.",
                    "InvalidEmail" or "InvalidUserName" => "The email address is invalid.",
                    "PasswordTooShort" => "The password must be at least 6 characters long.",
                    "PasswordRequiresNonAlphanumeric" => "Include a symbol in the password.",
                    "PasswordRequiresDigit" => "Include a number in the password.",
                    "PasswordRequiresLower" => "Include a lowercase letter in the password.",
                    "PasswordRequiresUpper" => "Include an uppercase letter in the password.",
                    _ => "The account could not be created. Check your information and try again."
                }));
            }
            return Page();
        }

        // Identity checks sign-in requirements before establishing a session.
        if (!await signInManager.CanSignInAsync(usuario))
        {
            return LocalRedirect(Url.Page("./Login")!);
        }

        await signInManager.SignInAsync(usuario, isPersistent: false);
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : Url.Content("~/"));
    }

    public sealed class DatosRegistro
    {
        [Required(ErrorMessage = "Enter your email address.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(256, ErrorMessage = "The email address can contain up to 256 characters.")]
        [Display(Name = "Email address")]
        public string Correo { get; set; } = "";

        [Required(ErrorMessage = "Enter a password.")]
        [DataType(DataType.Password)]
        [Display(Name = "Password")]
        public string Contrasena { get; set; } = "";

        [Required(ErrorMessage = "Confirm your password.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Contrasena), ErrorMessage = "The passwords do not match.")]
        [Display(Name = "Confirm password")]
        public string ConfirmarContrasena { get; set; } = "";
    }
}
