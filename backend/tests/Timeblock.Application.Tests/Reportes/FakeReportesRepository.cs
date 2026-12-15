using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Reportes;

namespace Timeblock.Application.Tests.Reportes;

public sealed class FakeReportesRepository : IReportesRepository
{
    public HashSet<Guid> Programas { get; } = [];

    public HashSet<Guid> Asignaturas { get; } = [];

    public HashSet<Guid> Coordinadores { get; } = [];

    public List<HorarioGeneradoReporte> HorariosGenerados { get; } = [];

    public List<BloqueMasImpartidoReporte> Bloques { get; } = [];

    public List<HorarioValidadoReporte> Validados { get; } = [];

    public List<ComparacionProgramaReporte> Comparaciones { get; } = [];

    public ReporteHorariosGeneradosFilter? UltimoHorariosGenerados { get; private set; }

    public ReporteBloquesMasImpartidosFilter? UltimoBloques { get; private set; }

    public ReporteHorariosValidadosFilter? UltimoValidados { get; private set; }

    public ReporteComparacionProgramasFilter? UltimoComparacion { get; private set; }

    public Task<IReadOnlySet<Guid>> ObtenerProgramasExistentesAsync(
        IReadOnlyCollection<Guid> programasIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlySet<Guid>>(programasIds.Where(Programas.Contains).ToHashSet());

    public Task<bool> ExisteAsignaturaAsync(Guid asignaturaId, CancellationToken cancellationToken) =>
        Task.FromResult(Asignaturas.Contains(asignaturaId));

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken cancellationToken) =>
        Task.FromResult(Coordinadores.Contains(coordinadorId));

    public Task<PagedResult<HorarioGeneradoReporte>> ListarHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro, PageRequest pagina, CancellationToken cancellationToken)
    {
        UltimoHorariosGenerados = filtro;
        return Task.FromResult(Pagina(HorariosGenerados, pagina));
    }

    public Task<IReadOnlyList<BloqueMasImpartidoReporte>> ListarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro, CancellationToken cancellationToken)
    {
        UltimoBloques = filtro;
        return Task.FromResult<IReadOnlyList<BloqueMasImpartidoReporte>>(Bloques);
    }

    public Task<PagedResult<HorarioValidadoReporte>> ListarHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro, PageRequest pagina, CancellationToken cancellationToken)
    {
        UltimoValidados = filtro;
        return Task.FromResult(Pagina(Validados, pagina));
    }

    public Task<IReadOnlyList<ComparacionProgramaReporte>> CompararProgramasAsync(
        ReporteComparacionProgramasFilter filtro, CancellationToken cancellationToken)
    {
        UltimoComparacion = filtro;
        return Task.FromResult<IReadOnlyList<ComparacionProgramaReporte>>(Comparaciones);
    }

    private static PagedResult<T> Pagina<T>(IReadOnlyList<T> items, PageRequest pagina) =>
        PagedResult<T>.Create(
            items.Skip(pagina.Skip).Take(pagina.PageSize).ToList(), pagina, items.Count);
}
