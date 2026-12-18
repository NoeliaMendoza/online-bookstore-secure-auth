using Microsoft.AspNetCore.Localization;
using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OnlineBookstore.Models;

namespace OnlineBookstore.Controllers;

public class HomeController : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SetLanguage(string culture, string? returnUrl)
    {
        if (culture is not ("en-US" or "es-EC")) return BadRequest();
        Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en-US", culture)),
            new CookieOptions { HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax,
                IsEssential = true, Expires = DateTimeOffset.UtcNow.AddYears(1) });
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? statusCode)
    {
        Response.StatusCode = statusCode ?? 500;
        return View(new ErrorViewModel { StatusCode = Response.StatusCode, RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
