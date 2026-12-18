namespace OnlineBookstore.Services;

public interface ICompraService
{
    Task<long> ComprarAsync(long clienteId, long libroId, int cantidad, bool simularFallo,
        CancellationToken cancellationToken);
}

public enum MotivoRechazoCompra
{
    CantidadInvalida,
    ClienteInexistente,
    LibroInexistente,
    LibroInactivo,
    StockInsuficiente,
    FalloSimulado
}

public sealed class ReversionCompraNoConfirmadaException(Exception causa)
    : Exception("The purchase rollback could not be verified.", causa);

public sealed class CompraRechazadaException(MotivoRechazoCompra motivo, string mensaje, long? pedidoId = null)
    : Exception(mensaje)
{
    public MotivoRechazoCompra Motivo { get; } = motivo;
    public long? PedidoId { get; } = pedidoId;
}
