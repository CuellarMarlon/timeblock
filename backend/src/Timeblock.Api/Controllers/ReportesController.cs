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
/// Reportes de horarios y bloques (M6-23, RF35–RF37 y RF39) con ordenación de
/// cada columna (M6-24, RF44) y datos para gráficos (RF43). El jefe consulta
/// todos los programas; el coordinador solo los que atiende con una autorización
/// vigente. El administrador y el estudiante no tienen acceso.
/// </summary>
[ApiController]
[Authorize(Roles = "coordinador,jefeDepartamento")]
[Route("api/reportes")]
public sealed class ReportesController(
    ReportesService reportes,
    ReportesAsistenciaService asistencia,
    AccesoReportes acceso) : ControllerBase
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
        if (!await acceso.PuedeConsultarAsync(User, [programaId], ct))
            return Forbid();
        var resultado = await asistencia.ObtenerAsync(
            new FiltroReporteAsistencia(programaId, periodoAcademico, horarioId, desde, hasta, acceso.Alcance(User)), ct);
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
        [FromQuery] string? ordenarPor,
        [FromQuery] string? direccion,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        if (!await acceso.PuedeConsultarAsync(User, [programaId], ct)) return Forbid();

        ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.HorariosGenerados);
        PagedResult<HorarioGeneradoReporte> resultado = await reportes.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(programaId, periodoAcademico, estado, acceso.Alcance(User), orden),
            page, pageSize, ct);

        return Ok(resultado.Map(HorarioGeneradoReporteResponse.From));
    }

    [HttpGet("horarios-generados/graficos")]
    [ProducesResponseType<GraficosResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GraficosResponse>> GraficosHorariosGenerados(
        [FromQuery] Guid programaId,
        [FromQuery] string? periodoAcademico,
        [FromQuery] EstadoHorario? estado,
        CancellationToken ct)
    {
        if (!await acceso.PuedeConsultarAsync(User, [programaId], ct)) return Forbid();

        return Ok(GraficosResponse.From(await reportes.ObtenerGraficosHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(programaId, periodoAcademico, estado, acceso.Alcance(User)), ct)));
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
        [FromQuery] string? ordenarPor,
        [FromQuery] string? direccion,
        CancellationToken ct)
    {
        if (!await acceso.PuedeConsultarAsync(User, [programaId], ct)) return Forbid();

        ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.BloquesMasImpartidos);
        IReadOnlyList<BloqueMasImpartidoReporte> resultado = await reportes.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(
                programaId,
                complejidad,
                asignaturaId,
                periodoAcademico,
                limite ?? ReporteLimites.BloquesMasImpartidosPredeterminado,
                acceso.Alcance(User),
                orden),
            ct);

        return Ok(resultado.Select(BloqueMasImpartidoResponse.From).ToArray());
    }

    [HttpGet("bloques-mas-impartidos/graficos")]
    [ProducesResponseType<GraficosResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GraficosResponse>> GraficosBloquesMasImpartidos(
        [FromQuery] Guid programaId,
        [FromQuery] NivelComplejidad? complejidad,
        [FromQuery] Guid? asignaturaId,
        [FromQuery] string? periodoAcademico,
        [FromQuery] int? limite,
        CancellationToken ct)
    {
        if (!await acceso.PuedeConsultarAsync(User, [programaId], ct)) return Forbid();

        return Ok(GraficosResponse.From(await reportes.ObtenerGraficosBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(
                programaId,
                complejidad,
                asignaturaId,
                periodoAcademico,
                limite ?? ReporteLimites.BloquesMasImpartidosPredeterminado,
                acceso.Alcance(User)),
            ct)));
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
        [FromQuery] string? ordenarPor,
        [FromQuery] string? direccion,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        if (!await acceso.PuedeConsultarAsync(User, programaId is { } p ? [p] : [], ct)) return Forbid();

        ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.HorariosValidados);
        PagedResult<HorarioValidadoReporte> resultado = await reportes.ListarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(coordinadorId, programaId, desde, hasta, acceso.Alcance(User), orden),
            page, pageSize, ct);

        return Ok(resultado.Map(HorarioValidadoResponse.From));
    }

    [HttpGet("horarios-validados/graficos")]
    [ProducesResponseType<GraficosResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GraficosResponse>> GraficosHorariosValidados(
        [FromQuery] Guid coordinadorId,
        [FromQuery] Guid? programaId,
        [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta,
        CancellationToken ct)
    {
        if (!await acceso.PuedeConsultarAsync(User, programaId is { } p ? [p] : [], ct)) return Forbid();

        return Ok(GraficosResponse.From(await reportes.ObtenerGraficosHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(coordinadorId, programaId, desde, hasta, acceso.Alcance(User)), ct)));
    }

    [HttpGet("comparacion-programas")]
    [ProducesResponseType<IReadOnlyList<ComparacionProgramaResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ComparacionProgramaResponse>>> ComparacionProgramas(
        [FromQuery] Guid[] programaIds,
        [FromQuery] string? periodoAcademico,
        [FromQuery] string? ordenarPor,
        [FromQuery] string? direccion,
        CancellationToken ct)
    {
        Guid[] solicitados = programaIds ?? [];
        if (!await acceso.PuedeConsultarAsync(User, solicitados, ct)) return Forbid();

        ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.ComparacionProgramas);
        IReadOnlyList<ComparacionProgramaReporte> resultado = await reportes.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter(solicitados, periodoAcademico, acceso.Alcance(User), orden), ct);

        return Ok(resultado.Select(ComparacionProgramaResponse.From).ToArray());
    }

    [HttpGet("comparacion-programas/graficos")]
    [ProducesResponseType<GraficosResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GraficosResponse>> GraficosComparacionProgramas(
        [FromQuery] Guid[] programaIds,
        [FromQuery] string? periodoAcademico,
        CancellationToken ct)
    {
        Guid[] solicitados = programaIds ?? [];
        if (!await acceso.PuedeConsultarAsync(User, solicitados, ct)) return Forbid();

        return Ok(GraficosResponse.From(await reportes.ObtenerGraficosComparacionProgramasAsync(
            new ReporteComparacionProgramasFilter(solicitados, periodoAcademico, acceso.Alcance(User)), ct)));
    }
}
