using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Application.Cuentas;

namespace Timeblock.Api.Controllers;

[ApiController]
[Route("api/sesion")]
public sealed class SesionController(SesionesService sesiones) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<SesionResponse>> Iniciar(IniciarSesionRequest request, CancellationToken ct)
    {
        // Una sesión existente no se reutiliza para autenticar a otra persona.
        if (User.Identity?.IsAuthenticated == true)
        {
            return Conflict(new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Ya existe una sesión",
                Detail = "Cierra la sesión actual antes de iniciar otra."
            });
        }

        // La cookie inválida se retira en esta respuesta; se puede reintentar.
        if (HttpContext.Items.ContainsKey(AutenticacionConfiguration.SesionRechazada))
        {
            return Unauthorized();
        }

        SesionActual? sesion = await sesiones.IniciarAsync(request.Usuario, request.Contrasena, ct);
        if (sesion is null)
        {
            return Unauthorized();
        }

        var identidad = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, sesion.CuentaId.ToString()),
            new Claim(ClaimTypes.Name, sesion.Usuario),
            new Claim(ClaimTypes.Role, sesion.Rol),
            new Claim(AutenticacionConfiguration.VersionClaim, sesion.VersionSeguridad.ToString())
        ], CookieAuthenticationDefaults.AuthenticationScheme);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identidad),
            new AuthenticationProperties { IsPersistent = false, AllowRefresh = true });

        return Ok(SesionResponse.Desde(sesion));
    }

    [Authorize]
    [HttpGet]
    public async Task<ActionResult<SesionResponse>> Obtener(CancellationToken ct)
    {
        if (!AutenticacionConfiguration.LeerIdentidad(User, out Guid id, out Guid version))
        {
            return Unauthorized();
        }

        SesionActual? sesion = await sesiones.ObtenerActualAsync(id, version, ct);
        return sesion is null ? Unauthorized() : Ok(SesionResponse.Desde(sesion));
    }

    [HttpDelete]
    public async Task<IActionResult> Cerrar()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [Authorize]
    [HttpPut("contrasena")]
    public async Task<IActionResult> CambiarContrasena(CambiarContrasenaRequest request, CancellationToken ct)
    {
        if (!AutenticacionConfiguration.LeerIdentidad(User, out Guid id, out Guid version))
        {
            return Unauthorized();
        }

        bool cambiada = await sesiones.CambiarContrasenaAsync(id, version, request.Actual, request.Nueva, ct);
        if (!cambiada)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "No se pudo cambiar la contraseña",
                Detail = "Comprueba la contraseña actual y el estado de la cuenta."
            });
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }
}

public sealed class IniciarSesionRequest
{
    public string? Usuario { get; init; }
    public string? Contrasena { get; init; }
}

public sealed class CambiarContrasenaRequest
{
    public string? Actual { get; init; }
    public string? Nueva { get; init; }
}

public sealed record SesionResponse(Guid CuentaId, string Usuario, string Rol, Guid? PersonaId, string? Nombre)
{
    public static SesionResponse Desde(SesionActual sesion) =>
        new(sesion.CuentaId, sesion.Usuario, sesion.Rol, sesion.PersonaId, sesion.Nombre);
}
