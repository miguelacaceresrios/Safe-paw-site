using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace SafePaw.Web.Pages;

// Sin esto, un POST rechazado por el token antifalsificación volvería a rechazarse al mostrar el error.
[IgnoreAntiforgeryToken]
public sealed class ErrorModel : PageModel
{
    [BindProperty(SupportsGet = true)] public int Codigo { get; set; }

    public string Heading => Codigo switch
    {
        404 => "No encontramos esa página",
        429 => "Demasiados intentos",
        _ => "Algo salió mal",
    };

    public string Detail => Codigo switch
    {
        404 => "Revisa que el enlace esté completo.",
        429 => "Espera un minuto y vuelve a intentarlo.",
        _ => "Vuelve a intentarlo. Si sigue igual, llámanos.",
    };

    public void OnGet()
    {
    }

    public void OnPost()
    {
    }
}
