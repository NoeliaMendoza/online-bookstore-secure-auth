using Npgsql;
using NpgsqlTypes;
using OnlineBookstore.Models;

namespace OnlineBookstore.Data;

public sealed class PedidosPostgres(NpgsqlDataSource dataSource)
{
    private const int TamanoPagina = 12;

    public async Task<PaginaPedidos> ListarAsync(int pagina, long? id, CancellationToken cancellationToken, long? customerId = null)
    {
        pagina = id.HasValue ? 1 : Math.Max(1, pagina);
        var pedidos = await ConsultarAsync(id, pagina, cancellationToken, customerId);
        return new PaginaPedidos(pedidos.Take(TamanoPagina).ToArray(), pagina,
            pedidos.Count > TamanoPagina, id);
    }

    public async Task<PedidoDetalle?> DetalleAsync(long id, CancellationToken cancellationToken, long? customerId = null)
    {
        var pedidos = await ConsultarAsync(id, 1, cancellationToken, customerId);
        if (pedidos.Count == 0)
        {
            return null;
        }

        await using var command = dataSource.CreateCommand("""
            SELECT l.libro_id, l.titulo, d.cantidad, d.precio_unitario
            FROM public.detalle_pedido d
            JOIN public.libros l USING (libro_id)
            WHERE d.pedido_id = $1
            ORDER BY d.detalle_id
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var lineas = new List<LineaPedido>();
        while (await reader.ReadAsync(cancellationToken))
        {
            lineas.Add(new LineaPedido(reader.GetInt64(0), reader.GetString(1),
                reader.GetInt32(2), reader.GetDecimal(3)));
        }

        return new PedidoDetalle(pedidos[0], lineas);
    }

    private async Task<List<PedidoResumen>> ConsultarAsync(long? id, int pagina, CancellationToken cancellationToken, long? customerId)
    {
        await using var command = dataSource.CreateCommand("""
            WITH seleccion AS (
                SELECT pedido_id, cliente_id, fecha_pedido, estado
                FROM public.pedidos
                WHERE ($1 IS NULL OR pedido_id = $1) AND ($4 IS NULL OR cliente_id = $4)
                ORDER BY pedido_id DESC
                LIMIT $2 OFFSET $3
            )
            SELECT p.pedido_id, c.nombre, p.fecha_pedido, p.estado,
                   COALESCE(sum(d.cantidad), 0), COALESCE(sum(d.cantidad * d.precio_unitario), 0)
            FROM seleccion p
            JOIN public.clientes c USING (cliente_id)
            LEFT JOIN public.detalle_pedido d USING (pedido_id)
            GROUP BY p.pedido_id, c.nombre, p.fecha_pedido, p.estado
            ORDER BY p.pedido_id DESC
            """);
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = (object?)id ?? DBNull.Value });
        command.Parameters.Add(new NpgsqlParameter { Value = TamanoPagina + 1 });
        command.Parameters.Add(new NpgsqlParameter { Value = ((long)pagina - 1) * TamanoPagina });
        command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Bigint, Value = (object?)customerId ?? DBNull.Value });

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var pedidos = new List<PedidoResumen>();
        while (await reader.ReadAsync(cancellationToken))
        {
            pedidos.Add(new PedidoResumen(reader.GetInt64(0), reader.GetString(1), reader.GetDateTime(2),
                reader.GetString(3), reader.GetInt64(4), reader.GetDecimal(5)));
        }

        return pedidos;
    }
}
