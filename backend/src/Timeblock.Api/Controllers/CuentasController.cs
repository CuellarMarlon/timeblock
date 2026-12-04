using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Contracts.Common;
using Timeblock.Api.Contracts.Personas;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Personas;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "administrador")]
[Route("api/cuentas")]
public sealed class CuentasController(CuentasService cuentas, PanelCuentasService panel) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PageResponse<CuentaResumen>>> Listar(
        [FromQuery] Guid? personaId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var resultado = await panel.ListarAsync(personaId, page, pageSize, ct);
        return Ok(new PageResponse<CuentaResumen>(resultado.Items, resultado.Page, resultado.PageSize, resultado.TotalItems));
    }

    [HttpPost("persona")]
    public async Task<ActionResult<PersonaYCuentaResponse>> CrearPersonaYCuenta(
        CrearPersonaYCuentaRequest request, CancellationToken ct)
    {
        if (request.Persona is null || request.Persona.Perfil is null)
            return BadRequest(new ProblemDetails { Status = 400, Title = "La persona y su perfil son obligatorios." });
        PersonaYCuentaCreada resultado = await panel.CrearAsync(
            PersonaRequestMapper.ToCommand(request.Persona), request.Usuario, request.Contrasena, ct);
        var response = new PersonaYCuentaResponse(PersonaResponse.FromDomain(resultado.Persona), resultado.Cuenta);
        return CreatedAtAction(nameof(Obtener), new { cuentaId = resultado.Cuenta.Id }, response);
    }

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

public sealed record CrearPersonaYCuentaRequest(CrearPersonaRequest? Persona, string? Usuario, string? Contrasena);

public sealed record PersonaYCuentaResponse(PersonaResponse Persona, CuentaCreada Cuenta);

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
