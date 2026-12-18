using Microsoft.AspNetCore.Authorization;
using OnlineBookstore.Infraestructura;
using Microsoft.AspNetCore.Mvc;
using OnlineBookstore.Data;
using OnlineBookstore.Models;

namespace OnlineBookstore.Controllers;

[ApiController]
[Route("api/libros")]
public sealed class LibrosApiController(ICatalogoLibros catalogo, IEdicionLibros edicion) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = TokenAuthentication.ManageCatalogPolicy)]
    public async Task<IActionResult> Crear(LibroNuevoFormulario solicitud, CancellationToken cancellationToken)
    {
        var id = await edicion.CrearAsync(solicitud, cancellationToken);
        return CreatedAtAction(nameof(Consultar), new { id }, new { libroId = id });
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Consultar(long id, CancellationToken cancellationToken)
    {
        var libro = await catalogo.BuscarActivoAsync(id, cancellationToken);
        return libro is null ? NotFound() : Ok(libro);
    }
}
