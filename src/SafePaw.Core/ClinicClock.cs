namespace SafePaw.Core;

/// <summary>Traduce entre la hora local de la clínica y UTC, que es lo único que se guarda.</summary>
public sealed class ClinicClock(TimeZoneInfo zone)
{
    public DateOnly DayOf(DateTime utc) => DateOnly.FromDateTime(ToLocal(utc));

    public DateTime ToLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, zone);

    /// <summary>Nulo si esa hora no existe ese día porque el reloj se adelanta.</summary>
    public DateTime? ToUtc(DateOnly day, int minuteOfDay)
    {
        var local = day.ToDateTime(TimeOnly.MinValue).AddMinutes(minuteOfDay);
        return zone.IsInvalidTime(local) ? null : TimeZoneInfo.ConvertTimeToUtc(local, zone);
    }

    /// <summary>Primer instante del día. Hay zonas donde la medianoche no existe en el cambio de hora.</summary>
    public DateTime StartOfDay(DateOnly day)
    {
        for (var minute = 0; ; minute += 15)
        {
            if (ToUtc(day, minute) is { } start)
            {
                return start;
            }
        }
    }
}
