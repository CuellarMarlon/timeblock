using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;

namespace Timeblock.Application.Reportes;

/// <summary>
/// Reportes de horarios y bloques (M6-23, RF35–RF37 y RF39) y sus gráficos
/// (M6-24, RF43). Solo lee datos de PostgreSQL y aplica el alcance recibido del
/// controlador antes de agregar. La ordenación (RF44) de RF35 y RF37 la hace la
/// base de datos sobre todo el conjunto antes de paginar; la de RF36 y RF39, que
/// no se paginan, se hace sobre el resultado completo.
/// </summary>
public sealed class ReportesService(IReportesRepository reportes) : ICasoDeUso
{
    public async Task<PagedResult<HorarioGeneradoReporte>> ListarHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        filtro = ValidarHorariosGenerados(filtro);

        PageRequest pagina = PageRequest.Create(page, pageSize);
        await ComprobarProgramasExistentesAsync([filtro.ProgramaId], ct);

        return await reportes.ListarHorariosGeneradosAsync(filtro, pagina, ct);
    }

    public async Task<IReadOnlyList<GraficoReporte>> ObtenerGraficosHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro, CancellationToken ct)
    {
        filtro = ValidarHorariosGenerados(filtro) with { Orden = null };
        await ComprobarProgramasExistentesAsync([filtro.ProgramaId], ct);

        return ReporteGraficos.HorariosGenerados(
            await reportes.ObtenerResumenHorariosGeneradosAsync(filtro, ct));
    }

    public async Task<IReadOnlyList<BloqueMasImpartidoReporte>> ListarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro,
        CancellationToken ct)
    {
        filtro = await ValidarBloquesMasImpartidosAsync(filtro, ct);

        // El ranking (y el límite) se resuelven primero; el orden elegido solo
        // reordena las filas que ya entraron en el resultado.
        IReadOnlyList<BloqueMasImpartidoReporte> ranking =
            await reportes.ListarBloquesMasImpartidosAsync(filtro, ct);

        return ReporteOrdenador.Ordenar(ranking, filtro.Orden);
    }

    public async Task<IReadOnlyList<GraficoReporte>> ObtenerGraficosBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro, CancellationToken ct)
    {
        filtro = (await ValidarBloquesMasImpartidosAsync(filtro, ct)) with { Orden = null };

        return ReporteGraficos.BloquesMasImpartidos(
            await reportes.ListarBloquesMasImpartidosAsync(filtro, ct));
    }

    public async Task<PagedResult<HorarioValidadoReporte>> ListarHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ValidarHorariosValidados(filtro);

        PageRequest pagina = PageRequest.Create(page, pageSize);
        await ComprobarExistenciaHorariosValidadosAsync(filtro, ct);

        return await reportes.ListarHorariosValidadosAsync(filtro, pagina, ct);
    }

    public async Task<IReadOnlyList<GraficoReporte>> ObtenerGraficosHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro, CancellationToken ct)
    {
        ValidarHorariosValidados(filtro);
        filtro = filtro with { Orden = null };
        await ComprobarExistenciaHorariosValidadosAsync(filtro, ct);

        return ReporteGraficos.HorariosValidados(
            await reportes.ObtenerResumenHorariosValidadosAsync(filtro, ct));
    }

    public async Task<IReadOnlyList<ComparacionProgramaReporte>> CompararProgramasAsync(
        ReporteComparacionProgramasFilter filtro,
        CancellationToken ct)
    {
        filtro = await ValidarComparacionAsync(filtro, ct);

        return ReporteOrdenador.Ordenar(
            await reportes.CompararProgramasAsync(filtro, ct), filtro.Orden);
    }

    public async Task<IReadOnlyList<GraficoReporte>> ObtenerGraficosComparacionProgramasAsync(
        ReporteComparacionProgramasFilter filtro, CancellationToken ct)
    {
        filtro = (await ValidarComparacionAsync(filtro, ct)) with { Orden = null };

        return ReporteGraficos.ComparacionProgramas(
            await reportes.CompararProgramasAsync(filtro, ct));
    }

    private static ReporteHorariosGeneradosFilter ValidarHorariosGenerados(
        ReporteHorariosGeneradosFilter filtro)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.ProgramaId == Guid.Empty)
            throw new InvalidRequestException("programaId no es válido.");
        if (filtro.Estado is { } estado && !Enum.IsDefined(estado))
            throw new InvalidRequestException("estado no es válido.");
        ReporteOrdenResolver.Comprobar(filtro.Orden, ReporteColumnas.HorariosGenerados);

        return filtro with { PeriodoAcademico = NormalizarTexto(filtro.PeriodoAcademico) };
    }

    private async Task<ReporteBloquesMasImpartidosFilter> ValidarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.ProgramaId == Guid.Empty)
            throw new InvalidRequestException("programaId no es válido.");
        if (filtro.Complejidad is { } complejidad && !Enum.IsDefined(complejidad))
            throw new InvalidRequestException("complejidad no es válida.");
        if (filtro.AsignaturaId is { } asignatura && asignatura == Guid.Empty)
            throw new InvalidRequestException("asignaturaId no es válido.");
        if (filtro.Limite is < 1 or > ReporteLimites.BloquesMasImpartidosMaximo)
        {
            throw new InvalidRequestException(
                $"limite debe estar entre 1 y {ReporteLimites.BloquesMasImpartidosMaximo}.");
        }
        ReporteOrdenResolver.Comprobar(filtro.Orden, ReporteColumnas.BloquesMasImpartidos);

        await ComprobarProgramasExistentesAsync([filtro.ProgramaId], ct);
        if (filtro.AsignaturaId is { } asignaturaId &&
            !await reportes.ExisteAsignaturaAsync(asignaturaId, ct))
        {
            throw new ResourceNotFoundException($"No existe la asignatura '{asignaturaId}'.");
        }

        return filtro with { PeriodoAcademico = NormalizarTexto(filtro.PeriodoAcademico) };
    }

    private static void ValidarHorariosValidados(ReporteHorariosValidadosFilter filtro)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.CoordinadorId == Guid.Empty)
            throw new InvalidRequestException("coordinadorId no es válido.");
        if (filtro.ProgramaId is { } programa && programa == Guid.Empty)
            throw new InvalidRequestException("programaId no es válido.");
        if (filtro.Desde is { } desde && filtro.Hasta is { } hasta && hasta < desde)
            throw new InvalidRequestException("hasta no puede ser anterior a desde.");
        ReporteOrdenResolver.Comprobar(filtro.Orden, ReporteColumnas.HorariosValidados);
    }

    private async Task ComprobarExistenciaHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro, CancellationToken ct)
    {
        if (!await reportes.ExisteCoordinadorAsync(filtro.CoordinadorId, ct))
            throw new ResourceNotFoundException($"No existe el coordinador '{filtro.CoordinadorId}'.");
        if (filtro.ProgramaId is { } programaId)
            await ComprobarProgramasExistentesAsync([programaId], ct);
    }

    private async Task<ReporteComparacionProgramasFilter> ValidarComparacionAsync(
        ReporteComparacionProgramasFilter filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        IReadOnlyList<Guid> programas = filtro.ProgramaIds ?? [];
        if (programas.Count < ReporteLimites.ProgramasMinimosComparacion)
        {
            throw new InvalidRequestException(
                $"programaIds debe contener al menos {ReporteLimites.ProgramasMinimosComparacion} programas.");
        }
        if (programas.Any(programa => programa == Guid.Empty))
            throw new InvalidRequestException("programaIds contiene un identificador no válido.");
        if (programas.Distinct().Count() != programas.Count)
            throw new InvalidRequestException("programaIds no puede contener programas repetidos.");
        ReporteOrdenResolver.Comprobar(filtro.Orden, ReporteColumnas.ComparacionProgramas);

        await ComprobarProgramasExistentesAsync(programas, ct);

        return filtro with { PeriodoAcademico = NormalizarTexto(filtro.PeriodoAcademico) };
    }

    private async Task ComprobarProgramasExistentesAsync(
        IReadOnlyCollection<Guid> programas, CancellationToken ct)
    {
        IReadOnlySet<Guid> existentes = await reportes.ObtenerProgramasExistentesAsync(programas, ct);
        foreach (Guid programa in programas.Distinct())
        {
            if (!existentes.Contains(programa))
                throw new ResourceNotFoundException($"No existe el programa '{programa}'.");
        }
    }

    private static string? NormalizarTexto(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
