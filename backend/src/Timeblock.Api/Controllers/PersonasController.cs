using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Common;
using Timeblock.Api.Contracts.Personas;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Personas;
using Timeblock.Domain.Personas;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/personas")]
public sealed class PersonasController(PersonasService personas, IActorActual actor) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<PersonaResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PersonaResponse>> Crear(
        CrearPersonaRequest request, CancellationToken ct)
    {
        var created = PersonaResponse.FromDomain(await personas.CrearAsync(
            PersonaRequestMapper.ToCommand(request), ct));
        return CreatedAtAction(nameof(Obtener), new { personaId = created.Id }, created);
    }

    [HttpGet]
    [Authorize(Roles = "administrador,coordinador,jefeDepartamento")]
    [ProducesResponseType<PageResponse<PersonaResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PageResponse<PersonaResponse>>> Listar(
        [FromQuery] string? nombre,
        [FromQuery] string? tipoPerfil,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var type = ParseTipoPerfil(tipoPerfil);
        if (User.IsInRole("jefeDepartamento") && !User.IsInRole("administrador") &&
            !User.IsInRole("coordinador") && type != TipoPerfil.Coordinador)
            return Forbid();
        bool esCoordinador = User.IsInRole("coordinador") && !User.IsInRole("administrador");
        var filtro = new PersonaFilter(nombre, type, page, pageSize,
            esCoordinador ? actor.PersonaId : null, esCoordinador ? actor.FechaUtc : null);
        var result = await personas.ListarAsync(filtro, ct);
        return Ok(new PageResponse<PersonaResponse>(result.Items.Select(PersonaResponse.FromDomain).ToArray(),
            result.Page, result.PageSize, result.TotalItems));
    }

    [HttpGet("{personaId:guid}")]
    [ProducesResponseType<PersonaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PersonaResponse>> Obtener(Guid personaId, CancellationToken ct)
    {
        if (!User.IsInRole("administrador") && actor.PersonaId != personaId &&
            !(User.IsInRole("coordinador") &&
                (await actor.AtiendeEstudianteAsync(personaId, ct) || await actor.ComparteProgramaAsync(personaId, ct))))
            return Forbid();
        return Ok(PersonaResponse.FromDomain(await personas.ObtenerAsync(personaId, ct)));
    }

    [HttpPut("{personaId:guid}/estado")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<PersonaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PersonaResponse>> CambiarEstado(Guid personaId, ActualizarEstadoRequest request, CancellationToken ct) =>
        Ok(PersonaResponse.FromDomain(await personas.CambiarEstadoAsync(personaId, request.Activo, ct)));

    [HttpDelete("{personaId:guid}")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Eliminar(Guid personaId, CancellationToken ct)
    {
        await personas.EliminarAsync(personaId, ct);
        return NoContent();
    }

    [HttpPut("{personaId:guid}")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<PersonaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PersonaResponse>> Actualizar(Guid personaId, ActualizarPersonaRequest request, CancellationToken ct) =>
        Ok(PersonaResponse.FromDomain(await personas.ActualizarNombreAsync(personaId, request.Nombre, ct)));

    [HttpPut("{personaId:guid}/perfil")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<PersonaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PersonaResponse>> ActualizarPerfil(Guid personaId, PerfilRequest request, CancellationToken ct) =>
        Ok(PersonaResponse.FromDomain(await personas.ActualizarPerfilAsync(
            personaId, PersonaRequestMapper.ToCommand(request), ct)));

    private static TipoPerfil? ParseTipoPerfil(string? value)
    {
        if (value is null) return null;
        return value switch
        {
            "estudiante" => TipoPerfil.Estudiante,
            "coordinador" => TipoPerfil.Coordinador,
            "jefeDepartamento" => TipoPerfil.JefeDepartamento,
            _ => throw new InvalidRequestException("tipoPerfil debe ser estudiante, coordinador o jefeDepartamento.")
        };
    }
}
