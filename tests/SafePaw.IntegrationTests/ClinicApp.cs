using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using SafePaw.Web.Data;
using SafePaw.Web.Email;
using Testcontainers.PostgreSql;

namespace SafePaw.IntegrationTests;

/// <summary>La aplicación real sobre un PostgreSQL real. Solo se cambian el reloj y el servidor de correo.</summary>
public sealed class ClinicApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string StaffEmail = "personal@example.com";
    public const string StaffPassword = "solo-para-pruebas";

    /// <summary>Lunes 4 de enero de 2027, 6:00 a. m. en Bogotá.</summary>
    public static readonly DateTimeOffset Start = new(2027, 1, 4, 11, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public FakeTime Time { get; } = new();
    public FakeMail Mail { get; } = new();

    public AppointmentStore Appointments => Services.GetRequiredService<AppointmentStore>();
    public ClinicStore Clinic => Services.GetRequiredService<ClinicStore>();

    public async Task InitializeAsync() => await _postgres.StartAsync();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:SafePaw", _postgres.GetConnectionString());
        builder.UseSetting("Demo:Seed", "true");
        builder.UseSetting("Staff:Email", StaffEmail);
        builder.UseSetting("Staff:Password", StaffPassword);
        builder.UseSetting("RateLimit:PostsPerMinute", "1000");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Time);
            services.AddSingleton<IEmailSender>(Mail);

            // Las pruebas mueven la bandeja de salida a mano para que el resultado no dependa del momento.
            services.Remove(services.Single(service =>
                service.ServiceType == typeof(IHostedService) && service.ImplementationType == typeof(OutboxWorker)));
        });
    }

    /// <summary>Deja la agenda vacía y el reloj en su sitio. El equipo y los turnos de ejemplo se conservan.</summary>
    public async Task ResetAsync()
    {
        Time.Now = Start;
        Mail.Clear();
        await ExecuteAsync("truncate outbox, appointments, pets, owners, time_off restart identity cascade");
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = await Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync();
        await connection.ExecuteAsync(sql);
    }

    public async Task<int> CountAsync(string sql)
    {
        await using var connection = await Services.GetRequiredService<NpgsqlDataSource>().OpenConnectionAsync();
        return (int)await connection.ExecuteScalarAsync<long>(sql);
    }

    public async Task DeliverMailAsync()
    {
        using var worker = ActivatorUtilities.CreateInstance<OutboxWorker>(Services);
        while (await worker.SendNextAsync(CancellationToken.None))
        {
        }
    }
}

public sealed class FakeTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = ClinicApp.Start;

    public override DateTimeOffset GetUtcNow() => Now;
}

public sealed record SentMail(string Recipient, string Subject, string Body);

public sealed class FakeMail : IEmailSender
{
    private readonly List<SentMail> _sent = [];

    public bool Down { get; set; }
    public IReadOnlyList<SentMail> Sent => _sent;

    public void Clear()
    {
        Down = false;
        _sent.Clear();
    }

    public Task SendAsync(string recipient, string subject, string body, CancellationToken ct)
    {
        if (Down)
        {
            throw new InvalidOperationException("Servidor de correo caído");
        }

        _sent.Add(new SentMail(recipient, subject, body));
        return Task.CompletedTask;
    }
}

[CollectionDefinition("clínica")]
public sealed class ClinicCollection : ICollectionFixture<ClinicApp>;
