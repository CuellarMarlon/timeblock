using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Horarios;
using Timeblock.Api.Contracts.Revisiones;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Application.Revisiones;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "coordinador,jefeDepartamento")]
[Route("api")]
public sealed class RevisionesController(RevisionesService revisiones, IActorActual actor) : ControllerBase
{
    /// <summary>El jefe aprueba un horario en revisión o solicita una nueva generación.</summary>
    [HttpPost("horarios/{horarioId:guid}/revision")]
    [Authorize(Roles = "jefeDepartamento")]
    [ProducesResponseType<RevisionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RevisionResponse>> Revisar(
        Guid horarioId, RevisarHorarioRequest request, CancellationToken ct)
    {
        RevisionResponse creada = RevisionResponse.FromDetalle(await revisiones.RevisarAsync(
            new RevisarHorarioCommand(
                horarioId, actor.PersonaId, request.Decision, request.Observaciones, request.CriteriosNuevaGeneracion),
            ct));
        return CreatedAtAction(nameof(Obtener), new { revisionId = creada.Id }, creada);
    }

    /// <summary>
    /// Genera el horario sustituto de una revisión que solicitó otra generación. Si se
    /// genera, el original pasa a <c>RECHAZADO</c>; si no, queda en <c>REQUIERE_REGENERACION</c>.
    /// </summary>
    [HttpPost("revisiones/{revisionId:guid}/regenerar")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<HorarioResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HorarioResponse>> GenerarSustituto(
        Guid revisionId, DatosGeneracionRequest request, CancellationToken ct)
    {
        if (request.CoordinadorId != actor.PersonaId) return Forbid();
        HorarioResponse nuevo = HorarioResponse.FromDetalle(await revisiones.GenerarSustitutoAsync(
            new GenerarSustitutoCommand(revisionId, HorariosRequestMapper.ToDatos(request)), ct));
        return CreatedAtAction("Obtener", "Horarios", new { horarioId = nuevo.Id }, nuevo);
    }

    [HttpGet("revisiones")]
    [ProducesResponseType<PagedResult<RevisionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<RevisionResponse>>> Listar(
        [FromQuery] Guid? horarioId,
        [FromQuery] Guid? programaId,
        [FromQuery] DecisionRevision? decision,
        [FromQuery] bool? pendienteRegeneracion,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        bool coordinador = EsSoloCoordinador();
        if (coordinador && programaId is { } programa && !await actor.AtiendeProgramaAsync(programa, ct))
            return Forbid();

        PagedResult<RevisionDetalle> resultado = await revisiones.ListarAsync(
            new RevisionFilter(horarioId, programaId, decision, pendienteRegeneracion,
                coordinador ? actor.PersonaId : null, coordinador ? actor.FechaUtc : null),
            page, pageSize, ct);
        return Ok(resultado.Map(RevisionResponse.FromDetalle));
    }

    [HttpGet("revisiones/{revisionId:guid}")]
    [ProducesResponseType<RevisionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RevisionResponse>> Obtener(Guid revisionId, CancellationToken ct)
    {
        RevisionDetalle detalle = await revisiones.ObtenerAsync(revisionId, ct);
        if (EsSoloCoordinador() && !await actor.AtiendeProgramaAsync(detalle.ProgramaId, ct)) return Forbid();
        return Ok(RevisionResponse.FromDetalle(detalle));
    }

    private bool EsSoloCoordinador() => User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento");
}
