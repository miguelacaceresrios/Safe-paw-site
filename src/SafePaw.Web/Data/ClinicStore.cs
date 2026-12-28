using Dapper;
using Npgsql;

namespace SafePaw.Web.Data;

/// <summary>Lo que administra el personal: servicios, equipo, turnos, bloqueos y mascotas.</summary>
public sealed class ClinicStore(NpgsqlDataSource db)
{
    private const string SelectService =
        "select id, name, description, duration_minutes as DurationMinutes, active from services";

    public Task<IReadOnlyList<Service>> ServicesAsync(bool onlyActive) =>
        ListAsync<Service>(SelectService + " where active or not @onlyActive order by id", new { onlyActive });

    public Task<IReadOnlyList<Vet>> VetsAsync(bool onlyActive) =>
        ListAsync<Vet>(
            "select id, name, specialty, active from vets where active or not @onlyActive order by id", new { onlyActive });

    public Task<IReadOnlyList<ShiftRow>> ShiftsAsync() =>
        ListAsync<ShiftRow>("""
            select id, vet_id as VetId, weekday, start_minute as StartMinute, end_minute as EndMinute
            from shifts order by (weekday + 6) % 7, start_minute
            """);

    public Task<IReadOnlyList<TimeOffRow>> UpcomingTimeOffAsync(DateTime now) =>
        ListAsync<TimeOffRow>("""
            select t.id, v.name as VetName, lower(t.during) as StartsAt, upper(t.during) as EndsAt, t.reason
            from time_off t join vets v on v.id = t.vet_id
            where upper(t.during) > @now order by lower(t.during)
            """, new { now });

    public Task<IReadOnlyList<PetRow>> SearchPetsAsync(string text) =>
        ListAsync<PetRow>("""
            select p.id, p.name, p.species, o.name as OwnerName, o.email as OwnerEmail
            from pets p join owners o on o.id = p.owner_id
            where strpos(lower(p.name), lower(@text)) > 0
               or strpos(lower(o.name), lower(@text)) > 0
               or strpos(o.email, lower(@text)) > 0
            order by lower(p.name), p.id limit 50
            """, new { text });

    public async Task<PetRow?> PetAsync(int id) =>
        (await ListAsync<PetRow>("""
            select p.id, p.name, p.species, o.name as OwnerName, o.email as OwnerEmail
            from pets p join owners o on o.id = p.owner_id where p.id = @id
            """, new { id })).SingleOrDefault();

    public Task<bool> AddServiceAsync(string name, string description, int minutes) =>
        TryAsync("insert into services (name, description, duration_minutes) values (@name, @description, @minutes)",
            new { name, description, minutes });

    public Task<bool> AddVetAsync(string name, string specialty) =>
        TryAsync("insert into vets (name, specialty) values (@name, @specialty)", new { name, specialty });

    public Task<bool> ToggleServiceAsync(int id) =>
        TryAsync("update services set active = not active where id = @id", new { id });

    public Task<bool> ToggleVetAsync(int id) =>
        TryAsync("update vets set active = not active where id = @id", new { id });

    /// <summary>Falso si se cruza con otro turno del mismo día.</summary>
    public Task<bool> AddShiftAsync(int vetId, int weekday, int startMinute, int endMinute) =>
        TryAsync("""
            insert into shifts (vet_id, weekday, start_minute, end_minute)
            values (@vetId, @weekday, @startMinute, @endMinute)
            """, new { vetId, weekday, startMinute, endMinute });

    public Task<bool> RemoveShiftAsync(int id) => TryAsync("delete from shifts where id = @id", new { id });

    public Task<bool> RemoveTimeOffAsync(int id) => TryAsync("delete from time_off where id = @id", new { id });

    /// <summary>
    /// Bloquea un horario. Si ya hay citas adentro no bloquea nada y devuelve cuántas son:
    /// cancelarlas es una decisión del personal, no un efecto secundario.
    /// </summary>
    public async Task<int> AddTimeOffAsync(int vetId, DateTime from, DateTime to, string reason)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        // El mismo candado que toma una reserva.
        await connection.ExecuteAsync("select id from vets where id = @vetId for update", new { vetId }, transaction);

        var conflicts = await connection.ExecuteScalarAsync<int>("""
            select count(*)::int from appointments
            where vet_id = @vetId and status = 'scheduled' and during && tstzrange(@from, @to)
            """, new { vetId, from, to }, transaction);

        if (conflicts == 0)
        {
            await connection.ExecuteAsync(
                "insert into time_off (vet_id, during, reason) values (@vetId, tstzrange(@from, @to), @reason)",
                new { vetId, from, to, reason }, transaction);
            await transaction.CommitAsync();
        }

        return conflicts;
    }

    private async Task<IReadOnlyList<T>> ListAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = await db.OpenConnectionAsync();
        return (await connection.QueryAsync<T>(sql, parameters)).AsList();
    }

    /// <summary>Falso si no cambió nada o si una restricción de la base lo rechazó.</summary>
    private async Task<bool> TryAsync(string sql, object parameters)
    {
        await using var connection = await db.OpenConnectionAsync();
        try
        {
            return await connection.ExecuteAsync(sql, parameters) > 0;
        }
        catch (PostgresException error) when (error.SqlState is
            PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ExclusionViolation
            or PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation)
        {
            return false;
        }
    }
}
