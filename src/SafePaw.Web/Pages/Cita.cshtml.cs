using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Core;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages;

public sealed class CitaModel(AppointmentStore appointments, BookingRules rules, TimeProvider time) : PageModel
{
    public AppointmentRow Appointment { get; private set; } = null!;

    public bool CanCancel => Appointment.Status == AppointmentStatus.Scheduled
        && Agenda.CanCancel(Appointment.StartsAt, time.GetUtcNow().UtcDateTime, rules);

    public async Task<IActionResult> OnGetAsync(string token)
    {
        if (await appointments.FindByTokenAsync(token) is not { } found)
        {
            return NotFound();
        }

        Appointment = found;
        Response.Headers.CacheControl = "no-cache, no-store";
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string token)
    {
        if (await appointments.CancelByTokenAsync(token))
        {
            TempData["Notice"] = "Cita cancelada. Gracias por avisar.";
        }
        else
        {
            TempData["Problem"] = "Esta cita ya no se puede cancelar en línea.";
        }

        return RedirectToPage(new { token });
    }
}
