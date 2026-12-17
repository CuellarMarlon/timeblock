using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Matriculas;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Matriculas;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "administrador,coordinador,estudiante")]
public sealed class MatriculasController(MatriculasService matriculas, IActorActual actor) : ControllerBase
{
    [HttpPost("api/programas/{programaId:guid}/matriculas")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType<MatriculaResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MatriculaResponse>> Crear(
        Guid programaId, CrearMatriculaRequest request, CancellationToken ct)
    {
        var created = MatriculaResponse.FromDomain(
            await matriculas.MatricularAsync(programaId, request.EstudianteId, ct));
        return CreatedAtAction(nameof(ListarPorPrograma), new { programaId }, created);
    }

    [HttpDelete("api/programas/{programaId:guid}/matriculas/{estudianteId:guid}")]
    [Authorize(Roles = "administrador")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Desmatricular(Guid programaId, Guid estudianteId, CancellationToken ct)
    {
        await matriculas.DesmatricularAsync(programaId, estudianteId, ct);
        return NoContent();
    }

    [HttpGet("api/programas/{programaId:guid}/matriculas")]
    [Authorize(Roles = "administrador,coordinador")]
    [ProducesResponseType<PagedResult<MatriculaResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<MatriculaResponse>>> ListarPorPrograma(
        Guid programaId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        if (!User.IsInRole("administrador") && !await actor.AtiendeProgramaAsync(programaId, ct)) return Forbid();
        var result = await matriculas.ListarPorProgramaAsync(programaId, page, pageSize, ct);
        return Ok(result.Map(MatriculaResponse.FromDomain));
    }

    [HttpGet("api/estudiantes/{estudianteId:guid}/matriculas")]
    [ProducesResponseType<PagedResult<MatriculaResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<MatriculaResponse>>> ListarPorEstudiante(
        Guid estudianteId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        bool coordinador = User.IsInRole("coordinador") && !User.IsInRole("administrador");
        if (User.IsInRole("estudiante") && !User.IsInRole("administrador") && actor.PersonaId != estudianteId)
            return Forbid();
        if (coordinador && !await actor.AtiendeEstudianteAsync(estudianteId, ct)) return Forbid();
        var result = await matriculas.ListarPorEstudianteAsync(estudianteId, page, pageSize, ct,
            coordinador ? actor.PersonaId : null, coordinador ? actor.FechaUtc : null);
        return Ok(result.Map(MatriculaResponse.FromDomain));
    }

    [HttpGet("api/matriculas")]
    [ProducesResponseType<PagedResult<MatriculaResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<MatriculaResponse>>> Listar(
        [FromQuery] Guid? estudianteId,
        [FromQuery] Guid? programaId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        bool coordinador = User.IsInRole("coordinador") && !User.IsInRole("administrador");
        if (User.IsInRole("estudiante") && !User.IsInRole("administrador"))
        {
            if (estudianteId is { } solicitado && solicitado != actor.PersonaId) return Forbid();
            estudianteId = actor.PersonaId;
        }
        if (coordinador && programaId is { } programa && !await actor.AtiendeProgramaAsync(programa, ct))
            return Forbid();
        var result = await matriculas.ListarAsync(estudianteId, programaId, page, pageSize, ct,
            coordinador ? actor.PersonaId : null, coordinador ? actor.FechaUtc : null);

        return Ok(result.Map(MatriculaResponse.FromDomain));
    }
}
