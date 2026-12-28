using SafePaw.Core;

namespace SafePaw.Core.Tests;

public class AgendaTests
{
    private static readonly ClinicClock Bogota = Clock("America/Bogota");
    private static readonly DateOnly Monday = new(2027, 1, 4);
    private static readonly Shift Morning = new(DayOfWeek.Monday, 8 * 60, 10 * 60);
    private static readonly DateTime DayBefore = Utc(2027, 1, 3, 12);

    private static ClinicClock Clock(string id) => new(TimeZoneInfo.FindSystemTimeZoneById(id));

    private static DateTime Utc(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static string[] Slots(
        int duration, DateTime? now = null, TimeRange[]? busy = null, Shift[]? shifts = null,
        DateOnly? day = null, ClinicClock? clock = null)
    {
        clock ??= Bogota;
        return [.. Agenda
            .FreeSlots(day ?? Monday, duration, shifts ?? [Morning], busy ?? [], now ?? DayBefore, clock, BookingRules.Default)
            .Select(slot => clock.ToLocal(slot).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture))];
    }

    [Fact]
    public void Ofrece_solo_horas_donde_cabe_el_servicio_completo()
    {
        Assert.Equal(["08:00", "08:30", "09:00", "09:30"], Slots(30));
        Assert.Equal(["08:00", "08:30", "09:00"], Slots(60));
        Assert.Equal(["08:00", "08:30", "09:00"], Slots(45));
        Assert.Empty(Slots(121));
    }

    [Fact]
    public void Una_cita_ocupada_quita_todas_las_horas_que_la_tocan()
    {
        var nineToNineThirty = new TimeRange(Utc(2027, 1, 4, 14), Utc(2027, 1, 4, 14, 30));

        Assert.Equal(["08:00", "08:30", "09:30"], Slots(30, busy: [nineToNineThirty]));
        Assert.Equal(["08:00"], Slots(60, busy: [nineToNineThirty]));
    }

    [Fact]
    public void Dos_citas_seguidas_no_chocan()
    {
        var first = new TimeRange(Utc(2027, 1, 4, 13), Utc(2027, 1, 4, 14));
        var second = new TimeRange(first.End, first.End.AddHours(1));

        Assert.False(first.Overlaps(second));
        Assert.False(second.Overlaps(first));
        Assert.True(first.Overlaps(new TimeRange(first.End.AddMinutes(-1), first.End.AddHours(1))));
    }

    [Fact]
    public void Respeta_la_anticipacion_minima()
    {
        // 07:00 en Bogotá: con dos horas de aviso, lo primero reservable son las 09:00.
        Assert.Equal(["09:00", "09:30"], Slots(30, now: Utc(2027, 1, 4, 12)));
    }

    [Fact]
    public void No_ofrece_dias_pasados_ni_mas_alla_del_plazo()
    {
        Assert.Empty(Slots(30, now: Utc(2027, 1, 5, 12)));
        Assert.Empty(Slots(30, now: Utc(2026, 11, 1, 12)));
    }

    [Fact]
    public void Un_dia_sin_turno_no_tiene_horas()
    {
        Assert.Empty(Slots(30, day: Monday.AddDays(1)));
    }

    [Fact]
    public void Junta_turnos_partidos_en_orden()
    {
        Shift[] split = [new(DayOfWeek.Monday, 14 * 60, 15 * 60), new(DayOfWeek.Monday, 8 * 60, 9 * 60)];

        Assert.Equal(["08:00", "08:30", "14:00", "14:30"], Slots(30, shifts: split));
    }

    [Fact]
    public void Hoy_se_decide_con_la_hora_de_la_clinica_y_no_con_UTC()
    {
        // 02:00 UTC del martes todavía es lunes por la noche en Bogotá.
        var mondayNight = Utc(2027, 1, 5, 2);

        Assert.Equal(Monday, Bogota.DayOf(mondayNight));
        Assert.Equal(["08:00", "08:30", "09:00", "09:30"],
            Slots(30, now: mondayNight, day: Monday.AddDays(1), shifts: [Morning with { Day = DayOfWeek.Tuesday }]));
    }

    [Fact]
    public void No_ofrece_la_hora_que_no_existe_al_adelantar_el_reloj()
    {
        // Nueva York, 14 de marzo de 2027: de las 02:00 se salta a las 03:00.
        var slots = Slots(30,
            now: Utc(2027, 3, 13, 12),
            day: new DateOnly(2027, 3, 14),
            shifts: [new Shift(DayOfWeek.Sunday, 60, 4 * 60)],
            clock: Clock("America/New_York"));

        Assert.Equal(["01:00", "01:30", "03:00", "03:30"], slots);
    }

    [Fact]
    public void El_dia_empieza_mas_tarde_si_la_medianoche_no_existe()
    {
        // Santiago de Chile adelanta el reloj a medianoche: el día empieza a la 01:00.
        var santiago = Clock("America/Santiago");
        var start = santiago.StartOfDay(new DateOnly(2026, 9, 6));

        Assert.Equal(new DateTime(2026, 9, 6, 1, 0, 0), santiago.ToLocal(start));
    }

    [Fact]
    public void Cancelar_exige_el_aviso_minimo()
    {
        var start = Utc(2027, 1, 4, 13);

        Assert.True(Agenda.CanCancel(start, start.AddHours(-4), BookingRules.Default));
        Assert.False(Agenda.CanCancel(start, start.AddHours(-4).AddSeconds(1), BookingRules.Default));
    }
}
