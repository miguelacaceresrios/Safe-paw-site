using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;
using SafePaw.Core;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages;

public sealed class ReservarModel(
    ClinicStore clinic, AppointmentStore appointments, ClinicClock clock, BookingRules rules, TimeProvider time) : PageModel
{
    public static readonly IReadOnlyList<SelectListItem> SpeciesOptions =
        [.. new[] { "Perro", "Gato", "Ave", "Conejo", "Otro" }.Select(name => new SelectListItem(name, name))];

    [BindProperty(SupportsGet = true)] public int? Servicio { get; set; }
    [BindProperty(SupportsGet = true)] public int? Vet { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? Dia { get; set; }
    [BindProperty] public BookingInput Input { get; set; } = new();

    public IReadOnlyList<Service> Services { get; private set; } = [];
    public IReadOnlyList<Vet> Vets { get; private set; } = [];
    public IReadOnlyList<DateTime> Slots { get; private set; } = [];
    public DateOnly? NextDay { get; private set; }

    public DateOnly FirstDay => clock.DayOf(time.GetUtcNow().UtcDateTime);
    public DateOnly LastDay => FirstDay.AddDays(rules.MaxDaysAhead);
    public DateOnly Day => Dia is { } day && day >= FirstDay && day <= LastDay ? day : FirstDay;
    public bool Searched => Servicio is not null && Vet is not null;

    public async Task OnGetAsync()
    {
        ModelState.Clear();
        await LoadAsync();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (Servicio is not { } service || Vet is not { } vet)
        {
            return RedirectToPage();
        }

        if (ModelState.IsValid)
        {
            var result = await appointments.BookAsync(new BookingRequest(
                service, vet, Input.StartsAt!.Value.ToUniversalTime(),
                Input.OwnerName.Trim(), Input.Email, Input.Phone.Trim(),
                Input.PetName.Trim(), Input.Species, Input.Reason.Trim()));

            if (result.Token is { } token)
            {
                TempData["Notice"] = "Cita confirmada. Te enviamos los datos al correo.";
                return RedirectToPage("/Cita", new { token });
            }

            ModelState.AddModelError("", result.Error == BookingError.TooManyPending
                ? "Ese correo ya tiene cinco citas pendientes. Cancela una o llámanos."
                : "Esa hora ya no está libre. Escoge otra; tus datos siguen aquí.");
        }

        await LoadAsync();
        return Page();
    }

    private async Task LoadAsync()
    {
        Services = await clinic.ServicesAsync(onlyActive: true);
        Vets = await clinic.VetsAsync(onlyActive: true);

        if (Servicio is { } service && Vet is { } vet)
        {
            Slots = await appointments.FreeSlotsAsync(service, vet, Day);
            if (Slots.Count == 0)
            {
                NextDay = await appointments.NextDayWithSlotsAsync(service, vet, Day);
            }
        }
    }

    public sealed class BookingInput
    {
        [Required(ErrorMessage = "Escoge una hora.")]
        public DateTime? StartsAt { get; set; }

        [Required(ErrorMessage = "Escribe el nombre de tu mascota."), StringLength(60, ErrorMessage = "Máximo 60 letras.")]
        public string PetName { get; set; } = "";

        [Required, RegularExpression("Perro|Gato|Ave|Conejo|Otro", ErrorMessage = "Escoge una especie de la lista.")]
        public string Species { get; set; } = "Perro";

        [Required(ErrorMessage = "Cuéntanos el motivo en pocas palabras."), StringLength(500, ErrorMessage = "Máximo 500 letras.")]
        public string Reason { get; set; } = "";

        [Required(ErrorMessage = "Escribe tu nombre."), StringLength(100, ErrorMessage = "Máximo 100 letras.")]
        public string OwnerName { get; set; } = "";

        [Required(ErrorMessage = "Escribe tu correo."), EmailAddress(ErrorMessage = "Ese correo no parece válido."),
         StringLength(200, ErrorMessage = "Máximo 200 letras.")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Escribe un teléfono."),
         RegularExpression(@"\+?[0-9 \-]{7,20}", ErrorMessage = "Solo números, espacios y guiones.")]
        public string Phone { get; set; } = "";
    }
}
