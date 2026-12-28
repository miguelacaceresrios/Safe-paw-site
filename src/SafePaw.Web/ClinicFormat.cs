using System.Globalization;
using SafePaw.Core;

namespace SafePaw.Web;

/// <summary>Fechas y horas como se leen en la clínica.</summary>
public sealed class ClinicFormat(ClinicClock clock)
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-CO");

    public string Day(DateTime utc) => Day(clock.DayOf(utc));

    public static string Day(DateOnly day)
    {
        var text = day.ToString("dddd d 'de' MMMM", Spanish);
        return char.ToUpper(text[0], Spanish) + text[1..];
    }

    public string ShortDate(DateTime utc) => clock.ToLocal(utc).ToString("d MMM yyyy", Spanish);

    public string Time(DateTime utc) => clock.ToLocal(utc).ToString("h:mm tt", Spanish);

    public static string Minutes(int minuteOfDay) =>
        DateTime.MinValue.AddMinutes(minuteOfDay).ToString("h:mm tt", Spanish);

    public static string Weekday(int weekday)
    {
        var name = Spanish.DateTimeFormat.GetDayName((DayOfWeek)weekday);
        return char.ToUpper(name[0], Spanish) + name[1..];
    }
}
