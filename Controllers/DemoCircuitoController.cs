using Microsoft.AspNetCore.Authorization;
using OnlineBookstore.Infraestructura;
using Microsoft.AspNetCore.Mvc;
using OnlineBookstore.Services;

namespace OnlineBookstore.Controllers;

[Authorize(Roles = AdministracionCuentas.Rol)]
public sealed class DemoCircuitoController(
    IWebHostEnvironment ambiente,
    ProveedorMensajesSimulado proveedor,
    NotificacionAdapter adaptador,
    IConfiguration configuracion,
    CircuitoNotificaciones circuito) : Controller
{
    private bool ProveedorHttp => !string.IsNullOrWhiteSpace(configuracion["Proveedor:Url"]);

    [HttpGet]
    public IActionResult Index()
    {
        if (!ambiente.IsDevelopment())
        {
            return NotFound();
        }

        ViewBag.Estado = circuito.Estado;
        ViewBag.Fallando = proveedor.Fallando;
        ViewBag.ProveedorHttp = ProveedorHttp;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Configurar(bool fallando)
    {
        if (!ambiente.IsDevelopment() || ProveedorHttp)
        {
            return NotFound();
        }

        proveedor.Fallando = fallando;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Probar(CancellationToken cancellationToken)
    {
        if (!ambiente.IsDevelopment())
        {
            return NotFound();
        }

        try
        {
            await adaptador.EnviarPruebaAsync(cancellationToken);
            TempData["ResultadoCircuito"] = UiText.Translate("The provider received the test message.");
        }
        catch (Exception ex) when (ex is CircuitoAbiertoException or FalloProveedorException)
        {
            TempData["ResultadoCircuito"] = UiText.Translate(ex.Message);
        }

        return RedirectToAction(nameof(Index));
    }
}
