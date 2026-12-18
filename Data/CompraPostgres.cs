using OnlineBookstore.Infraestructura;
using Npgsql;
using OnlineBookstore.Services;

namespace OnlineBookstore.Data;

public sealed class CompraPostgres(NpgsqlDataSource dataSource, ILogger<CompraPostgres> logger) : ICompraTransaccional
{
    public async Task<long> ComprarAsync(long clienteId, long libroId, int cantidad, bool simularFallo,
        CancellationToken cancellationToken)
    {
        if (cantidad <= 0)
        {
            throw new CompraRechazadaException(MotivoRechazoCompra.CantidadInvalida, "Quantity must be greater than zero.");
        }

        // All three writes share a connection and transaction.
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(
            System.Data.IsolationLevel.ReadCommitted, cancellationToken);
        long? pedidoId = null;

        try
        {
            // INSERT ... SELECT creates the order only if the customer exists.
            // RETURNING provides the ID used to insert the order detail.
            await using var pedido = CrearComando("""
                INSERT INTO public.pedidos (cliente_id)
                SELECT cliente_id FROM public.clientes WHERE cliente_id = $1
                RETURNING pedido_id
                """, clienteId);
            if (await pedido.ExecuteScalarAsync(cancellationToken) is not long id)
            {
                throw new CompraRechazadaException(MotivoRechazoCompra.ClienteInexistente, "The selected customer does not exist.");
            }
            pedidoId = id;

            // $1 is the quantity and $2 is the book ID. Checking and decrementing in the
            // same UPDATE prevents two purchases from consuming the same inventory.
            // Under READ COMMITTED, if another purchase modifies the row, PostgreSQL waits
            // and re-evaluates the stock condition.
            await using var descuento = CrearComando("""
                UPDATE public.libros
                SET stock = stock - $1
                WHERE libro_id = $2 AND activo AND stock >= $1
                RETURNING precio
                """, cantidad, libroId);
            // If UPDATE affects zero rows, RETURNING does not provide a price.
            if (await descuento.ExecuteScalarAsync(cancellationToken) is not decimal precio)
            {
                // If the decrement fails, distinguish a nonexistent ID from unavailable stock.
                await using var disponibilidad = CrearComando(
                    "SELECT activo FROM public.libros WHERE libro_id = $1", libroId);
                var motivo = await disponibilidad.ExecuteScalarAsync(cancellationToken) switch
                {
                    true => MotivoRechazoCompra.StockInsuficiente,
                    false => MotivoRechazoCompra.LibroInactivo,
                    _ => MotivoRechazoCompra.LibroInexistente
                };
                var mensaje = motivo == MotivoRechazoCompra.LibroInexistente
                    ? "The selected book does not exist."
                    : "The book is unavailable or has insufficient stock.";
                throw new CompraRechazadaException(motivo, mensaje, id);
            }

            // The order detail stores the purchase price so that order history
            // preserves the amount even if the catalog price changes.
            await using var detalle = CrearComando("""
                INSERT INTO public.detalle_pedido (pedido_id, libro_id, cantidad, precio_unitario)
                VALUES ($1, $2, $3, $4)
                """, id, libroId, cantidad, precio);
            await detalle.ExecuteNonQueryAsync(cancellationToken);

            // Triggers the failure after all three writes and before commit.
            if (simularFallo)
            {
                throw new CompraRechazadaException(
                    MotivoRechazoCompra.FalloSimulado, UiText.T($"Simulated failure before confirming order #{id}. ROLLBACK completed.", $"Fallo simulado antes de confirmar el pedido #{id}. ROLLBACK completado."), id);
            }

        }
        catch (Exception errorCompra)
        {
            try
            {
                // Attempts rollback even if the HTTP request has been canceled.
                await transaction.RollbackAsync(CancellationToken.None);
                logger.LogInformation("Purchase ROLLBACK. Order {PedidoId}", pedidoId);
            }
            catch (Exception errorRollback)
            {
                logger.LogWarning(errorRollback,
                    "ROLLBACK could not be confirmed for order {PedidoId}. Original error: {TipoError}",
                    pedidoId, errorCompra.GetType().Name);

                // Avoids reporting a confirmed rollback when the connection was lost.
                if (errorCompra is CompraRechazadaException)
                {
                    throw new ReversionCompraNoConfirmadaException(errorRollback);
                }
            }

            throw;
        }

        // The order is returned to the service only after the writes are committed.
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("COMMIT for order {PedidoId}", pedidoId);
        return pedidoId.Value;

        NpgsqlCommand CrearComando(string sql, params object[] valores)
        {
            // Parameters are added in positional order, corresponding to $1, $2, etc.
            var command = new NpgsqlCommand(sql, connection, transaction);
            foreach (var valor in valores)
            {
                command.Parameters.Add(new NpgsqlParameter { Value = valor });
            }
            return command;
        }
    }
}
