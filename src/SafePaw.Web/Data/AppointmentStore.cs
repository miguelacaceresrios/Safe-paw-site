using System.Security.Cryptography;
using System.Text;
using Dapper;
using Npgsql;
using SafePaw.Core;
using SafePaw.Web.Email;

namespace SafePaw.Web.Data;

public sealed record BookingRequest(
    int ServiceId, int VetId, DateTime StartsAt,
    string OwnerName, string Email, string Phone,
    string PetName, string Species, string Reason);

public enum BookingError
{
    None,
    SlotTaken,
    TooManyPending,
}

public sealed record BookingResult(string? Token, BookingError Error);

public sealed class AppointmentStore(
    NpgsqlDataSource db, ClinicClock clock, BookingRules rules, Messages messages, TimeProvider time)
{
    /// <summary>Reservar no pide cuenta, así que un mismo correo no puede acaparar la agenda.</summary>
    private const int MaxPendingPerOwner = 5;

    private const string SelectAppointment = """
        select a.id, lower(a.during) as StartsAt, upper(a.during) as EndsAt, a.status,
               v.name as VetName, s.name as ServiceName,
               p.id as PetId, p.name as PetName, p.species,
               o.name as OwnerName, o.email as OwnerEmail,
               a.contact_phone as ContactPhone, a.reason, a.notes
        from appointments a
        join vets v on v.id = a.vet_id
        join services s on s.id = a.service_id
        join pets p on p.id = a.pet_id
        join owners o on o.id = p.owner_id
        """;

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<IReadOnlyList<DateTime>> FreeSlotsAsync(int serviceId, int vetId, DateOnly day)
    {
        await using var connection = await db.OpenConnectionAsync();
        return await FreeSlotsAsync(connection, null, serviceId, vetId, day);
    }

    /// <summary>Primer día con cupo después del que no tenía ninguno.</summary>
    public async Task<DateOnly?> NextDayWithSlotsAsync(int serviceId, int vetId, DateOnly after)
    {
        await using var connection = await db.OpenConnectionAsync();
        for (var day = after.AddDays(1); day <= after.AddDays(14); day = day.AddDays(1))
        {
            if ((await FreeSlotsAsync(connection, null, serviceId, vetId, day)).Count > 0)
            {
                return day;
            }
        }

        return null;
    }

    public async Task<BookingResult> BookAsync(BookingRequest request)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        // Las reservas de un mismo veterinario pasan de a una. Bloquear un horario toma este mismo
        // candado, así que tampoco puede colarse una cita mientras el personal cierra la agenda.
        await connection.ExecuteAsync(
            "select id from vets where id = @VetId for update", new { request.VetId }, transaction);

        var slots = await FreeSlotsAsync(
            connection, transaction, request.ServiceId, request.VetId, clock.DayOf(request.StartsAt));

        if (!slots.Contains(request.StartsAt))
        {
            return new BookingResult(null, BookingError.SlotTaken);
        }

        // Si el correo ya existe no se cambia el nombre guardado: quien reserva no ha demostrado ser esa persona.
        var ownerId = await connection.ExecuteScalarAsync<int>("""
            insert into owners (name, email) values (@OwnerName, @Email)
            on conflict (email) do update set email = excluded.email
            returning id
            """, new { request.OwnerName, Email = Normalize(request.Email) }, transaction);

        var pending = await connection.ExecuteScalarAsync<int>("""
            select count(*)::int from appointments a join pets p on p.id = a.pet_id
            where p.owner_id = @ownerId and a.status = 'scheduled' and lower(a.during) > @Now
            """, new { ownerId, Now }, transaction);

        if (pending >= MaxPendingPerOwner)
        {
            return new BookingResult(null, BookingError.TooManyPending);
        }

        var petId = await connection.ExecuteScalarAsync<int>("""
            insert into pets (owner_id, name, species) values (@ownerId, @PetName, @Species)
            on conflict (owner_id, lower(name)) do update set name = pets.name
            returning id
            """, new { ownerId, request.PetName, request.Species }, transaction);

        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        int appointmentId;

        try
        {
            appointmentId = await connection.ExecuteScalarAsync<int>("""
                insert into appointments
                    (vet_id, service_id, pet_id, during, contact_phone, reason, token_hash, created_at)
                select @VetId, s.id, @petId,
                       tstzrange(@StartsAt, @StartsAt + make_interval(mins => s.duration_minutes)),
                       @Phone, @Reason, @hash, @Now
                from services s where s.id = @ServiceId
                returning id
                """,
                new
                {
                    request.VetId, request.ServiceId, petId, request.StartsAt,
                    request.Phone, request.Reason, hash = Hash(token), Now,
                },
                transaction);
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.ExclusionViolation)
        {
            return new BookingResult(null, BookingError.SlotTaken);
        }

        var appointment = await connection.QuerySingleAsync<AppointmentRow>(
            SelectAppointment + " where a.id = @appointmentId", new { appointmentId }, transaction);

        await EnqueueAsync(connection, transaction, messages.Confirmation(appointment, token), Now);

        var remindAt = appointment.StartsAt.AddDays(-1);
        if (remindAt > Now)
        {
            await EnqueueAsync(connection, transaction, messages.Reminder(appointment, token), remindAt);
        }

        await transaction.CommitAsync();
        return new BookingResult(token, BookingError.None);
    }

    public async Task<AppointmentRow?> FindByTokenAsync(string token)
    {
        await using var connection = await db.OpenConnectionAsync();
        return await connection.QuerySingleOrDefaultAsync<AppointmentRow>(
            SelectAppointment + " where a.token_hash = @hash", new { hash = Hash(token) });
    }

    /// <summary>Cancelación de quien tiene el enlace del correo. Respeta el aviso mínimo.</summary>
    public async Task<bool> CancelByTokenAsync(string token)
    {
        var appointment = await FindByTokenAsync(token);
        return appointment is not null
            && Agenda.CanCancel(appointment.StartsAt, Now, rules)
            && await CancelAsync(appointment.Id);
    }

    /// <summary>Cancela, borra el recordatorio pendiente y avisa, todo o nada.</summary>
    public async Task<bool> CancelAsync(int id)
    {
        await using var connection = await db.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var changed = await connection.ExecuteAsync(
            "update appointments set status = 'cancelled' where id = @id and status = 'scheduled'",
            new { id }, transaction);

        if (changed == 0)
        {
            return false;
        }

        await connection.ExecuteAsync(
            "delete from outbox where appointment_id = @id and kind = 'reminder' and sent_at is null",
            new { id }, transaction);

        var appointment = await connection.QuerySingleAsync<AppointmentRow>(
            SelectAppointment + " where a.id = @id", new { id }, transaction);

        await EnqueueAsync(connection, transaction, messages.Cancellation(appointment), Now);
        await transaction.CommitAsync();
        return true;
    }

    /// <summary>Cierra una cita que ya empezó. Una cita cerrada o cancelada no vuelve a cambiar de estado.</summary>
    public async Task<bool> CloseAsync(int id, bool attended, string notes)
    {
        await using var connection = await db.OpenConnectionAsync();
        return await connection.ExecuteAsync("""
            update appointments set status = @status, notes = @notes
            where id = @id and status = 'scheduled' and lower(during) <= @Now
            """,
            new { id, notes, Now, status = attended ? AppointmentStatus.Attended : AppointmentStatus.NoShow }) == 1;
    }

    public async Task<IReadOnlyList<AppointmentRow>> OnDayAsync(DateOnly day)
    {
        await using var connection = await db.OpenConnectionAsync();
        return (await connection.QueryAsync<AppointmentRow>(
            SelectAppointment + " where lower(a.during) >= @from and lower(a.during) < @to order by lower(a.during), v.name",
            new { from = clock.StartOfDay(day), to = clock.StartOfDay(day.AddDays(1)) })).AsList();
    }

    public async Task<IReadOnlyList<AppointmentRow>> OfPetAsync(int petId)
    {
        await using var connection = await db.OpenConnectionAsync();
        return (await connection.QueryAsync<AppointmentRow>(
            SelectAppointment + " where p.id = @petId order by lower(a.during) desc", new { petId })).AsList();
    }

    private async Task<IReadOnlyList<DateTime>> FreeSlotsAsync(
        NpgsqlConnection connection, NpgsqlTransaction? transaction, int serviceId, int vetId, DateOnly day)
    {
        var duration = await connection.ExecuteScalarAsync<int?>("""
            select s.duration_minutes from services s, vets v
            where s.id = @serviceId and s.active and v.id = @vetId and v.active
            """, new { serviceId, vetId }, transaction);

        if (duration is null)
        {
            return [];
        }

        var shifts = await connection.QueryAsync<ShiftRow>("""
            select id, vet_id as VetId, weekday, start_minute as StartMinute, end_minute as EndMinute
            from shifts where vet_id = @vetId and weekday = @weekday
            """, new { vetId, weekday = (int)day.DayOfWeek }, transaction);

        var busy = await connection.QueryAsync<BusyRow>("""
            select lower(during) as StartsAt, upper(during) as EndsAt from appointments
            where vet_id = @vetId and status <> 'cancelled' and during && tstzrange(@from, @to)
            union all
            select lower(during), upper(during) from time_off
            where vet_id = @vetId and during && tstzrange(@from, @to)
            """,
            new { vetId, from = clock.StartOfDay(day), to = clock.StartOfDay(day.AddDays(1)) }, transaction);

        return Agenda.FreeSlots(
            day,
            duration.Value,
            shifts.Select(shift => new Shift((DayOfWeek)shift.Weekday, shift.StartMinute, shift.EndMinute)),
            [.. busy.Select(row => new TimeRange(row.StartsAt, row.EndsAt))],
            Now, clock, rules);
    }

    private static Task<int> EnqueueAsync(
        NpgsqlConnection connection, NpgsqlTransaction transaction, Message message, DateTime sendAfter) =>
        connection.ExecuteAsync("""
            insert into outbox (appointment_id, kind, recipient, subject, body, send_after)
            values (@AppointmentId, @Kind, @Recipient, @Subject, @Body, @sendAfter)
            """,
            new { message.AppointmentId, message.Kind, message.Recipient, message.Subject, message.Body, sendAfter },
            transaction);

    // En la base solo queda la huella: quien lea la tabla de citas no puede abrir los enlaces.
    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    internal static string Normalize(string email) => email.Trim().ToLowerInvariant();

    private sealed record BusyRow(DateTime StartsAt, DateTime EndsAt);
}
