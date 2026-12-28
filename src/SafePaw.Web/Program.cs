using System.Threading.RateLimiting;
using Dapper;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Npgsql;
using SafePaw.Core;
using SafePaw.Web;
using SafePaw.Web.Data;
using SafePaw.Web.Email;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddOptions<ClinicOptions>().BindConfiguration("Clinic").ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddOptions<SmtpOptions>().BindConfiguration("Smtp").ValidateDataAnnotations().ValidateOnStart();

builder.Services.AddSingleton(_ => NpgsqlDataSource.Create(
    config.GetConnectionString("SafePaw") ?? throw new InvalidOperationException("Falta ConnectionStrings:SafePaw.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(BookingRules.Default);
builder.Services.AddSingleton(services => new ClinicClock(
    TimeZoneInfo.FindSystemTimeZoneById(services.GetRequiredService<IOptions<ClinicOptions>>().Value.TimeZone)));
builder.Services.AddSingleton<ClinicFormat>();
builder.Services.AddSingleton<Messages>();
builder.Services.AddSingleton<AppointmentStore>();
builder.Services.AddSingleton<ClinicStore>();
builder.Services.AddSingleton<StaffStore>();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddHostedService<OutboxWorker>();

builder.Services.AddRazorPages(options => options.Conventions.AuthorizeFolder("/Panel"));
builder.Services.AddAuthorization();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/entrar";
    options.Cookie.Name = "safepaw";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.ExpireTimeSpan = TimeSpan.FromHours(10);
});

if (config["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    // Sin esto, cada despliegue cerraría la sesión de todo el personal.
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

var postsPerMinute = config.GetValue("RateLimit:PostsPerMinute", 10);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var guarded = HttpMethods.IsPost(context.Request.Method)
            && (context.Request.Path.StartsWithSegments("/entrar") || context.Request.Path.StartsWithSegments("/reservar"));

        return guarded
            ? RateLimitPartition.GetFixedWindowLimiter(
                $"{context.Request.Path}|{context.Connection.RemoteIpAddress}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = postsPerMinute, Window = TimeSpan.FromMinutes(1) })
            : RateLimitPartition.GetNoLimiter("libre");
    });
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
}

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.ContentSecurityPolicy =
        "default-src 'self'; style-src 'self' https://api.fontshare.com; font-src https://cdn.fontshare.com; "
        + "script-src 'none'; frame-ancestors 'none'; form-action 'self'; base-uri 'none'";
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "no-referrer"; // El enlace de una cita es secreto y no debe salir del sitio.
    await next();
});

app.UseStatusCodePagesWithReExecute("/error", "?codigo={0}");
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();
app.MapGet("/salud", async (NpgsqlDataSource db) =>
{
    try
    {
        await using var connection = await db.OpenConnectionAsync();
        await connection.ExecuteAsync("select 1");
        return Results.Ok(new { estado = "bien" });
    }
    catch (NpgsqlException)
    {
        return Results.Json(new { estado = "sin base de datos" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

var database = app.Services.GetRequiredService<NpgsqlDataSource>();
await Migrator.RunAsync(database);

if (config.GetValue<bool>("Demo:Seed"))
{
    await DemoData.SeedAsync(database);
}

if (config["Staff:Email"] is { Length: > 0 } staffEmail && config["Staff:Password"] is { Length: > 0 } staffPassword)
{
    await app.Services.GetRequiredService<StaffStore>().EnsureFirstAsync(staffEmail, staffPassword);
}

await app.RunAsync();

public partial class Program;
