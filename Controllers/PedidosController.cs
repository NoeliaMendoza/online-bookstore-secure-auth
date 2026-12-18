using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;
using OnlineBookstore.Models;

namespace OnlineBookstore.Controllers;

[Authorize]
public sealed class PedidosController(PedidosPostgres pedidos, CustomerAccounts accounts, UserManager<IdentityUser> users) : Controller
{
    private bool IsAdministrator => User.IsInRole(AdministracionCuentas.Rol);

    [HttpGet]
    public async Task<IActionResult> Index(int pagina, long? pedidoId, CancellationToken cancellationToken)
    {
        if (IsAdministrator) return View(await pedidos.ListarAsync(pagina, pedidoId, cancellationToken));
        var userId = users.GetUserId(User);
        var customerId = userId is null ? null : await accounts.FindIdAsync(userId, cancellationToken);
        if (customerId is null) return View(new PaginaPedidos([], 1, false, pedidoId));
        return View(await pedidos.ListarAsync(pagina, pedidoId, cancellationToken, customerId));
    }

    [HttpGet]
    public async Task<IActionResult> Detalle(long id, CancellationToken cancellationToken)
    {
        long? customerId = null;
        if (!IsAdministrator)
        {
            var userId = users.GetUserId(User);
            customerId = userId is null ? null : await accounts.FindIdAsync(userId, cancellationToken);
            if (customerId is null) return NotFound();
        }
        var detalle = await pedidos.DetalleAsync(id, cancellationToken, customerId);
        return detalle is null ? NotFound() : View(detalle);
    }
}
