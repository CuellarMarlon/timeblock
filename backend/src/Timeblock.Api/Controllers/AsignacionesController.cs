using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Contracts.Asignaciones;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Common.Pagination;

namespace Timeblock.Api.Controllers;

[ApiController]
public sealed class AsignacionesController(AsignacionesService asignaciones, TimeProvider reloj)
    : ControllerBase
{
    /// <summary>
    /// Asigna el horario a cada estudiante por separado y devuelve el resultado
    /// de cada uno, aunque algunos se rechacen.
    /// </summary>
    [HttpPost("api/horarios/{horarioId:guid}/asignaciones")]
    [ProducesResponseType<AsignarHorarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AsignarHorarioResponse>> Asignar(
        Guid horarioId,
        AsignarHorarioRequest request,
        CancellationToken ct)
    {
        IReadOnlyList<ResultadoAsignacion> resultados = await asignaciones.AsignarAsync(
            horarioId,
            new AsignarHorarioCommand(request.CoordinadorId, request.EstudiantesIds),
            ct);

        return Ok(AsignarHorarioResponse.From(resultados));
    }

    [HttpPost("api/horarios/{horarioId:guid}/asignaciones/{estudianteId:guid}/cierre")]
    [ProducesResponseType<AsignacionResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AsignacionResponse>> Cerrar(
        Guid horarioId,
        Guid estudianteId,
        CerrarAsignacionRequest request,
        CancellationToken ct)
    {
        AsignacionDetalle cerrada = await asignaciones.CerrarAsync(
            horarioId, estudianteId, new CerrarAsignacionCommand(request.CoordinadorId), ct);

        return Ok(AsignacionResponse.From(cerrada, reloj.GetUtcNow()));
    }

    [HttpGet("api/horarios/{horarioId:guid}/asignaciones")]
    [ProducesResponseType<PagedResult<AsignacionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<AsignacionResponse>>> ListarPorHorario(
        Guid horarioId,
        [FromQuery] bool? vigentes,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        DateTimeOffset ahora = reloj.GetUtcNow();
        PagedResult<AsignacionDetalle> resultado =
            await asignaciones.ListarPorHorarioAsync(horarioId, vigentes, page, pageSize, ct);
        return Ok(resultado.Map(detalle => AsignacionResponse.From(detalle, ahora)));
    }

    [HttpGet("api/estudiantes/{estudianteId:guid}/asignaciones")]
    [ProducesResponseType<PagedResult<AsignacionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<AsignacionResponse>>> ListarPorEstudiante(
        Guid estudianteId,
        [FromQuery] bool? vigentes,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        DateTimeOffset ahora = reloj.GetUtcNow();
        PagedResult<AsignacionDetalle> resultado =
            await asignaciones.ListarPorEstudianteAsync(estudianteId, vigentes, page, pageSize, ct);
        return Ok(resultado.Map(detalle => AsignacionResponse.From(detalle, ahora)));
    }
}
