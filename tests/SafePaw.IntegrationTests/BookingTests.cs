using Npgsql;
using SafePaw.Web.Data;

namespace SafePaw.IntegrationTests;

[Collection("clínica")]
public sealed class BookingTests(ClinicApp app) : IAsyncLifetime
{
    /// <summary>Martes 5 de enero de 2027, 9:00 a. m. en Bogotá.</summary>
    private static readonly DateTime Nine = new(2027, 1, 5, 14, 0, 0, DateTimeKind.Utc);

    private static readonly DateOnly Tuesday = new(2027, 1, 5);

    private const int Laura = 1;
    private const int Andres = 2;
    private const int Consultation = 1;
    private const int Dental = 4;

    public Task InitializeAsync() => app.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private static BookingRequest Request(
        DateTime? startsAt = null, int vet = Laura, int service = Consultation,
        string email = "ana@example.com", string pet = "Luna", string owner = "Ana Ruiz") =>
        new(service, vet, startsAt ?? Nine, owner, email, "555 0100", pet, "Perro", "Control");

    [Fact]
    public async Task Veinte_personas_a_la_vez_por_la_misma_hora_y_solo_una_la_consigue()
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i =>
            app.Appointments.BookAsync(Request(email: $"persona{i}@example.com"))));

        Assert.Single(results, result => result.Token is not null);
        Assert.Equal(19, results.Count(result => result.Error == BookingError.SlotTaken));
        Assert.Equal(1, await app.CountAsync("select count(*) from appointments"));
        Assert.Equal(1, await app.CountAsync("select count(*) from outbox where kind = 'confirmation'"));
    }

    [Fact]
    public async Task La_base_rechaza_un_cruce_aunque_el_codigo_no_lo_revise()
    {
        await app.Appointments.BookAsync(Request());

        var error = await Assert.ThrowsAsync<PostgresException>(() => app.ExecuteAsync("""
            insert into owners (name, email) values ('Otra persona', 'otra@example.com');
            insert into pets (owner_id, name, species) select id, 'Milo', 'Gato' from owners where email = 'otra@example.com';
            insert into appointments (vet_id, service_id, pet_id, during, contact_phone, reason, token_hash, created_at)
            select 1, 1, id, tstzrange('2027-01-05 14:15Z', '2027-01-05 14:45Z'), '', '', 'x', now() from pets where name = 'Milo'
            """));

        Assert.Equal(PostgresErrorCodes.ExclusionViolation, error.SqlState);
        Assert.Equal("vet_is_free", error.ConstraintName);
    }

    [Fact]
    public async Task Una_mascota_no_puede_estar_con_dos_veterinarios_a_la_vez()
    {
        Assert.NotNull((await app.Appointments.BookAsync(Request(vet: Laura))).Token);

        Assert.Equal(BookingError.SlotTaken, (await app.Appointments.BookAsync(Request(vet: Andres))).Error);
        Assert.NotNull((await app.Appointments.BookAsync(Request(vet: Andres, pet: "Milo"))).Token);
    }

    [Fact]
    public async Task Un_servicio_largo_quita_todas_las_horas_que_ocupa()
    {
        await app.Appointments.BookAsync(Request(service: Dental));

        var free = await app.Appointments.FreeSlotsAsync(Consultation, Laura, Tuesday);

        Assert.Contains(Nine.AddMinutes(-30), free);
        Assert.DoesNotContain(Nine, free);
        Assert.DoesNotContain(Nine.AddMinutes(60), free);
        Assert.Contains(Nine.AddMinutes(90), free);
    }

    [Theory]
    [InlineData(-9)] // medianoche
    [InlineData(3.25)] // no cae en un cupo
    [InlineData(4)] // hora de almuerzo
    [InlineData(-48)] // ya pasó
    public async Task Rechaza_una_hora_que_la_agenda_no_ofrece(double hoursFromNine)
    {
        var result = await app.Appointments.BookAsync(Request(startsAt: Nine.AddHours(hoursFromNine)));

        Assert.Equal(BookingError.SlotTaken, result.Error);
    }

    [Fact]
    public async Task Cancelar_libera_la_hora_borra_el_recordatorio_y_avisa()
    {
        var token = (await app.Appointments.BookAsync(Request(startsAt: Nine.AddDays(2)))).Token!;
        Assert.Equal(1, await app.CountAsync("select count(*) from outbox where kind = 'reminder'"));

        Assert.True(await app.Appointments.CancelByTokenAsync(token));

        Assert.Equal(0, await app.CountAsync("select count(*) from outbox where kind = 'reminder'"));
        Assert.Equal(1, await app.CountAsync("select count(*) from outbox where kind = 'cancellation'"));
        Assert.NotNull((await app.Appointments.BookAsync(Request(startsAt: Nine.AddDays(2)))).Token);
        Assert.False(await app.Appointments.CancelByTokenAsync(token));
    }

    [Fact]
    public async Task No_se_cancela_en_linea_a_ultima_hora()
    {
        var token = (await app.Appointments.BookAsync(Request())).Token!;
        app.Time.Now = new DateTimeOffset(Nine.AddHours(-3));

        Assert.False(await app.Appointments.CancelByTokenAsync(token));
        Assert.Equal(AppointmentStatus.Scheduled, (await app.Appointments.FindByTokenAsync(token))!.Status);
    }

    [Fact]
    public async Task Un_correo_no_puede_acaparar_la_agenda()
    {
        for (var i = 0; i < 5; i++)
        {
            Assert.NotNull((await app.Appointments.BookAsync(Request(startsAt: Nine.AddMinutes(30 * i)))).Token);
        }

        var sixth = await app.Appointments.BookAsync(Request(startsAt: Nine.AddDays(1), email: " ANA@example.com "));

        Assert.Equal(BookingError.TooManyPending, sixth.Error);
    }

    [Fact]
    public async Task Reservar_con_un_correo_ajeno_no_cambia_el_nombre_guardado()
    {
        await app.Appointments.BookAsync(Request());
        await app.Appointments.BookAsync(Request(startsAt: Nine.AddHours(1), owner: "Alguien más"));

        Assert.Equal("Ana Ruiz", Assert.Single(await app.Clinic.SearchPetsAsync("luna")).OwnerName);
    }

    [Fact]
    public async Task Bloquear_y_reservar_a_la_vez_nunca_dejan_una_cita_dentro_del_bloqueo()
    {
        for (var i = 0; i < 10; i++)
        {
            await app.ResetAsync();
            var blocking = app.Clinic.AddTimeOffAsync(Laura, Nine, Nine.AddHours(1), "Reunión");
            var booking = app.Appointments.BookAsync(Request());

            var blocked = await blocking == 0;
            var booked = (await booking).Token is not null;

            Assert.NotEqual(blocked, booked);
        }
    }

    [Fact]
    public async Task Solo_se_atiende_una_cita_que_ya_empezo_y_una_sola_vez()
    {
        var token = (await app.Appointments.BookAsync(Request())).Token!;
        var id = (await app.Appointments.FindByTokenAsync(token))!.Id;

        Assert.False(await app.Appointments.CloseAsync(id, attended: true, "Muy pronto"));

        app.Time.Now = new DateTimeOffset(Nine);
        Assert.True(await app.Appointments.CloseAsync(id, attended: true, "Peso estable"));
        Assert.False(await app.Appointments.CloseAsync(id, attended: false, "Otra nota"));

        Assert.Equal("Peso estable", (await app.Appointments.FindByTokenAsync(token))!.Notes);
    }

    [Fact]
    public async Task Dos_turnos_del_mismo_dia_no_se_pueden_cruzar()
    {
        Assert.False(await app.Clinic.AddShiftAsync(Laura, weekday: 1, startMinute: 11 * 60, endMinute: 13 * 60));
        Assert.False(await app.Clinic.AddShiftAsync(Laura, weekday: 0, startMinute: 600, endMinute: 600));
    }
}
