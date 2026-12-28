using System.Reflection;
using Dapper;
using Npgsql;

namespace SafePaw.Web.Data;

/// <summary>Aplica en orden los .sql de Data/Migrations que falten.</summary>
internal static class Migrator
{
    private const long LockKey = 7_233_729;

    public static async Task RunAsync(NpgsqlDataSource db)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        // Si arrancan dos servidores a la vez, el segundo espera y encuentra el trabajo hecho.
        await connection.ExecuteAsync("select pg_advisory_xact_lock(@LockKey)", new { LockKey }, transaction);
        await connection.ExecuteAsync(
            "create table if not exists schema_migrations (name text primary key, applied_at timestamptz not null default now())",
            transaction: transaction);

        var applied = (await connection.QueryAsync<string>(
            "select name from schema_migrations", transaction: transaction)).ToHashSet();

        var assembly = Assembly.GetExecutingAssembly();
        var pending = assembly.GetManifestResourceNames()
            .Where(name => name.EndsWith(".sql", StringComparison.Ordinal) && !applied.Contains(name))
            .Order(StringComparer.Ordinal);

        foreach (var name in pending)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
            await connection.ExecuteAsync(await reader.ReadToEndAsync(), transaction: transaction);
            await connection.ExecuteAsync(
                "insert into schema_migrations (name) values (@name)", new { name }, transaction);
        }

        await transaction.CommitAsync();
    }
}
