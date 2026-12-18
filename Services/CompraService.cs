namespace OnlineBookstore.Services;

public sealed class CompraService(
    ICompraTransaccional transaccion,
    IEnumerable<IObservadorCompra> observadores,
    ILogger<CompraService> logger) : ICompraService
{
    public async Task<long> ComprarAsync(long clienteId, long libroId, int cantidad, bool simularFallo,
        CancellationToken cancellationToken)
    {
        // The transactional contract returns the ID only after commit.
        // If rollback occurs, the exception prevents publication of CompraConfirmada.
        var pedidoId = await transaccion.ComprarAsync(clienteId, libroId, cantidad, simularFallo, cancellationToken);
        var compra = new CompraConfirmada(pedidoId, clienteId, libroId, cantidad);

        // The observer pattern allows subscribers to be added through dependency injection.
        foreach (var observador in observadores)
        {
            try
            {
                await observador.NotificarAsync(compra);
            }
            catch (Exception ex)
            {
                // The order is already committed. Delivery failure allows execution to continue
                // with the remaining observers.
                logger.LogError(ex, "Observer {Observador} failed after confirming order {PedidoId}",
                    observador.GetType().Name, pedidoId);
            }
        }

        return pedidoId;
    }
}
