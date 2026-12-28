using Microsoft.Extensions.Options;
using SafePaw.Web.Data;

namespace SafePaw.Web.Email;

public sealed record Message(int AppointmentId, string Kind, string Recipient, string Subject, string Body);

public sealed class Messages(IOptions<ClinicOptions> options, ClinicFormat format)
{
    private readonly ClinicOptions _clinic = options.Value;

    public Message Confirmation(AppointmentRow a, string token) => new(
        a.Id, "confirmation", a.OwnerEmail, $"Cita confirmada para {a.PetName}",
        $"""
        Hola:

        La cita de {a.PetName} quedó confirmada.

        {Details(a)}

        Para verla o cancelarla:
        {Link(token)}

        {_clinic.Name}
        """);

    public Message Reminder(AppointmentRow a, string token) => new(
        a.Id, "reminder", a.OwnerEmail, $"Mañana es la cita de {a.PetName}",
        $"""
        Hola:

        Te recordamos la cita de {a.PetName}.

        {Details(a)}

        Si no puedes venir, cancélala aquí para que otra mascota use el espacio:
        {Link(token)}

        {_clinic.Name}
        """);

    public Message Cancellation(AppointmentRow a) => new(
        a.Id, "cancellation", a.OwnerEmail, $"Cita cancelada para {a.PetName}",
        $"""
        Hola:

        La cita de {a.PetName} quedó cancelada.

        {Details(a)}

        Puedes reservar otra en {_clinic.PublicUrl.TrimEnd('/')}/reservar

        {_clinic.Name}
        """);

    private string Details(AppointmentRow a) => $"""
        {a.ServiceName} con {a.VetName}
        {format.Day(a.StartsAt)}, {format.Time(a.StartsAt)}
        """;

    private string Link(string token) => $"{_clinic.PublicUrl.TrimEnd('/')}/cita/{token}";
}
