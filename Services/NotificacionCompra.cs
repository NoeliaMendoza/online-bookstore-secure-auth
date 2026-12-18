namespace OnlineBookstore.Services;

public sealed class NotificacionCompra(
    INotificadorCompra notificador, ILogger<NotificacionCompra> logger) : IObservadorCompra
{
    public async Task NotificarAsync(CompraConfirmada compra)
    {
        await notificador.EnviarConfirmacionAsync(compra);
        logger.LogInformation("Notification observer: confirmation sent for order {PedidoId}", compra.PedidoId);
    }
}
