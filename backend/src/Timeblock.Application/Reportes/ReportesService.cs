using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;

namespace Timeblock.Application.Reportes;

/// <summary>
/// Reportes de horarios y bloques (M6-23, RF35–RF37 y RF39). Solo lee datos de
/// PostgreSQL y aplica el alcance recibido del controlador antes de agregar.
/// </summary>
public sealed class ReportesService(IReportesRepository reportes) : ICasoDeUso
{
    public async Task<PagedResult<HorarioGeneradoReporte>> ListarHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.ProgramaId == Guid.Empty)
            throw new InvalidRequestException("programaId no es válido.");
        if (filtro.Estado is { } estado && !Enum.IsDefined(estado))
            throw new InvalidRequestException("estado no es válido.");

        PageRequest pagina = PageRequest.Create(page, pageSize);
        await ComprobarProgramasExistentesAsync([filtro.ProgramaId], ct);

        return await reportes.ListarHorariosGeneradosAsync(
            filtro with { PeriodoAcademico = NormalizarTexto(filtro.PeriodoAcademico) }, pagina, ct);
    }

    public async Task<IReadOnlyList<BloqueMasImpartidoReporte>> ListarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro,
        CancellationToken ct)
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

        await ComprobarProgramasExistentesAsync([filtro.ProgramaId], ct);
        if (filtro.AsignaturaId is { } asignaturaId &&
            !await reportes.ExisteAsignaturaAsync(asignaturaId, ct))
        {
            throw new ResourceNotFoundException($"No existe la asignatura '{asignaturaId}'.");
        }

        return await reportes.ListarBloquesMasImpartidosAsync(
            filtro with { PeriodoAcademico = NormalizarTexto(filtro.PeriodoAcademico) }, ct);
    }

    public async Task<PagedResult<HorarioValidadoReporte>> ListarHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.CoordinadorId == Guid.Empty)
            throw new InvalidRequestException("coordinadorId no es válido.");
        if (filtro.ProgramaId is { } programa && programa == Guid.Empty)
            throw new InvalidRequestException("programaId no es válido.");
        if (filtro.Desde is { } desde && filtro.Hasta is { } hasta && hasta < desde)
            throw new InvalidRequestException("hasta no puede ser anterior a desde.");

        PageRequest pagina = PageRequest.Create(page, pageSize);
        if (!await reportes.ExisteCoordinadorAsync(filtro.CoordinadorId, ct))
            throw new ResourceNotFoundException($"No existe el coordinador '{filtro.CoordinadorId}'.");
        if (filtro.ProgramaId is { } programaId)
            await ComprobarProgramasExistentesAsync([programaId], ct);

        return await reportes.ListarHorariosValidadosAsync(filtro, pagina, ct);
    }

    public async Task<IReadOnlyList<ComparacionProgramaReporte>> CompararProgramasAsync(
        ReporteComparacionProgramasFilter filtro,
        CancellationToken ct)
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

        await ComprobarProgramasExistentesAsync(programas, ct);

        return await reportes.CompararProgramasAsync(
            filtro with { PeriodoAcademico = NormalizarTexto(filtro.PeriodoAcademico) }, ct);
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
