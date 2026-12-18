using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using OnlineBookstore.Data;
using OnlineBookstore.Infraestructura;
using OnlineBookstore.Models;
using OnlineBookstore.Services;

namespace OnlineBookstore.Controllers;

[ApiController]
[Route("api/compras")]
[EnableRateLimiting(ManejoErroresHttp.PoliticaLimiteCompras)]
public sealed class ComprasApiController(
    ICompraService compras, PedidosPostgres pedidos, IWebHostEnvironment ambiente) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = TokenAuthentication.ManageOrdersPolicy)]
    public async Task<IActionResult> Crear(CrearCompraApi solicitud, CancellationToken cancellationToken)
    {
        if (solicitud.SimularFallo && !ambiente.IsDevelopment())
        {
            return BadRequest();
        }

        var id = await compras.ComprarAsync(solicitud.ClienteId!.Value, solicitud.LibroId!.Value,
            solicitud.Cantidad!.Value, solicitud.SimularFallo, cancellationToken);

        return CreatedAtAction(nameof(Consultar), new { id }, new { pedidoId = id });
    }

    [HttpGet("{id:long}")]
    [Authorize(Policy = TokenAuthentication.OrdersPolicy)]
    public async Task<IActionResult> Consultar(long id, CancellationToken cancellationToken)
    {
        var detalle = await pedidos.DetalleAsync(id, cancellationToken);
        if (detalle is null)
        {
            return NotFound();
        }

        var pedido = detalle.Pedido;
        return Ok(new { pedidoId = pedido.Id, pedido.Estado, pedido.Unidades, pedido.Total });
    }
}
