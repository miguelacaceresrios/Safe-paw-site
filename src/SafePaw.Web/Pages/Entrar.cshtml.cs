using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SafePaw.Web.Data;

namespace SafePaw.Web.Pages;

public sealed class EntrarModel(StaffStore staff) : PageModel
{
    [BindProperty, Required(ErrorMessage = "Escribe tu correo.")] public string Email { get; set; } = "";
    [BindProperty, Required(ErrorMessage = "Escribe tu contraseña.")] public string Password { get; set; } = "";

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync(string? returnUrl)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (!await staff.VerifyAsync(Email, Password))
        {
            ModelState.AddModelError("", "Correo o contraseña incorrectos.");
            return Page();
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, Email.Trim())], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));

        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/panel");
    }
}
