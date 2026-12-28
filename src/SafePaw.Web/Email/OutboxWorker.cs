using Dapper;
using Npgsql;

namespace SafePaw.Web.Email;

/// <summary>
/// Envía los correos guardados junto con cada cita. Si el servidor de correo falla, la cita no se pierde:
/// se reintenta cada vez con más espera. La entrega es «al menos una vez».
/// </summary>
internal sealed class OutboxWorker(
    NpgsqlDataSource db, IEmailSender sender, TimeProvider time, ILogger<OutboxWorker> logger) : BackgroundService
{
    internal const int MaxAttempts = 8;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        try
        {
            do
            {
                try
                {
                    while (await SendNextAsync(stoppingToken))
                    {
                    }
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    logger.LogError(error, "No se pudo leer la bandeja de salida");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Apagado normal.
        }
    }

    /// <summary>Procesa un correo. Falso si no había ninguno pendiente.</summary>
    internal async Task<bool> SendNextAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        // «skip locked» deja que varios servidores repartan la cola sin enviar el mismo correo dos veces.
        var mail = await connection.QuerySingleOrDefaultAsync<PendingMail>("""
            select id, recipient, subject, body, attempts from outbox
            where sent_at is null and attempts < @MaxAttempts and send_after <= @now
            order by send_after, id limit 1 for update skip locked
            """, new { MaxAttempts, now }, transaction);

        if (mail is null)
        {
            return false;
        }

        try
        {
            await sender.SendAsync(mail.Recipient, mail.Subject, mail.Body, ct);

            // El cuerpo lleva el enlace secreto de la cita; una vez enviado no hace falta guardarlo.
            await connection.ExecuteAsync(
                "update outbox set sent_at = @now, body = '', attempts = attempts + 1, last_error = null where id = @Id",
                new { now, mail.Id }, transaction);
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(error, "Falló el correo {MailId}, intento {Attempt}", mail.Id, mail.Attempts + 1);
            await connection.ExecuteAsync(
                "update outbox set attempts = attempts + 1, last_error = @reason, send_after = @retryAt where id = @Id",
                new { reason = error.Message, retryAt = now.AddSeconds(30 * Math.Pow(2, mail.Attempts)), mail.Id },
                transaction);
        }

        await transaction.CommitAsync(CancellationToken.None);
        return true;
    }

    private sealed record PendingMail(long Id, string Recipient, string Subject, string Body, int Attempts);
}
