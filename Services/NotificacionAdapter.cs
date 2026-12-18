namespace OnlineBookstore.Services;

public sealed class NotificacionAdapter(
    IProveedorMensajes proveedor, CircuitoNotificaciones circuito, ILogger<NotificacionAdapter> logger) : INotificadorCompra
{
    public Task EnviarConfirmacionAsync(CompraConfirmada compra)
    {
        // The adapter maps the purchase event to the provider arguments.
        var destinatario = $"cliente-{compra.ClienteId}";
        var asunto = $"Order #{compra.PedidoId} confirmation";
        var mensaje = $"Confirmed {compra.Cantidad} unit(s) of book #{compra.LibroId}.";
        logger.LogInformation("Adapter mapped purchase {PedidoId} to the provider format", compra.PedidoId);
        // The purchase is committed. Delivery is attempted even if the HTTP client disconnects.
        return EnviarAsync(destinatario, asunto, mensaje, CancellationToken.None);
    }

    public Task EnviarPruebaAsync(CancellationToken cancellationToken) =>
        EnviarAsync("cliente-demo", "Circuit test", "Demonstration message.", cancellationToken);

    private Task EnviarAsync(string destinatario, string asunto, string mensaje, CancellationToken cancellationToken) =>
        circuito.EjecutarAsync(() => proveedor.SendMessageAsync(destinatario, asunto, mensaje, cancellationToken));
}
