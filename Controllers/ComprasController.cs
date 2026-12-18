using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;
using OnlineBookstore.Models;
using OnlineBookstore.Services;

namespace OnlineBookstore.Controllers;

[Authorize]
public sealed class ComprasController(
    ClientesPostgres clientes, ICatalogoLibros catalogo, ICompraService compras,
    IWebHostEnvironment ambiente, UserManager<IdentityUser> users, CustomerAccounts accounts) : Controller
{
    private bool IsAdministrator => User.IsInRole(AdministracionCuentas.Rol);

    [HttpGet]
    public async Task<IActionResult> Index(long? libroId, CancellationToken cancellationToken)
    {
        return await MostrarFormularioAsync(new CompraFormulario { LibroId = libroId }, cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(CompraFormulario formulario, CancellationToken cancellationToken)
    {
        if (!IsAdministrator)
        {
            // Regular accounts cannot select or impersonate another customer.
            ModelState.Remove(nameof(CompraFormulario.ClienteId));
            formulario.ClienteId = null;
            formulario.SimularFallo = false;
        }
        if (!ModelState.IsValid) return await MostrarFormularioAsync(formulario, cancellationToken);

        if (!IsAdministrator)
        {
            var user = await users.GetUserAsync(User);
            if (user is null) return Challenge();
            formulario.ClienteId = await accounts.GetOrCreateAsync(user, cancellationToken);
            if (!formulario.ClienteId.HasValue)
            {
                ModelState.AddModelError(string.Empty, UiText.T("Your email is already associated with a customer record. Contact an administrator to link your account.", "Tu correo ya está asociado a un registro de cliente. Contacta a un administrador para vincular tu cuenta."));
                return await MostrarFormularioAsync(formulario, cancellationToken);
            }
        }
        try
        {
            var id = await compras.ComprarAsync(formulario.ClienteId!.Value, formulario.LibroId!.Value,
                formulario.Cantidad, IsAdministrator && ambiente.IsDevelopment() && formulario.SimularFallo, cancellationToken);
            TempData["MensajeCompra"] = UiText.T($"Order #{id} confirmed. COMMIT successful.", $"Pedido #{id} confirmado. COMMIT exitoso.");
            TempData["PedidoConfirmadoId"] = id.ToString();
            return RedirectToAction(nameof(Index));
        }
        catch (CompraRechazadaException ex)
        {
            ModelState.AddModelError(string.Empty, UiText.Translate(ex.Message));
        }
        return await MostrarFormularioAsync(formulario, cancellationToken);
    }

    private async Task<IActionResult> MostrarFormularioAsync(CompraFormulario formulario, CancellationToken cancellationToken)
    {
        ViewBag.IsAdministrator = IsAdministrator;
        if (IsAdministrator) ViewBag.Clientes = await clientes.ListarAsync(cancellationToken);
        ViewBag.AccountName = User.Identity?.Name;
        var libros = await catalogo.ListarAsync(cancellationToken);
        ViewBag.DatosLibros = libros.ToDictionary(libro => libro.Id, libro => new { libro.Titulo, libro.Precio, libro.Stock });
        ViewBag.Libros = libros.Select(libro => new SelectListItem(
            $"{libro.Titulo} (#{libro.Id}, {UiText.T("stock", "existencias")} {libro.Stock})", libro.Id.ToString())).ToArray();
        ViewBag.PermitirFallo = IsAdministrator && ambiente.IsDevelopment();
        return View("Index", formulario);
    }
}
