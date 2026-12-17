using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Tests.Reportes;

public sealed class ReportesServiceOrdenGraficosTests
{
    private static readonly Guid ProgramaA = Guid.NewGuid();
    private static readonly Guid ProgramaB = Guid.NewGuid();
    private static readonly Guid Coordinador = Guid.NewGuid();

    private readonly FakeReportesRepository _repositorio = new();
    private readonly ReportesService _servicio;

    public ReportesServiceOrdenGraficosTests()
    {
        _repositorio.Programas.Add(ProgramaA);
        _repositorio.Programas.Add(ProgramaB);
        _repositorio.Coordinadores.Add(Coordinador);
        _servicio = new ReportesService(_repositorio);
    }

    [Fact]
    public async Task HorariosGenerados_PasaElOrdenAlRepositorioYRechazaColumnasAjenas()
    {
        var orden = new ReporteOrden("estado", true);
        await _servicio.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(ProgramaA, Orden: orden), null, null, CancellationToken.None);

        Assert.Equal(orden, _repositorio.UltimoHorariosGenerados!.Orden);
        await Assert.ThrowsAsync<ValidacionCamposException>(() => _servicio.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(ProgramaA, Orden: new ReporteOrden("imparticiones")),
            null, null, CancellationToken.None));
    }

    [Fact]
    public async Task BloquesMasImpartidos_ElOrdenSoloReordenaLasFilasDelRanking()
    {
        _repositorio.Bloques.Add(Bloque("Mayor", 9));
        _repositorio.Bloques.Add(Bloque("Alfa", 5));

        IReadOnlyList<BloqueMasImpartidoReporte> ranking = await _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, Limite: 2), CancellationToken.None);
        IReadOnlyList<BloqueMasImpartidoReporte> porNombre = await _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, Limite: 2, Orden: new ReporteOrden("descripcion", false)),
            CancellationToken.None);

        Assert.Equal(new[] { "Mayor", "Alfa" }, ranking.Select(b => b.Descripcion).ToArray());
        Assert.Equal(new[] { "Alfa", "Mayor" }, porNombre.Select(b => b.Descripcion).ToArray());
        // El repositorio recibe el límite y calcula el ranking antes de que se ordene.
        Assert.Equal(2, _repositorio.UltimoBloques!.Limite);
    }

    [Fact]
    public async Task Comparacion_OrdenaLasFilasPorLaColumnaElegida()
    {
        _repositorio.Comparaciones.Add(Programa("Zoología"));
        _repositorio.Comparaciones.Add(Programa("Álgebra"));

        IReadOnlyList<ComparacionProgramaReporte> resultado = await _servicio.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaA, ProgramaB], Orden: new ReporteOrden("programaNombre", false)),
            CancellationToken.None);

        Assert.Equal(new[] { "Álgebra", "Zoología" }, resultado.Select(p => p.ProgramaNombre).ToArray());
    }

    [Fact]
    public async Task GraficosHorariosGenerados_UsanElResumenSobreTodoElConjuntoYNoElOrden()
    {
        _repositorio.ResumenGenerados = new ResumenHorariosGenerados(
            new Dictionary<EstadoHorario, int> { [EstadoHorario.Generado] = 2 },
            new Dictionary<NivelComplejidad, int>());

        IReadOnlyList<GraficoReporte> graficos = await _servicio.ObtenerGraficosHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(ProgramaA, Orden: new ReporteOrden("estado")), CancellationToken.None);

        Assert.Equal(2, graficos.Count);
        Assert.Equal(2m, graficos[0].Series[0].Puntos[0].Valor);
        Assert.Null(_repositorio.UltimoHorariosGenerados!.Orden);
    }

    [Fact]
    public async Task Graficos_ValidanLosMismosFiltrosQueElReporte()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ObtenerGraficosHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(Guid.Empty), CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ObtenerGraficosHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(Guid.NewGuid()), CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ObtenerGraficosHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Guid.NewGuid()), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ObtenerGraficosComparacionProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaA]), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ObtenerGraficosBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, Limite: 0), CancellationToken.None));
    }

    [Fact]
    public async Task GraficosHorariosValidados_RellenanLosMesesSinValidaciones()
    {
        _repositorio.ResumenValidados = new ResumenHorariosValidados(
            [new MesValidaciones(2026, 9, 1), new MesValidaciones(2026, 11, 1)],
            [new ProgramaValidaciones(ProgramaA, "Informática", 2)]);

        IReadOnlyList<GraficoReporte> graficos = await _servicio.ObtenerGraficosHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Coordinador), CancellationToken.None);

        Assert.Equal(3, graficos[0].Series[0].Puntos.Count);
        Assert.Equal(0m, graficos[0].Series[0].Puntos[1].Valor);
        Assert.Equal("Informática", graficos[1].Series[0].Puntos[0].Etiqueta);
    }

    private static BloqueMasImpartidoReporte Bloque(string descripcion, int imparticiones) =>
        new(Guid.NewGuid(), descripcion, Guid.NewGuid(), "Asignatura", TipoActividad.Teoria,
            NivelComplejidad.Bajo, imparticiones);

    private static ComparacionProgramaReporte Programa(string nombre) =>
        new(Guid.NewGuid(), nombre, 1, 1, [],
            [new DistribucionComplejidadReporte(NivelComplejidad.Bajo, 1)],
            1, 0, 0, 1m, NivelComplejidad.Bajo, new EquilibrioReporte(1, 0, 1, 1, 1, true));
}
