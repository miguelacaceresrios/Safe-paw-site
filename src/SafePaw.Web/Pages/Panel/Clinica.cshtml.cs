using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages.Panel;

public sealed class ClinicaModel(ClinicStore clinic) : PageModel
{
    public IReadOnlyList<Vet> Vets { get; private set; } = [];
    public IReadOnlyList<Service> Services { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Vets = await clinic.VetsAsync(onlyActive: false);
        Services = await clinic.ServicesAsync(onlyActive: false);
    }

    public async Task<IActionResult> OnPostAddVetAsync(string? name, string? specialty) =>
        Back(name?.Trim() is { Length: > 0 } n && specialty?.Trim() is { Length: > 0 } s && await clinic.AddVetAsync(n, s),
            "Veterinario agregado. Ahora ponle turnos en Horarios.");

    public async Task<IActionResult> OnPostAddServiceAsync(string? name, string? description, int minutes) =>
        Back(name?.Trim() is { Length: > 0 } n && description?.Trim() is { Length: > 0 } d
            && await clinic.AddServiceAsync(n, d, minutes), "Servicio agregado.");

    public async Task<IActionResult> OnPostToggleVetAsync(int id) => Back(await clinic.ToggleVetAsync(id), "Listo.");

    public async Task<IActionResult> OnPostToggleServiceAsync(int id) => Back(await clinic.ToggleServiceAsync(id), "Listo.");

    private RedirectToPageResult Back(bool done, string notice)
    {
        TempData[done ? "Notice" : "Problem"] = done ? notice : "No se guardó: falta un dato o ese nombre ya existe.";
        return RedirectToPage();
    }
}
