using Npgsql;
using NpgsqlTypes;
using OnlineBookstore.Models;

namespace OnlineBookstore.Data;

public sealed class CatalogoLibrosPostgres(NpgsqlDataSource dataSource) : ICatalogoLibros, IEdicionLibros
{
    public async Task<IReadOnlyList<LibroCatalogo>> ListarAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT libro_id, titulo, autor, precio, stock
            FROM public.libros
            WHERE activo
            ORDER BY titulo, libro_id
            """);
        return await LeerLibrosAsync(command, cancellationToken);
    }

    public async Task<LibroCatalogo?> BuscarActivoAsync(long id, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT libro_id, titulo, autor, precio, stock
            FROM public.libros
            WHERE libro_id = $1 AND activo
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        var libros = await LeerLibrosAsync(command, cancellationToken);
        return libros.SingleOrDefault();
    }

    public async Task<PaginaLibros> ListarPaginaAsync(long pagina, string? busqueda, CancellationToken cancellationToken)
    {
        const int librosPorPagina = 10;
        const string filtro = """
            activo AND ($1 = '' OR libro_id = $2 OR
            ($2 IS NULL AND (strpos(lower(titulo), lower($1)) > 0 OR strpos(lower(autor), lower($1)) > 0)))
            """;
        busqueda = string.IsNullOrWhiteSpace(busqueda) ? null : busqueda.Trim();
        long? idBuscado = long.TryParse(busqueda, out var id) ? id : null;

        void AgregarFiltro(NpgsqlCommand sql)
        {
            sql.Parameters.Add(new NpgsqlParameter { Value = busqueda ?? "" });
            sql.Parameters.Add(new NpgsqlParameter
            {
                NpgsqlDbType = NpgsqlDbType.Bigint,
                Value = (object?)idBuscado ?? DBNull.Value
            });
        }
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        // The count and the page query the same catalog snapshot.
        await using var transaction = await connection.BeginTransactionAsync(
            System.Data.IsolationLevel.RepeatableRead, cancellationToken);
        await using var conteo = new NpgsqlCommand(
            $"SELECT count(*) FROM public.libros WHERE {filtro}", connection, transaction);
        AgregarFiltro(conteo);
        var total = (long)(await conteo.ExecuteScalarAsync(cancellationToken))!;
        var totalPaginas = total / librosPorPagina + (total % librosPorPagina == 0 ? 0 : 1);
        pagina = Math.Clamp(pagina, 1, Math.Max(1, totalPaginas));

        await using var command = new NpgsqlCommand($"""
            SELECT libro_id, titulo, autor, precio, stock
            FROM public.libros
            WHERE {filtro}
            ORDER BY titulo, libro_id
            LIMIT $3 OFFSET $4
            """, connection, transaction);
        AgregarFiltro(command);
        command.Parameters.Add(new NpgsqlParameter { Value = librosPorPagina });
        command.Parameters.Add(new NpgsqlParameter { Value = (pagina - 1) * librosPorPagina });
        var libros = await LeerLibrosAsync(command, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new PaginaLibros(libros, pagina, totalPaginas, total, busqueda);
    }

    private static async Task<IReadOnlyList<LibroCatalogo>> LeerLibrosAsync(
        NpgsqlCommand command, CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var libros = new List<LibroCatalogo>();
        while (await reader.ReadAsync(cancellationToken))
        {
            libros.Add(new LibroCatalogo(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetDecimal(3),
                reader.GetInt32(4)));
        }

        return libros;
    }

    public async Task<LibroFormulario?> BuscarAsync(long id, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            SELECT titulo, autor, precio
            FROM public.libros
            WHERE libro_id = $1 AND activo
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new LibroFormulario
        {
            Titulo = reader.GetString(0),
            Autor = reader.GetString(1),
            Precio = reader.GetDecimal(2)
        };
    }

    public async Task<long> CrearAsync(LibroNuevoFormulario libro, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            INSERT INTO public.libros (titulo, autor, precio, stock, isbn)
            VALUES ($1, $2, $3, $4, $5)
            RETURNING libro_id
            """);
        AgregarDatosEditoriales(command, libro);
        command.Parameters.Add(new NpgsqlParameter { Value = libro.Stock.GetValueOrDefault() });
        // PostgreSQL enforces uniqueness even across concurrent inserts.
        command.Parameters.Add(new NpgsqlParameter
        {
            NpgsqlDbType = NpgsqlDbType.Varchar,
            Value = string.IsNullOrEmpty(libro.Isbn) ? DBNull.Value : libro.Isbn.ToUpperInvariant()
        });
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public async Task<bool> ActualizarAsync(long id, LibroFormulario libro, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE public.libros
            SET titulo = $1, autor = $2, precio = $3
            WHERE libro_id = $4 AND activo
            """);
        AgregarDatosEditoriales(command, libro);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    // Logical deletion removes the book from the catalog and preserves order references.
    public async Task<bool> DesactivarAsync(long id, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("""
            UPDATE public.libros
            SET activo = false
            WHERE libro_id = $1 AND activo
            """);
        command.Parameters.Add(new NpgsqlParameter { Value = id });
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    private static void AgregarDatosEditoriales(NpgsqlCommand command, LibroFormulario libro)
    {
        command.Parameters.Add(new NpgsqlParameter { Value = libro.Titulo.Trim() });
        command.Parameters.Add(new NpgsqlParameter { Value = libro.Autor.Trim() });
        command.Parameters.Add(new NpgsqlParameter { Value = libro.Precio.GetValueOrDefault() });
    }
}
