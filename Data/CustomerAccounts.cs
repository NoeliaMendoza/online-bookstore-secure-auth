using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace OnlineBookstore.Data;

public sealed class CustomerAccounts(NpgsqlDataSource dataSource)
{
    public async Task<long?> FindIdAsync(string userId, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT customer_id FROM public.customer_accounts WHERE user_id = $1");
        command.Parameters.Add(new NpgsqlParameter { Value = userId });
        return (long?)await command.ExecuteScalarAsync(cancellationToken);
    }

    public async Task<bool> LinkExistingAsync(string userId, long customerId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using var accountLock = new NpgsqlCommand("""SELECT "Id" FROM public."AspNetUsers" WHERE "Id" = $1 FOR UPDATE""", connection, transaction);
        accountLock.Parameters.Add(new NpgsqlParameter { Value = userId });
        if (await accountLock.ExecuteScalarAsync(cancellationToken) is null) return false;
        await using var command = new NpgsqlCommand("""
            INSERT INTO public.customer_accounts (user_id, customer_id)
            SELECT $1, $2 WHERE EXISTS (SELECT 1 FROM public.clientes WHERE cliente_id = $2)
            ON CONFLICT DO NOTHING
            """, connection, transaction);
        command.Parameters.Add(new NpgsqlParameter { Value = userId });
        command.Parameters.Add(new NpgsqlParameter { Value = customerId });
        var linked = await command.ExecuteNonQueryAsync(cancellationToken) == 1;
        await transaction.CommitAsync(cancellationToken);
        return linked;
    }

    public async Task<long?> GetOrCreateAsync(IdentityUser account, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(account.Email) || account.Email.Length > 255) return null;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // Serialize creation for the same authenticated account.
        await using var accountLock = new NpgsqlCommand("""SELECT "Id" FROM public."AspNetUsers" WHERE "Id" = $1 FOR UPDATE""", connection, transaction);
        accountLock.Parameters.Add(new NpgsqlParameter { Value = account.Id });
        if (await accountLock.ExecuteScalarAsync(cancellationToken) is null) return null;

        await using var existing = new NpgsqlCommand("SELECT customer_id FROM public.customer_accounts WHERE user_id = $1", connection, transaction);
        existing.Parameters.Add(new NpgsqlParameter { Value = account.Id });
        if (await existing.ExecuteScalarAsync(cancellationToken) is long linkedId)
        {
            await transaction.CommitAsync(cancellationToken);
            return linkedId;
        }

        // A matching email does not authorize access to a pre-existing customer account.
        await using var customer = new NpgsqlCommand("""
            INSERT INTO public.clientes (nombre, email) VALUES ($1, $2)
            ON CONFLICT (email) DO NOTHING RETURNING cliente_id
            """, connection, transaction);
        var name = account.UserName ?? account.Email;
        customer.Parameters.Add(new NpgsqlParameter { Value = name.Length > 100 ? name[..100] : name });
        customer.Parameters.Add(new NpgsqlParameter { Value = account.Email });
        if (await customer.ExecuteScalarAsync(cancellationToken) is not long customerId) return null;

        await using var link = new NpgsqlCommand("INSERT INTO public.customer_accounts (user_id, customer_id) VALUES ($1, $2)", connection, transaction);
        link.Parameters.Add(new NpgsqlParameter { Value = account.Id });
        link.Parameters.Add(new NpgsqlParameter { Value = customerId });
        await link.ExecuteNonQueryAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return customerId;
    }
}
