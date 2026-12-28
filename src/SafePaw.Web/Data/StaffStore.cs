using Dapper;
using Microsoft.AspNetCore.Identity;
using Npgsql;

namespace SafePaw.Web.Data;

public sealed class StaffStore(NpgsqlDataSource db)
{
    private static readonly PasswordHasher<string> Hasher = new();

    // Se compara contra esto cuando el correo no existe, para que la respuesta tarde lo mismo.
    private static readonly string DecoyHash = Hasher.HashPassword("", Guid.NewGuid().ToString());

    public async Task<bool> VerifyAsync(string email, string password)
    {
        email = AppointmentStore.Normalize(email);
        await using var connection = await db.OpenConnectionAsync();
        var hash = await connection.QuerySingleOrDefaultAsync<string>(
            "select password_hash from staff where email = @email", new { email });

        var matches = Hasher.VerifyHashedPassword(email, hash ?? DecoyHash, password) != PasswordVerificationResult.Failed;
        return hash is not null && matches;
    }

    /// <summary>Crea la primera cuenta. Si ya hay alguna no hace nada.</summary>
    public async Task EnsureFirstAsync(string email, string password)
    {
        email = AppointmentStore.Normalize(email);
        await using var connection = await db.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            insert into staff (email, password_hash) select @email, @hash
            where not exists (select 1 from staff) on conflict do nothing
            """, new { email, hash = Hasher.HashPassword(email, password) });
    }
}
