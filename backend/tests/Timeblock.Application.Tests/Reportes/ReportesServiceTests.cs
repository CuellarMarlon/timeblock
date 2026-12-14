using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Tests.Reportes;

public sealed class ReportesServiceTests
{
    private static readonly Guid ProgramaA = Guid.NewGuid();
    private static readonly Guid ProgramaB = Guid.NewGuid();
    private static readonly Guid Asignatura = Guid.NewGuid();
    private static readonly Guid Coordinador = Guid.NewGuid();

    private readonly FakeReportesRepository _repositorio = new();
    private readonly ReportesService _servicio;

    public ReportesServiceTests()
    {
        _repositorio.Programas.Add(ProgramaA);
        _repositorio.Programas.Add(ProgramaB);
        _repositorio.Asignaturas.Add(Asignatura);
        _repositorio.Coordinadores.Add(Coordinador);
        _servicio = new ReportesService(_repositorio);
    }

    [Fact]
    public async Task HorariosGenerados_RechazaProgramaVacioEstadoInvalidoYPaginaFueraDeRango()
    {
        var vacio = new ReporteHorariosGeneradosFilter(Guid.Empty);
        var estado = new ReporteHorariosGeneradosFilter(ProgramaA, Estado: (EstadoHorario)99);

        Assert.IsType<InvalidRequestException>(await Assert.ThrowsAsync<InvalidRequestException>(
            () => _servicio.ListarHorariosGeneradosAsync(vacio, null, null, CancellationToken.None)));
        Assert.IsType<InvalidRequestException>(await Assert.ThrowsAsync<InvalidRequestException>(
            () => _servicio.ListarHorariosGeneradosAsync(estado, null, null, CancellationToken.None)));
        await Assert.ThrowsAsync<DomainException>(() => _servicio.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(ProgramaA), 0, null, CancellationToken.None));
    }

    [Fact]
    public async Task HorariosGenerados_SiElProgramaNoExiste_Responde404()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(Guid.NewGuid()), null, null, CancellationToken.None));
    }

    [Fact]
    public async Task HorariosGenerados_NormalizaElPeriodoYDevuelveLaPaginaDelRepositorio()
    {
        _repositorio.HorariosGenerados.AddRange([Sample.Generado(), Sample.Generado(), Sample.Generado()]);

        var resultado = await _servicio.ListarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(ProgramaA, " 2026-1 ", EstadoHorario.Aprobado),
            2, 2, CancellationToken.None);

        Assert.Equal(3, resultado.TotalItems);
        Assert.Single(resultado.Items);
        Assert.Equal(2, resultado.Page);
        Assert.Equal("2026-1", _repositorio.UltimoHorariosGenerados!.PeriodoAcademico);
        Assert.Equal(EstadoHorario.Aprobado, _repositorio.UltimoHorariosGenerados.Estado);
    }

    [Fact]
    public async Task BloquesMasImpartidos_ValidaLimiteYAsignatura()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, Limite: 0), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, Limite: 101), CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, AsignaturaId: Guid.NewGuid()), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, AsignaturaId: Guid.Empty), CancellationToken.None));
    }

    [Fact]
    public async Task BloquesMasImpartidos_NormalizaElPeriodoYConservaElLimite()
    {
        _repositorio.Bloques.Add(new BloqueMasImpartidoReporte(
            Guid.NewGuid(), "Bloque", Asignatura, "Bases de datos",
            TipoActividad.Teoria, NivelComplejidad.Medio, 5));

        var resultado = await _servicio.ListarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(ProgramaA, PeriodoAcademico: " 2026-1 ", Limite: 7),
            CancellationToken.None);

        Assert.Single(resultado);
        Assert.Equal("2026-1", _repositorio.UltimoBloques!.PeriodoAcademico);
        Assert.Equal(7, _repositorio.UltimoBloques.Limite);
    }

    [Fact]
    public async Task HorariosValidados_ValidaCoordinadorFechasYPrograma()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ListarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Guid.Empty), null, null, CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ListarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Guid.NewGuid()), null, null, CancellationToken.None));

        var fechas = new ReporteHorariosValidadosFilter(
            Coordinador, Desde: new DateOnly(2026, 12, 31), Hasta: new DateOnly(2026, 1, 1));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ListarHorariosValidadosAsync(
            fechas, null, null, CancellationToken.None));

        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ListarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Coordinador, Guid.NewGuid()), null, null, CancellationToken.None));
    }

    [Fact]
    public async Task HorariosValidados_ConservaElAlcanceRecibido()
    {
        var alcance = new AlcanceReporte(Coordinador, new DateOnly(2026, 10, 12));

        await _servicio.ListarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Coordinador, Alcance: alcance),
            null, null, CancellationToken.None);

        Assert.Same(alcance, _repositorio.UltimoValidados!.Alcance);
    }

    [Fact]
    public async Task CompararProgramas_ExigeDosProgramasSinRepetirYQueExistan()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaA]), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaA, ProgramaA]), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaA, Guid.Empty]), CancellationToken.None));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaA, Guid.NewGuid()]), CancellationToken.None));
    }

    [Fact]
    public async Task CompararProgramas_NormalizaElPeriodoYConservaElOrdenSolicitado()
    {
        _repositorio.Comparaciones.Add(Sample.Comparacion(ProgramaB));
        _repositorio.Comparaciones.Add(Sample.Comparacion(ProgramaA));

        var resultado = await _servicio.CompararProgramasAsync(
            new ReporteComparacionProgramasFilter([ProgramaB, ProgramaA], " 2026-1 "),
            CancellationToken.None);

        Assert.Equal(2, resultado.Count);
        Assert.Equal("2026-1", _repositorio.UltimoComparacion!.PeriodoAcademico);
        Assert.Equal([ProgramaB, ProgramaA], _repositorio.UltimoComparacion.ProgramaIds);
    }

    private static class Sample
    {
        public static HorarioGeneradoReporte Generado() => new(
            Guid.NewGuid(), ProgramaA, "Informática", Coordinador, "Coordinadora",
            DateTimeOffset.UtcNow, "2026-1", EstadoHorario.Aprobado, 10,
            NivelComplejidad.Medio, 0.6m, 0.4m, 0m, 1m);

        public static ComparacionProgramaReporte Comparacion(Guid programa) => new(
            programa, "Programa", 1, 10, [], [], 6, 4, 0, 2m, NivelComplejidad.Medio,
            new EquilibrioReporte(1, 0, 1, 1, 1, true));
    }
}
