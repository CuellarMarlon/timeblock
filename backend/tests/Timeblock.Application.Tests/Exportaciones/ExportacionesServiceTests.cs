using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Exportaciones;
using Timeblock.Application.Reportes;
using Timeblock.Application.Tests.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Tests.Exportaciones;

public sealed class ExportacionesServiceTests
{
    private static readonly Guid Programa = Guid.NewGuid();
    private static readonly Guid Coordinador = Guid.NewGuid();
    private static readonly DateTimeOffset Ahora = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private static readonly ContextoExportacion Contexto = new("jefa", Ahora);

    private readonly FakeReportesRepository _repositorio = new();
    private readonly FakeReportesAsistenciaRepository _asistencia = new();
    private readonly GeneradorCapturador _generador = new();
    private readonly ExportacionesService _servicio;

    public ExportacionesServiceTests()
    {
        _repositorio.Programas.Add(Programa);
        _repositorio.Coordinadores.Add(Coordinador);
        _servicio = new ExportacionesService(
            new ReportesService(_repositorio), new ReportesAsistenciaService(_asistencia), _generador);
    }

    [Fact]
    public async Task Recolectar_PageSinPageSizeEsUnErrorDeCampo()
    {
        ValidacionCamposException error = await Assert.ThrowsAsync<ValidacionCamposException>(
            () => ExportacionesService.RecolectarAsync(Paginas(10), 1, null, CancellationToken.None));

        Assert.True(error.Errores.ContainsKey("pageSize"));
    }

    [Fact]
    public async Task Recolectar_ConPageYPageSizeDevuelveSoloEsaPagina()
    {
        IReadOnlyList<int> pagina = await ExportacionesService.RecolectarAsync(
            Paginas(250), 2, 10, CancellationToken.None);

        Assert.Equal(Enumerable.Range(10, 10).ToArray(), pagina.ToArray());
    }

    [Fact]
    public async Task Recolectar_SinPaginacionRecorreTodasLasPaginasEnOrden()
    {
        IReadOnlyList<int> todas = await ExportacionesService.RecolectarAsync(
            Paginas(250), null, null, CancellationToken.None);

        Assert.Equal(Enumerable.Range(0, 250).ToArray(), todas.ToArray());
    }

    [Fact]
    public async Task Recolectar_RechazaMasDelMaximoSinRecortarEnSilencio()
    {
        int llamadas = 0;
        Func<int, int, CancellationToken, Task<PagedResult<int>>> fuente = (p, t, _) =>
        {
            llamadas++;
            return Task.FromResult(PagedResult<int>.Create([1], PageRequest.Create(p, t), ExportacionLimites.MaxFilas + 1));
        };

        ValidacionCamposException error = await Assert.ThrowsAsync<ValidacionCamposException>(
            () => ExportacionesService.RecolectarAsync(fuente, null, null, CancellationToken.None));

        Assert.Contains("1000", error.Errores["filtros"][0]);
        Assert.Equal(1, llamadas);
    }

    [Fact]
    public async Task HorariosGenerados_ExportaLaTablaYLosGraficosConElNombreDeArchivoDeLaFecha()
    {
        _repositorio.HorariosGenerados.Add(Horario("Informática"));
        _repositorio.HorariosGenerados.Add(Horario("Informática"));

        ArchivoPdf archivo = await _servicio.ExportarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(Programa, Orden: new ReporteOrden("estado", true)),
            null, null, true, Contexto, CancellationToken.None);

        Assert.Equal("reporte-horarios-generados-2026-12-14.pdf", archivo.NombreArchivo);
        Assert.Equal(_generador.Resultado, archivo.Contenido);

