using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;
using OnlineBookstore.Models;

namespace OnlineBookstore.Controllers;

[ApiController]
[Route("api/secure")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SecureApiController(PedidosPostgres orders) : ControllerBase
{
    [HttpGet("profile")]
    [Authorize(Policy = TokenAuthentication.ProfilePolicy)]
    public IActionResult Profile() => Ok(new
    {
        subject = User.FindFirst("sub")?.Value,
        issuer = User.FindFirst("iss")?.Value,
        scopes = User.FindFirst("scope")?.Value,
        permissions = User.FindAll("permissions").Select(claim => claim.Value),
        message = UiText.T("Access token validated by the bookstore API.", "Token de acceso validado por la API de la librería.")
    });

    [HttpGet("orders")]
    [Authorize(Policy = TokenAuthentication.OrdersPolicy)]
    public async Task<IActionResult> Orders(CancellationToken cancellationToken)
    {
        var page = await orders.ListarAsync(1, null, cancellationToken);
        return Ok(page.Pedidos.Select(order => new
        {
            orderId = order.Id, status = OrderStatus.Describe(order.Estado).Label, units = order.Unidades, total = order.Total
        }));
    }
}
