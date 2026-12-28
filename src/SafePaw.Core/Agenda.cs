namespace SafePaw.Core;

/// <summary>Intervalo en UTC. Incluye el inicio y excluye el final, así dos citas seguidas no chocan.</summary>
public readonly record struct TimeRange(DateTime Start, DateTime End)
{
    public bool Overlaps(TimeRange other) => Start < other.End && other.Start < End;
}

/// <summary>Turno semanal de un veterinario, en minutos desde la medianoche local.</summary>
public sealed record Shift(DayOfWeek Day, int StartMinute, int EndMinute);

public sealed record BookingRules(TimeSpan MinNotice, int MaxDaysAhead, int StepMinutes, TimeSpan CancelNotice)
{
    public static readonly BookingRules Default = new(TimeSpan.FromHours(2), 60, 30, TimeSpan.FromHours(4));
}

public static class Agenda
{
    /// <summary>
    /// Horas de inicio (UTC) en las que cabe un servicio completo: dentro de un turno, sin tocar nada ocupado
    /// y dentro del plazo de reserva. No consulta nada: todo lo que necesita entra por parámetros.
    /// </summary>
    public static IReadOnlyList<DateTime> FreeSlots(
        DateOnly day,
        int durationMinutes,
        IEnumerable<Shift> shifts,
        IReadOnlyCollection<TimeRange> busy,
        DateTime nowUtc,
        ClinicClock clock,
        BookingRules rules)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationMinutes);

        var today = clock.DayOf(nowUtc);
        if (day < today || day > today.AddDays(rules.MaxDaysAhead))
        {
            return [];
        }

        var earliest = nowUtc + rules.MinNotice;
        var slots = new SortedSet<DateTime>();

        foreach (var shift in shifts.Where(shift => shift.Day == day.DayOfWeek))
        {
            for (var minute = shift.StartMinute; minute + durationMinutes <= shift.EndMinute; minute += rules.StepMinutes)
            {
                if (clock.ToUtc(day, minute) is not { } start || start < earliest)
                {
                    continue;
                }

                var slot = new TimeRange(start, start.AddMinutes(durationMinutes));

                // El día que el reloj se adelanta, el turno dura una hora menos de lo que dicen sus minutos.
                var endsInsideShift = clock.ToUtc(day, shift.EndMinute) is not { } shiftEnd || slot.End <= shiftEnd;

                if (endsInsideShift && !busy.Any(slot.Overlaps))
                {
                    slots.Add(start);
                }
            }
        }

        return [.. slots];
    }

    public static bool CanCancel(DateTime startsAtUtc, DateTime nowUtc, BookingRules rules) =>
        startsAtUtc - nowUtc >= rules.CancelNotice;
}
