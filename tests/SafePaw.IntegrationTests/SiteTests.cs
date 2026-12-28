using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace SafePaw.IntegrationTests;

/// <summary>El sitio por HTTP, con cookies y token antifalsificación, como lo usa un navegador.</summary>
[Collection("clínica")]
public sealed partial class SiteTests(ClinicApp app) : IAsyncLifetime
{
    private const string BookingUrl = "/reservar?servicio=1&vet=1&dia=2027-01-05";

    public Task InitializeAsync() => app.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private HttpClient Browser() => app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex TokenField();

    private static async Task<HttpResponseMessage> SubmitAsync(
        HttpClient browser, string page, Dictionary<string, string> fields, string? action = null)
    {
        var html = await browser.GetStringAsync(page);
        fields["__RequestVerificationToken"] = TokenField().Match(html).Groups[1].Value;
        using var content = new FormUrlEncodedContent(fields);
        return await browser.PostAsync(action ?? page, content);
    }

    private static Dictionary<string, string> Booking() => new()
    {
        ["Input.StartsAt"] = "2027-01-05T14:00:00.0000000Z",
        ["Input.PetName"] = "Luna <script>",
        ["Input.Species"] = "Perro",
        ["Input.Reason"] = "Control",
        ["Input.OwnerName"] = "Ana Ruiz",
        ["Input.Email"] = "ana@example.com",
        ["Input.Phone"] = "555 0100",
    };

    [Fact]
    public async Task Reservar_ver_y_cancelar_desde_el_enlace()
    {
        using var browser = Browser();

        var booked = await SubmitAsync(browser, BookingUrl, Booking());
        Assert.Equal(HttpStatusCode.Redirect, booked.StatusCode);

        var link = booked.Headers.Location!.ToString();
        var page = await browser.GetStringAsync(link);
        Assert.Contains("Luna &lt;script&gt;", page, StringComparison.Ordinal);
        Assert.Contains("Programada", page, StringComparison.Ordinal);

        await SubmitAsync(browser, link, []);
        Assert.Contains("Cancelada", await browser.GetStringAsync(link), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Si_la_hora_se_ocupo_conserva_lo_que_la_persona_escribio()
    {
        using var browser = Browser();
        await SubmitAsync(browser, BookingUrl, Booking());

        var again = Booking();
        again["Input.OwnerName"] = "Pedro Gil";
        again["Input.Email"] = "pedro@example.com";
        var response = await SubmitAsync(browser, BookingUrl, again);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Esa hora ya no est", html, StringComparison.Ordinal);
        Assert.Contains("Pedro Gil", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/panel")]
    [InlineData("/panel/horarios")]
    [InlineData("/panel/mascotas")]
    [InlineData("/panel/mascotas/1")]
    [InlineData("/panel/clinica")]
    public async Task El_panel_exige_entrar(string path)
    {
        using var browser = Browser();
        var response = await browser.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/entrar", response.Headers.Location!.PathAndQuery, StringComparison.Ordinal);
    }

    [Fact]
    public async Task El_personal_entra_y_ve_la_agenda()
    {
        using var browser = Browser();
        await SubmitAsync(browser, BookingUrl, Booking());

        var wrong = await SubmitAsync(browser, "/entrar", Login("otra-clave"));
        Assert.Equal(HttpStatusCode.OK, wrong.StatusCode);

        var right = await SubmitAsync(browser, "/entrar", Login(ClinicApp.StaffPassword));
        Assert.Equal("/panel", right.Headers.Location!.ToString());

        var agenda = await browser.GetStringAsync("/panel?dia=2027-01-05");
        Assert.Contains("Ana Ruiz", agenda, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Entrar_no_redirige_a_otro_sitio()
    {
        using var browser = Browser();
        var response = await SubmitAsync(
            browser, "/entrar", Login(ClinicApp.StaffPassword), "/entrar?returnUrl=https://ejemplo.invalid/");

        Assert.Equal("/panel", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task Un_formulario_sin_token_se_rechaza()
    {
        using var browser = Browser();
        using var content = new FormUrlEncodedContent(Booking());

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync(BookingUrl, content)).StatusCode);
        Assert.Equal(0, await app.CountAsync("select count(*) from appointments"));
    }

    [Fact]
    public async Task Un_enlace_inventado_no_existe()
    {
        using var browser = Browser();

        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"/cita/{new string('a', 64)}")).StatusCode);
    }

    [Fact]
    public async Task Salud_responde_con_la_base_viva()
    {
        using var browser = Browser();

        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/salud")).StatusCode);
    }

    private static Dictionary<string, string> Login(string password) =>
        new() { ["Email"] = ClinicApp.StaffEmail, ["Password"] = password };
}
