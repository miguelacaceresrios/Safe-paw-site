using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Core;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages.Panel;

public sealed class HorariosModel(ClinicStore clinic, ClinicClock clock, TimeProvider time) : PageModel
{
    public IReadOnlyList<Vet> Vets { get; private set; } = [];
    public ILookup<int, ShiftRow> Shifts { get; private set; } = null!;
    public IReadOnlyList<TimeOffRow> TimeOff { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Vets = await clinic.VetsAsync(onlyActive: true);
        Shifts = (await clinic.ShiftsAsync()).ToLookup(shift => shift.VetId);
        TimeOff = await clinic.UpcomingTimeOffAsync(time.GetUtcNow().UtcDateTime);
    }

    public async Task<IActionResult> OnPostAddShiftAsync(int vetId, int weekday, TimeOnly from, TimeOnly to)
    {
        var added = ModelState.IsValid && from < to
            && await clinic.AddShiftAsync(vetId, weekday, MinuteOf(from), MinuteOf(to));

        return Back(added, "Turno agregado.", "Revisa las horas: el turno termina antes de empezar o se cruza con otro.");
    }

    public async Task<IActionResult> OnPostRemoveShiftAsync(int id) =>
        Back(await clinic.RemoveShiftAsync(id), "Turno quitado.", "Ese turno ya no existía.");

    public async Task<IActionResult> OnPostAddTimeOffAsync(int vetId, DateTime from, DateTime to, string? reason)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(reason)
            || ToUtc(from) is not { } start || ToUtc(to) is not { } end || start >= end)
        {
            return Back(false, "", "Revisa las fechas y el motivo del bloqueo.");
        }

        var conflicts = await clinic.AddTimeOffAsync(vetId, start, end, reason.Trim());
        return Back(conflicts == 0, "Horario bloqueado.",
            $"No se bloqueó: hay {conflicts} {(conflicts == 1 ? "cita" : "citas")} en ese horario. Cancélalas primero desde la agenda.");
    }

    public async Task<IActionResult> OnPostRemoveTimeOffAsync(int id) =>
        Back(await clinic.RemoveTimeOffAsync(id), "Bloqueo quitado.", "Ese bloqueo ya no existía.");

    private DateTime? ToUtc(DateTime local) =>
        local.Year is > 2000 and < 2200 ? clock.ToUtc(DateOnly.FromDateTime(local), MinuteOf(TimeOnly.FromDateTime(local))) : null;

    private static int MinuteOf(TimeOnly time) => time.Hour * 60 + time.Minute;

    private RedirectToPageResult Back(bool done, string notice, string problem)
    {
        TempData[done ? "Notice" : "Problem"] = done ? notice : problem;
        return RedirectToPage();
    }
}
