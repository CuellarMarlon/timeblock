using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using Timeblock.Application.Cuentas;

namespace Timeblock.Api.Authentication;

public static class AutenticacionConfiguration
{
    public const string VersionClaim = "timeblock:version";
    public const string SesionRechazada = "timeblock:sesion-rechazada";
    public const string SesionValidada = "timeblock:sesion-validada";

    public static IServiceCollection AddTimeblockAutenticacion(
        this IServiceCollection services,
        IWebHostEnvironment entorno)
    {
        services.AddSingleton<AlmacenSesionesEnMemoria>();
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "timeblock.sesion";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = entorno.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
                options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
                options.Events.OnValidatePrincipal = ValidarPrincipalAsync;
            });
        services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
            .Configure<AlmacenSesionesEnMemoria>((options, almacen) => options.SessionStore = almacen);
        return services;
    }

    public static bool LeerIdentidad(ClaimsPrincipal? principal, out Guid cuentaId, out Guid version)
    {
        cuentaId = Guid.Empty;
        version = Guid.Empty;
        return Guid.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out cuentaId)
            && Guid.TryParse(principal?.FindFirstValue(VersionClaim), out version);
    }

    private static async Task ValidarPrincipalAsync(CookieValidatePrincipalContext contexto)
    {
        SesionActual? actual = null;
        if (LeerIdentidad(contexto.Principal, out Guid cuentaId, out Guid version))
        {
            var sesiones = contexto.HttpContext.RequestServices.GetRequiredService<SesionesService>();
            actual = await sesiones.ObtenerActualAsync(cuentaId, version, contexto.HttpContext.RequestAborted);
        }

        if (actual is null || !contexto.Principal!.IsInRole(actual.Rol))
        {
            contexto.HttpContext.Items[SesionRechazada] = true;
            contexto.RejectPrincipal();
            await contexto.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        contexto.HttpContext.Items[SesionValidada] = actual;
    }
}
