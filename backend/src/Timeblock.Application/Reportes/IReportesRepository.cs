using Timeblock.Application.Common.Pagination;

namespace Timeblock.Application.Reportes;

/// <summary>
/// Consultas de solo lectura de los reportes de horarios y bloques (M6-23).
/// Cada método aplica el alcance del actor en la consulta base, antes de
/// agrupar, contar, ordenar o paginar.
/// </summary>
public interface IReportesRepository
{
    /// <summary>Identificadores solicitados que existen en PROGRAMA_ACADEMICO.</summary>
    Task<IReadOnlySet<Guid>> ObtenerProgramasExistentesAsync(
        IReadOnlyCollection<Guid> programasIds,
        CancellationToken cancellationToken);

    Task<bool> ExisteAsignaturaAsync(Guid asignaturaId, CancellationToken cancellationToken);

    Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken cancellationToken);

    Task<PagedResult<HorarioGeneradoReporte>> ListarHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro,
        PageRequest pagina,
        CancellationToken cancellationToken);

    /// <summary>Una fila de BLOQUE_EN_HORARIO es una impartición; las repeticiones cuentan.</summary>
    Task<IReadOnlyList<BloqueMasImpartidoReporte>> ListarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro,
        CancellationToken cancellationToken);

    Task<PagedResult<HorarioValidadoReporte>> ListarHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro,
        PageRequest pagina,
        CancellationToken cancellationToken);

    /// <summary>Conteos de RF35 para los gráficos: todo el conjunto filtrado, no una página.</summary>
    Task<ResumenHorariosGenerados> ObtenerResumenHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro,
        CancellationToken cancellationToken);

    /// <summary>Conteos de RF37 para los gráficos: todo el conjunto filtrado, no una página.</summary>
    Task<ResumenHorariosValidados> ObtenerResumenHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ComparacionProgramaReporte>> CompararProgramasAsync(
        ReporteComparacionProgramasFilter filtro,
        CancellationToken cancellationToken);
}
