

namespace OnlineBookstore.Services;

public sealed class CompraProxy(CompraService servicioReal, ILogger<CompraProxy> logger) : ICompraService
{
    public Task<long> ComprarAsync(long clienteId, long libroId, int cantidad, bool simularFallo,
        CancellationToken cancellationToken)
    {
        // The proxy records the attempt before delegating, even if it ends in rollback.
        logger.LogInformation(
            "Proxy intercepted purchase attempt at {FechaUtc:O}. Customer {ClienteId}, book {LibroId}, quantity {Cantidad}",
            DateTimeOffset.UtcNow, clienteId, libroId, cantidad);

        return servicioReal.ComprarAsync(clienteId, libroId, cantidad, simularFallo, cancellationToken);
    }
}
