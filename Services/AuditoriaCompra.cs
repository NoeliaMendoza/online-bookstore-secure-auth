namespace OnlineBookstore.Services;

public sealed class AuditoriaCompra(ILogger<AuditoriaCompra> logger) : IObservadorCompra
{
    public Task NotificarAsync(CompraConfirmada compra)
    {
        logger.LogInformation(
            "Audit observer: order {PedidoId}, customer {ClienteId}, book {LibroId}, quantity {Cantidad}",
            compra.PedidoId, compra.ClienteId, compra.LibroId, compra.Cantidad);
        return Task.CompletedTask;
    }
}
