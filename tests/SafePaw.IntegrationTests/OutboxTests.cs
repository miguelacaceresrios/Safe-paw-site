using SafePaw.Web.Data;

namespace SafePaw.IntegrationTests;

[Collection("clínica")]
public sealed class OutboxTests(ClinicApp app) : IAsyncLifetime
{
    private static readonly DateTime ThursdayNine = new(2027, 1, 7, 14, 0, 0, DateTimeKind.Utc);

    public Task InitializeAsync() => app.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<string> BookAsync() => (await app.Appointments.BookAsync(new BookingRequest(
        1, 1, ThursdayNine, "Ana Ruiz", "ana@example.com", "555 0100", "Luna", "Perro", "Control"))).Token!;

    [Fact]
    public async Task La_confirmacion_lleva_el_enlace_y_despues_se_borra_de_la_base()
    {
        var token = await BookAsync();
        await app.DeliverMailAsync();

        var mail = Assert.Single(app.Mail.Sent);
        Assert.Equal("ana@example.com", mail.Recipient);
        Assert.Contains($"/cita/{token}", mail.Body, StringComparison.Ordinal);
        Assert.Contains("Jueves 7 de enero", mail.Body, StringComparison.Ordinal);
        Assert.Equal(0, await app.CountAsync("select count(*) from outbox where sent_at is not null and body <> ''"));
    }

    [Fact]
    public async Task El_recordatorio_sale_un_dia_antes()
    {
        await BookAsync();
        await app.DeliverMailAsync();
        app.Mail.Clear();

        app.Time.Now = new DateTimeOffset(ThursdayNine.AddDays(-1).AddSeconds(-1));
        await app.DeliverMailAsync();
        Assert.Empty(app.Mail.Sent);

        app.Time.Now = new DateTimeOffset(ThursdayNine.AddDays(-1));
        await app.DeliverMailAsync();
        Assert.Equal("Mañana es la cita de Luna", Assert.Single(app.Mail.Sent).Subject);
    }

    [Fact]
    public async Task Si_el_correo_falla_la_cita_queda_y_se_reintenta_mas_tarde()
    {
        app.Mail.Down = true;
        var token = await BookAsync();
        await app.DeliverMailAsync();

        Assert.NotNull(await app.Appointments.FindByTokenAsync(token));
        Assert.Equal(1, await app.CountAsync("select count(*) from outbox where attempts = 1 and last_error is not null"));

        app.Mail.Down = false;
        await app.DeliverMailAsync();
        Assert.Empty(app.Mail.Sent);

        app.Time.Now = app.Time.Now.AddSeconds(30);
        await app.DeliverMailAsync();
        Assert.Single(app.Mail.Sent);
    }

    [Fact]
    public async Task Varios_servidores_no_envian_el_mismo_correo_dos_veces()
    {
        await BookAsync();
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => app.DeliverMailAsync()));

        Assert.Single(app.Mail.Sent);
    }
}
