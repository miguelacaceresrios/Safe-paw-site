using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages.Panel;

public sealed class MascotasModel(ClinicStore clinic, AppointmentStore appointments) : PageModel
{
    public string Buscar { get; private set; } = "";
    public IReadOnlyList<PetRow> Pets { get; private set; } = [];
    public PetRow? Pet { get; private set; }
    public IReadOnlyList<AppointmentRow> Visits { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(int? id, string? buscar)
    {
        if (id is null)
        {
            Buscar = buscar?.Trim() ?? "";
            Pets = await clinic.SearchPetsAsync(Buscar);
            return Page();
        }

        Pet = await clinic.PetAsync(id.Value);
        if (Pet is null)
        {
            return NotFound();
        }

        Visits = await appointments.OfPetAsync(id.Value);
        return Page();
    }
}