        DocumentoPdf documento = _generador.Ultimo!;
        TablaPdf tabla = Assert.IsType<TablaPdf>(documento.Secciones[0]);
        Assert.Equal(2, tabla.Filas.Count);
        Assert.Equal(2, documento.Secciones.OfType<GraficoPdf>().Count());
        Assert.Contains(documento.Metadatos, m => m.Etiqueta == "Usuario" && m.Valor == "jefa");
        Assert.Contains(documento.Metadatos, m => m.Etiqueta == "Orden" && m.Valor == "estado (descendente)");
        Assert.Contains(documento.Metadatos, m => m.Etiqueta == "Programa" && m.Valor == "Informática");
    }

    [Fact]
    public async Task HorariosGenerados_SinGraficosNoIncluyeSeccionesDeGrafico()
    {
        _repositorio.HorariosGenerados.Add(Horario("Informática"));

        await _servicio.ExportarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(Programa), null, null, false, Contexto, CancellationToken.None);

        Assert.Empty(_generador.Ultimo!.Secciones.OfType<GraficoPdf>());
    }

    [Fact]
    public async Task HorariosGenerados_ConPaginaExportaSoloEsaPaginaPeroLosGraficosCubrenTodo()
    {
        for (int i = 0; i < 5; i++) _repositorio.HorariosGenerados.Add(Horario("Informática"));

        await _servicio.ExportarHorariosGeneradosAsync(
            new ReporteHorariosGeneradosFilter(Programa), 2, 2, true, Contexto, CancellationToken.None);

        TablaPdf tabla = Assert.IsType<TablaPdf>(_generador.Ultimo!.Secciones[0]);
        Assert.Equal(2, tabla.Filas.Count);
        Assert.Contains(_generador.Ultimo.Metadatos, m => m.Etiqueta == "Gráficos");
    }

    [Fact]
    public async Task HorariosGenerados_ValidaLosMismosFiltrosQueLaConsulta()
    {
        await Assert.ThrowsAsync<Timeblock.Application.Common.Exceptions.ResourceNotFoundException>(
            () => _servicio.ExportarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(Guid.NewGuid()), null, null, true, Contexto, CancellationToken.None));
        await Assert.ThrowsAsync<ValidacionCamposException>(
            () => _servicio.ExportarHorariosGeneradosAsync(
                new ReporteHorariosGeneradosFilter(Programa), 1, null, true, Contexto, CancellationToken.None));
    }

    [Fact]
    public async Task BloquesYComparacion_ExportanSuTablaYSusSeccionesPorPrograma()
    {
        _repositorio.Bloques.Add(new BloqueMasImpartidoReporte(
            Guid.NewGuid(), "Bloque 1", Guid.NewGuid(), "Matemática", TipoActividad.Teoria, NivelComplejidad.Alto, 7));
        _repositorio.Comparaciones.Add(new ComparacionProgramaReporte(
            Guid.NewGuid(), "Informática", 1, 4,
            [new DistribucionAsignaturaReporte(Guid.NewGuid(), "Matemática", 4, 2)],
            [new DistribucionComplejidadReporte(NivelComplejidad.Bajo, 4)],
            2, 2, 0, 1m, NivelComplejidad.Bajo, new EquilibrioReporte(1, 0, 1, 1, 1, true)));

        ArchivoPdf bloques = await _servicio.ExportarBloquesMasImpartidosAsync(
            new ReporteBloquesMasImpartidosFilter(Programa), true, Contexto, CancellationToken.None);
        Assert.Equal("reporte-bloques-mas-impartidos-2026-12-14.pdf", bloques.NombreArchivo);
        Assert.Equal("7", Assert.IsType<TablaPdf>(_generador.Ultimo!.Secciones[0]).Filas[0][4]);

        await _servicio.ExportarComparacionProgramasAsync(
            new ReporteComparacionProgramasFilter(DosProgramas()), true, Contexto, CancellationToken.None);
        // Tabla de programas + una tabla de asignaturas por programa + gráficos.
        Assert.Equal(2, _generador.Ultimo!.Secciones.OfType<TablaPdf>().Count());
        Assert.Equal(3, _generador.Ultimo.Secciones.OfType<GraficoPdf>().Count());
    }

    [Fact]
    public async Task HorariosValidados_MuestraGuionCuandoNoHayObservaciones()
    {
        _repositorio.Validados.Add(new HorarioValidadoReporte(Guid.NewGuid(), Programa, "Informática", Ahora, null));

        await _servicio.ExportarHorariosValidadosAsync(
            new ReporteHorariosValidadosFilter(Coordinador), null, null, false, Contexto, CancellationToken.None);

        Assert.Equal("-", Assert.IsType<TablaPdf>(_generador.Ultimo!.Secciones[0]).Filas[0][3]);
    }

    [Fact]
    public async Task AsistenciaDesempeno_ExportaLosCuatroInformesSinExponerIdentidadesEstudiantiles()
    {
        Guid horario = Guid.NewGuid(), bloque = Guid.NewGuid();
        _asistencia.Celdas = [new CeldaAsistenciaReporte(Programa, "Informática", horario,
            "2026-2027", new DateOnly(2026, 10, 1), bloque, "Bloque A", NivelComplejidad.Bajo,
            Coordinador, "Coordinadora", 2, 1, 0, 1, 0)];
        _asistencia.Grupos = [new GrupoSolicitanteCelda(Programa, "Informática", "2026-2027", "3A",
            1, 1, 1, 2, 1)];

        ArchivoPdf archivo = await _servicio.ExportarAsistenciaDesempenoAsync(
            new FiltroReporteAsistencia(Programa, "2026-2027", horario), true, Contexto, CancellationToken.None);

        Assert.Equal("reporte-asistencia-desempeno-2026-12-14.pdf", archivo.NombreArchivo);
        Assert.Equal("Asistencia y desempeño", _generador.Ultimo!.Titulo);
        TablaPdf desempeno = Assert.IsType<TablaPdf>(_generador.Ultimo.Secciones[0]);
        Assert.Contains("Sin registro", desempeno.Columnas.Select(x => x.Encabezado));
        Assert.Equal("0", desempeno.Filas[0][7]);
        Assert.Equal("1", desempeno.Filas[0][8]);
        Assert.Equal("0", desempeno.Filas[0][10]);
        Assert.Equal(4, _generador.Ultimo.Secciones.OfType<TablaPdf>().Count());
        Assert.Equal(4, _generador.Ultimo.Secciones.OfType<GraficoPdf>().Count());
        Assert.Contains(_generador.Ultimo.Secciones.OfType<TablaPdf>().SelectMany(x => x.Filas).SelectMany(x => x),
            valor => valor.Contains("3A", StringComparison.Ordinal));
        Assert.DoesNotContain(_generador.Ultimo.Secciones.OfType<TablaPdf>().SelectMany(x => x.Columnas)
            .Select(x => x.Encabezado), encabezado => encabezado.Contains("estudianteId", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ExportarDocumento_AnadeLaCabeceraEstandar()
    {
        ArchivoPdf archivo = _servicio.ExportarDocumento(
            "listado-aulas", "Aulas", [new MetadatoPdf("Filas", "0")], [], Contexto);

        Assert.Equal("listado-aulas-2026-12-14.pdf", archivo.NombreArchivo);
        Assert.Equal("Generado el", _generador.Ultimo!.Metadatos[0].Etiqueta);
        Assert.Equal("2026-12-14 10:00 UTC", _generador.Ultimo.Metadatos[0].Valor);
        Assert.Equal("Filas", _generador.Ultimo.Metadatos[^1].Etiqueta);
    }

    private Guid[] DosProgramas()
    {
        Guid otro = Guid.NewGuid();
        _repositorio.Programas.Add(otro);
        return [Programa, otro];
    }

    private static Func<int, int, CancellationToken, Task<PagedResult<int>>> Paginas(int total) =>
        (page, size, _) =>
        {
            PageRequest pagina = PageRequest.Create(page, size);
            return Task.FromResult(PagedResult<int>.Create(
                Enumerable.Range(0, total).Skip(pagina.Skip).Take(pagina.PageSize).ToList(), pagina, total));
        };

    private static HorarioGeneradoReporte Horario(string programa) =>
        new(Guid.NewGuid(), Programa, programa, Coordinador, "Coordinadora", Ahora, "01-09-2026 - 31-01-2027",
            EstadoHorario.Aprobado, 10, NivelComplejidad.Medio, 0.6m, 0.4m, 0m, 1m);

    private sealed class GeneradorCapturador : IGeneradorPdf
    {
        public DocumentoPdf? Ultimo { get; private set; }

        public byte[] Resultado { get; } = [1, 2, 3];

        public byte[] Generar(DocumentoPdf documento)
        {
            Ultimo = documento;
            return Resultado;
        }
    }

    private sealed class FakeReportesAsistenciaRepository : IReportesAsistenciaRepository
    {
        public IReadOnlyList<CeldaAsistenciaReporte> Celdas { get; set; } = [];
        public IReadOnlyList<GrupoSolicitanteCelda> Grupos { get; set; } = [];
        public Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct) => Task.FromResult(true);
        public Task<IReadOnlyList<CeldaAsistenciaReporte>> ObtenerCeldasAsync(FiltroReporteAsistencia filtro, CancellationToken ct) => Task.FromResult(Celdas);
        public Task<IReadOnlyList<GrupoSolicitanteCelda>> CompararSolicitantesAsync(FiltroReporteAsistencia filtro, CancellationToken ct) => Task.FromResult(Grupos);
    }
}
