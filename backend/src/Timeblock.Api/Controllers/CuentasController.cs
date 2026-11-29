using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Application.Cuentas;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "administrador")]
[Route("api/cuentas")]
public sealed class CuentasController(CuentasService cuentas) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<CuentaCreada>> Crear(CrearCuentaRequest request, CancellationToken ct)
    {
        CuentaCreada cuenta = await cuentas.CrearParaPersonaAsync(
            request.PersonaId, request.Usuario, request.Contrasena, ct);
        return CreatedAtAction(nameof(Obtener), new { cuentaId = cuenta.Id }, cuenta);
    }

    [HttpGet("{cuentaId:guid}")]
    public async Task<ActionResult<CuentaResumen>> Obtener(Guid cuentaId, CancellationToken ct) =>
        Ok(await cuentas.ObtenerAsync(cuentaId, ct));

    [HttpPut("{cuentaId:guid}/estado")]
    public async Task<IActionResult> CambiarEstado(Guid cuentaId, CambiarEstadoCuentaRequest request, CancellationToken ct)
    {
        if (request.Activa is null)
        {
            return BadRequest(new ProblemDetails { Status = 400, Title = "El estado activa es obligatorio." });
        }

        await cuentas.CambiarEstadoAsync(cuentaId, request.Activa.Value, ct);
        return NoContent();
    }

    [HttpPut("{cuentaId:guid}/contrasena")]
    public async Task<IActionResult> RestablecerContrasena(Guid cuentaId, RestablecerContrasenaRequest request, CancellationToken ct)
    {
        await cuentas.RestablecerContrasenaAsync(cuentaId, request.Nueva, ct);
        return NoContent();
    }
}

public sealed class CrearCuentaRequest
{
    public Guid PersonaId { get; init; }
    public string? Usuario { get; init; }
    public string? Contrasena { get; init; }
}

public sealed class CambiarEstadoCuentaRequest
{
    public bool? Activa { get; init; }
}

public sealed class RestablecerContrasenaRequest
{
    public string? Nueva { get; init; }
}
