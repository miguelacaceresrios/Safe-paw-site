using System.ComponentModel.DataAnnotations;

namespace SafePaw.Web;

public sealed class ClinicOptions
{
    [Required] public string Name { get; set; } = "Safe Paw";
    [Required] public string TimeZone { get; set; } = "America/Bogota";

    /// <summary>Dirección pública del sitio, para armar los enlaces de los correos.</summary>
    [Required, Url] public string PublicUrl { get; set; } = "http://localhost:8080";

    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
}

public sealed class SmtpOptions
{
    [Required] public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 1025;
    public bool UseTls { get; set; }
    public string User { get; set; } = "";
    public string Password { get; set; } = "";
    [Required, EmailAddress] public string From { get; set; } = "citas@safepaw.example";
}
