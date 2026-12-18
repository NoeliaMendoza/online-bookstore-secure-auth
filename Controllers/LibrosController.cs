using Microsoft.AspNetCore.Authorization;
using OnlineBookstore.Infraestructura;
using Microsoft.AspNetCore.Mvc;
using OnlineBookstore.Data;
using OnlineBookstore.Models;

namespace OnlineBookstore.Controllers;

public sealed class LibrosController(ICatalogoLibros catalogo, IEdicionLibros edicion) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(long pagina, string? q, CancellationToken cancellationToken)
    {
        return View(await catalogo.ListarPaginaAsync(pagina, q, cancellationToken));
    }

    [HttpGet]
    [Authorize(Roles = AdministracionCuentas.Rol)]
    public IActionResult Crear() => View(new LibroNuevoFormulario { Stock = 0 });

    [Authorize(Roles = AdministracionCuentas.Rol)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Crear(LibroNuevoFormulario libro, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(libro);
        }

        var id = await edicion.CrearAsync(libro, cancellationToken);
        TempData["Mensaje"] = UiText.T("Book added successfully.", "Libro añadido correctamente.");
        return RedirectToAction(nameof(Index), new { q = id });
    }

    [HttpGet]
    [Authorize(Roles = AdministracionCuentas.Rol)]
    public async Task<IActionResult> Editar(long id, CancellationToken cancellationToken)
    {
        var libro = await edicion.BuscarAsync(id, cancellationToken);
        return libro is null ? NotFound() : View(libro);
    }

    [Authorize(Roles = AdministracionCuentas.Rol)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Editar(long id, LibroFormulario libro, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return View(libro);
        }

        if (!await edicion.ActualizarAsync(id, libro, cancellationToken))
        {
            return NotFound();
        }

        TempData["Mensaje"] = UiText.T("Book updated successfully.", "Libro actualizado correctamente.");
        return RedirectToAction(nameof(Index), new { q = id });
    }

    [Authorize(Roles = AdministracionCuentas.Rol)]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Desactivar(long id, long pagina, string? q, CancellationToken cancellationToken)
    {
        if (!await edicion.DesactivarAsync(id, cancellationToken))
        {
            return NotFound();
        }

        TempData["Mensaje"] = UiText.T("Book deactivated successfully.", "Libro desactivado correctamente.");
        return RedirectToAction(nameof(Index), new { pagina, q });
    }
}
