namespace SafePaw.Web.Data;

public sealed record Service(int Id, string Name, string Description, int DurationMinutes, bool Active);

public sealed record Vet(int Id, string Name, string Specialty, bool Active);

public sealed record ShiftRow(int Id, int VetId, int Weekday, int StartMinute, int EndMinute);

public sealed record TimeOffRow(int Id, string VetName, DateTime StartsAt, DateTime EndsAt, string Reason);

public sealed record AppointmentRow(
    int Id, DateTime StartsAt, DateTime EndsAt, string Status,
    string VetName, string ServiceName,
    int PetId, string PetName, string Species,
    string OwnerName, string OwnerEmail,
    string ContactPhone, string Reason, string Notes);

public sealed record PetRow(int Id, string Name, string Species, string OwnerName, string OwnerEmail);

public static class AppointmentStatus
{
    public const string Scheduled = "scheduled";
    public const string Attended = "attended";
    public const string NoShow = "no_show";
    public const string Cancelled = "cancelled";

    public static string Label(string status) => status switch
    {
        Scheduled => "Programada",
        Attended => "Atendida",
        NoShow => "No asistió",
        Cancelled => "Cancelada",
        _ => status,
    };
}
