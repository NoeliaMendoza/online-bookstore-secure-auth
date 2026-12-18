namespace OnlineBookstore.Services;

public sealed class NotificadorConsola(ILogger<NotificadorConsola> logger) : INotificadorCompra
{
    public Task EnviarConfirmacionAsync(CompraConfirmada compra)
    {
        logger.LogInformation(
            "Console notifier: purchase confirmed for customer {ClienteId}, order {PedidoId}, book {LibroId}, quantity {Cantidad}",
            compra.ClienteId, compra.PedidoId, compra.LibroId, compra.Cantidad);
        return Task.CompletedTask;
    }
}
