using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Personas;
using Timeblock.Application.Personas;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "administrador,coordinador")]
[Route("api/coordinadores/{coordinadorId:guid}/autorizaciones")]
public sealed class AutorizacionesController(PersonasService personas, IActorActual actor) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<AutorizacionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AutorizacionResponse>> Crear(
        Guid coordinadorId, CrearAutorizacionRequest request, CancellationToken ct)
    {
        var result = await personas.CrearAutorizacionAsync(coordinadorId, request.ProgramaId,
            request.FechaInicio, request.FechaFin, request.PuedeGenerar, request.PuedeValidar, ct);
        var response = AutorizacionResponse.FromDomain(result);
        return CreatedAtAction(nameof(Listar), new { coordinadorId, programaId = response.ProgramaId }, response);
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AutorizacionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<AutorizacionResponse>>> Listar(
        Guid coordinadorId, [FromQuery] Guid? programaId, [FromQuery] DateOnly? vigenteEn, CancellationToken ct)
    {
        if (User.IsInRole("coordinador") && !User.IsInRole("administrador") && actor.PersonaId != coordinadorId)
            return Forbid();
        var list = await personas.ListarAutorizacionesAsync(coordinadorId,
            new AutorizacionFilter(programaId, vigenteEn), ct);
        return Ok(list.Select(AutorizacionResponse.FromDomain).ToArray());
    }

    [HttpPut("{programaId:guid}/{fechaInicio}")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<AutorizacionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AutorizacionResponse>> Actualizar(
        Guid coordinadorId, Guid programaId, DateOnly fechaInicio,
        ActualizarAutorizacionRequest request, CancellationToken ct)
    {
        var result = await personas.ActualizarAutorizacionAsync(coordinadorId, programaId, fechaInicio,
            request.FechaFin, request.PuedeGenerar, request.PuedeValidar, ct);
        return Ok(AutorizacionResponse.FromDomain(result));
    }

    [HttpDelete("{programaId:guid}/{fechaInicio}")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Eliminar(Guid coordinadorId, Guid programaId, DateOnly fechaInicio, CancellationToken ct)
    {
        await personas.EliminarAutorizacionAsync(coordinadorId, programaId, fechaInicio, ct);
        return NoContent();
    }
}
