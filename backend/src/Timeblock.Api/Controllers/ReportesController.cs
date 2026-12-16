using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Reportes;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Controllers;

/// <summary>
/// Reportes de horarios y bloques (M6-23, RF35–RF37 y RF39). El jefe consulta
/// todos los programas; el coordinador solo los que atiende con una autorización
/// vigente. El administrador y el estudiante no tienen acceso.
/// </summary>
[ApiController]
[Authorize(Roles = "coordinador,jefeDepartamento")]
[Route("api/reportes")]
public sealed class ReportesController(ReportesService reportes, ReportesAsistenciaService asistencia, IActorActual actor) : ControllerBase
{
    [HttpGet("asistencia-desempeno")]
    [ProducesResponseType<ReportesAsistenciaResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ReportesAsistenciaResponse>> AsistenciaDesempeno(
        [FromQuery] Guid programaId, [FromQuery] string? periodoAcademico,
        [FromQuery] Guid? horarioId, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta,
        CancellationToken ct)
    {
        if (EsSoloCoordinador() && programaId != Guid.Empty && !await actor.AtiendeProgramaAsync(programaId, ct))
            return Forbid();
        var resultado = await asistencia.ObtenerAsync(
            new FiltroReporteAsistencia(programaId, periodoAcademico, horarioId, desde, hasta, Alcance()), ct);
        return Ok(ReportesAsistenciaResponse.From(resultado));
    }

    [HttpGet("horarios-generados")]
    [ProducesResponseType<PagedResult<HorarioGeneradoReporteResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<HorarioGeneradoReporteResponse>>> HorariosGenerados(
        [FromQuery] Guid programaId,
        [FromQuery] string? periodoAcademico,
        [FromQuery] EstadoHorario? estado,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        if (EsSoloCoordinador() && programaId != Guid.Empty &&
            !await actor.AtiendeProgramaAsync(programaId, ct))
        {
            return Forbid();
        }

        PagedResult<HorarioGeneradoReporte> resultado = await reportes.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(programaId, periodoAcademico, estado, Alcance()),
            page, pageSize, ct);

        return Ok(resultado.Map(HorarioGeneradoReporteResponse.From));
    }

    [HttpGet("bloques-mas-impartidos")]
    [ProducesResponseType<IReadOnlyList<BloqueMasImpartidoResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<BloqueMasImpartidoResponse>>> BloquesMasImpartidos(
        [FromQuery] Guid programaId,
        [FromQuery] NivelComplejidad? complejidad,
        [FromQuery] Guid? asignaturaId,
        [FromQuery] string? periodoAcademico,
        [FromQuery] int? limite,
        CancellationToken ct)
    {
        if (EsSoloCoordinador() && programaId != Guid.Empty &&
            !await actor.AtiendeProgramaAsync(programaId, ct))
        {
            return Forbid();
        }

        IReadOnlyList<BloqueMasImpartidoReporte> resultado = await reportes.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(
                programaId,
                complejidad,
                asignaturaId,
                periodoAcademico,
                limite ?? ReporteLimites.BloquesMasImpartidosPredeterminado,
                Alcance()),
            ct);

        return Ok(resultado.Select(BloqueMasImpartidoResponse.From).ToArray());
    }

    [HttpGet("horarios-validados")]
    [ProducesResponseType<PagedResult<HorarioValidadoResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<HorarioValidadoResponse>>> HorariosValidados(
        [FromQuery] Guid coordinadorId,
        [FromQuery] Guid? programaId,
        [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        if (EsSoloCoordinador() && programaId is { } programa && programa != Guid.Empty &&
            !await actor.AtiendeProgramaAsync(programa, ct))
        {
            return Forbid();
        }

        PagedResult<HorarioValidadoReporte> resultado = await reportes.ListarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(coordinadorId, programaId, desde, hasta, Alcance()),
            page, pageSize, ct);

        return Ok(resultado.Map(HorarioValidadoResponse.From));
    }

    [HttpGet("comparacion-programas")]
    [ProducesResponseType<IReadOnlyList<ComparacionProgramaResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ComparacionProgramaResponse>>> ComparacionProgramas(
        [FromQuery] Guid[] programaIds,
        [FromQuery] string? periodoAcademico,
        CancellationToken ct)
    {
        Guid[] solicitados = programaIds ?? [];
        if (EsSoloCoordinador())
        {
            foreach (Guid programa in solicitados.Where(programa => programa != Guid.Empty))
            {
                if (!await actor.AtiendeProgramaAsync(programa, ct)) return Forbid();
            }
        }

        IReadOnlyList<ComparacionProgramaReporte> resultado = await reportes.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter(solicitados, periodoAcademico, Alcance()), ct);

        return Ok(resultado.Select(ComparacionProgramaResponse.From).ToArray());
    }

    private bool EsSoloCoordinador() =>
        User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento");

    private AlcanceReporte Alcance() =>
        EsSoloCoordinador()
            ? new AlcanceReporte(actor.PersonaId, actor.FechaUtc)
            : AlcanceReporte.Global;
}
