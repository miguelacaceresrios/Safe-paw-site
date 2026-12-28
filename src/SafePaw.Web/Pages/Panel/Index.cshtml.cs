using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Core;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages.Panel;

public sealed class IndexModel(AppointmentStore appointments, ClinicClock clock, TimeProvider time) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? Dia { get; set; }

    public DateTime Now => time.GetUtcNow().UtcDateTime;
    public DateOnly Day => Dia is { Year: > 2000 and < 2200 } day ? day : clock.DayOf(Now);
    public IReadOnlyList<AppointmentRow> Appointments { get; private set; } = [];

    public async Task OnGetAsync() => Appointments = await appointments.OnDayAsync(Day);

    public async Task<IActionResult> OnPostCancelAsync(int id) =>
        Back(await appointments.CancelAsync(id), "Cita cancelada. El aviso sale por correo.");

    public async Task<IActionResult> OnPostAttendedAsync(int id, string? notes) =>
        Back(await appointments.CloseAsync(id, attended: true, notes?.Trim() ?? ""), "Visita guardada.");

    public async Task<IActionResult> OnPostNoShowAsync(int id, string? notes) =>
        Back(await appointments.CloseAsync(id, attended: false, notes?.Trim() ?? ""), "Quedó como inasistencia.");

    private RedirectToPageResult Back(bool done, string notice)
    {
        TempData[done ? "Notice" : "Problem"] = done ? notice : "Esa cita ya había cambiado. Revisa cómo quedó.";
        return RedirectToPage(new { dia = Day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) });
    }
}
