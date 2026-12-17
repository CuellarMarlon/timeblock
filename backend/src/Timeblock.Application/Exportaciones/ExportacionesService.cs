using System.Globalization;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Common;

namespace Timeblock.Application.Exportaciones;

public static class ExportacionLimites
{
    /// <summary>Máximo de filas de un PDF (propuesta de M6-24). Si se supera, se rechaza; nunca se recorta en silencio.</summary>
    public const int MaxFilas = 1000;

    /// <summary>Tamaño de página usado al recorrer un listado completo (máximo permitido por la API).</summary>
    public const int TamanoPagina = 100;
}

/// <summary>Quién exporta y cuándo. El nombre de usuario sale de la sesión.</summary>
public sealed record ContextoExportacion(string Usuario, DateTimeOffset GeneradoEn);

/// <summary>
/// Exportación a PDF (M6-24, RF45). Los datos salen de los mismos servicios que
/// las consultas JSON y con el mismo alcance (el controlador calcula el alcance
/// del actor, como hace para consultar); este servicio nunca amplía el acceso.
/// </summary>
public sealed class ExportacionesService(
    ReportesService reportes, ReportesAsistenciaService asistencia, IGeneradorPdf generador) : ICasoDeUso
{
    public async Task<ArchivoPdf> ExportarAsistenciaDesempenoAsync(
        FiltroReporteAsistencia filtro, bool incluirGraficos, ContextoExportacion contexto, CancellationToken ct)
    {
        ReportesAsistenciaResultado datos = await asistencia.ObtenerAsync(filtro, ct);
        int filasTotales = datos.DesempenoHorarios.Sum(h => h.PorComplejidad.Count)
            + datos.Correlaciones.Count + datos.BloquesConInasistencia.Count + datos.ComparacionesSolicitantes.Count;
        if (filasTotales > ExportacionLimites.MaxFilas)
            throw new ValidacionCamposException(new Dictionary<string, string[]>
            {
                ["filtros"] = [$"El resultado tiene {filasTotales} filas y el máximo de un PDF es {ExportacionLimites.MaxFilas}. Acota los filtros."]
            });

        string Porcentaje(decimal? tasa) => tasa is { } valor
            ? valor.ToString("0.##", CultureInfo.InvariantCulture) + "%" : "-";
        string Correlacion(double? valor) => valor is { } numero
            ? numero.ToString("0.###", CultureInfo.InvariantCulture) : "-";
        var metadatos = new List<MetadatoPdf>
        {
            new("Programa", filtro.ProgramaId.ToString()),
        };
        if (filtro.PeriodoAcademico is { } periodo) metadatos.Add(new("Período académico", periodo));
        if (filtro.HorarioId is { } horario) metadatos.Add(new("Horario", horario.ToString()));
        if (filtro.Desde is { } desde) metadatos.Add(new("Desde", desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        if (filtro.Hasta is { } hasta) metadatos.Add(new("Hasta", hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        metadatos.Add(new("Filas", filasTotales.ToString(CultureInfo.InvariantCulture)));

        var secciones = new List<SeccionPdf>();
        secciones.Add(new TablaPdf("Desempeño por horario y complejidad",
            [new("Horario", 1.4), new("Programa", 1.2), new("Período", 1), new("Complejidad", .8),
             new("Imparticiones", .8, true), new("Evaluados", .8, true), new("Presentes", .7, true),
             new("Ausentes", .7, true), new("Tardanzas", .7, true), new("Justificadas", .8, true),
             new("Sin registro", .8, true), new("Asistencia", .9, true), new("Inasistencia", .9, true)],
            datos.DesempenoHorarios.SelectMany(h => h.PorComplejidad.Select(n => (IReadOnlyList<string>)[
                h.HorarioId.ToString(), h.ProgramaNombre, h.PeriodoAcademico, EtiquetasReporte.Nivel(n.Nivel),
                Num(n.Imparticiones), Num(n.EstudiantesEvaluados), Num(n.Presentes), Num(n.Ausentes),
                Num(n.Tardanzas), Num(n.Justificadas), Num(n.SinRegistro), Porcentaje(n.TasaAsistencia), Porcentaje(n.TasaInasistencia)
            ])).ToList()));
        secciones.Add(new TablaPdf("Correlación de complejidad y asistencia",
            [new("Programa", 1.8), new("Período", 1.5), new("Imparticiones evaluadas", 1.4, true),
             new("Estudiantes", 1, true), new("Pearson", 1, true)],
            datos.Correlaciones.Select(x => (IReadOnlyList<string>)[x.ProgramaNombre, x.PeriodoAcademico,
                Num(x.ImparticionesEvaluadas), Num(x.EstudiantesEvaluados), Correlacion(x.CorrelacionPearson)]).ToList()));
        secciones.Add(new TablaPdf("Diez bloques con mayor inasistencia",
            [new("Bloque", 1.4), new("Programa", 1.1), new("Período", 1), new("Creador", 1.2),
             new("Imparticiones", .8, true), new("Evaluados", .7, true), new("Ausentes", .7, true),
             new("Justificadas", .8, true), new("Sin registro", .8, true), new("Inasistencia", .9, true)],
            datos.BloquesConInasistencia.Select(x => (IReadOnlyList<string>)[x.Descripcion, x.ProgramaNombre,
                x.PeriodoAcademico, x.CreadorNombre, Num(x.Imparticiones), Num(x.EstudiantesEvaluados),
                Num(x.Ausentes), Num(x.Justificadas), Num(x.SinRegistro), Porcentaje(x.TasaInasistencia)]).ToList()));
        secciones.Add(new TablaPdf("Solicitantes frente a su grupo",
            [new("Programa", 1.5), new("Período", 1.2), new("Grupo", .8), new("Solicitantes", .8, true),
             new("Reg. solicitantes", 1, true), new("Tasa solicitantes", 1, true), new("Reg. grupo", .8, true),
             new("Tasa grupo", 1, true), new("Diferencia p.p.", 1, true)],
            datos.ComparacionesSolicitantes.Select(x => (IReadOnlyList<string>)[x.ProgramaNombre, x.PeriodoAcademico,
                x.Grupo, Num(x.Solicitantes), Num(x.RegistrosSolicitantes), Porcentaje(x.TasaSolicitantes),
                Num(x.RegistrosGrupo), Porcentaje(x.TasaGrupo), Porcentaje(x.DiferenciaPuntosPorcentuales)]).ToList()));
        if (incluirGraficos) secciones.AddRange(GraficosAsistencia(datos).Select(x => new GraficoPdf(x)));

        return Construir("reporte-asistencia-desempeno", "Asistencia y desempeño", metadatos, secciones, contexto);
    }

    private static IReadOnlyList<GraficoReporte> GraficosAsistencia(ReportesAsistenciaResultado datos)
    {
        PuntoGrafico Punto(string clave, string etiqueta, decimal? valor) => new(clave, etiqueta, valor);
        var asistencia = datos.DesempenoHorarios.SelectMany(h => h.PorComplejidad.Select(n =>
            Punto($"{h.HorarioId}-{n.Nivel}", $"{h.ProgramaNombre} · {h.HorarioId.ToString()[..8]} · {EtiquetasReporte.Nivel(n.Nivel)}", n.TasaAsistencia))).Take(20).ToArray();
        var correlaciones = datos.Correlaciones.Select(x => Punto($"{x.ProgramaId}-{x.PeriodoAcademico}",
            $"{x.ProgramaNombre} · {x.PeriodoAcademico}", x.CorrelacionPearson is { } r ? (decimal)r : null)).ToArray();
        var inasistencia = datos.BloquesConInasistencia.Select(x => Punto(x.BloqueId.ToString(), x.Descripcion, x.TasaInasistencia)).ToArray();
        var solicitantes = datos.ComparacionesSolicitantes;
        return
        [
            new("asistenciaComplejidad", "Tasa de asistencia por horario y complejidad", TipoGrafico.BarrasHorizontales,
                "Horario y complejidad", "Porcentaje", [new("Asistencia (%)", asistencia)]),
            new("correlacionComplejidad", "Correlación de complejidad y asistencia", TipoGrafico.Lineas,
                "Programa y período", "Pearson", [new("Correlación", correlaciones)]),
            new("inasistenciaBloques", "Tasa de inasistencia por bloque", TipoGrafico.BarrasHorizontales,
                "Bloque", "Porcentaje", [new("Inasistencia (%)", inasistencia)]),
            new("solicitantesGrupo", "Asistencia de solicitantes frente a su grupo", TipoGrafico.Barras,
                "Grupo", "Porcentaje", [
                    new("Solicitantes (%)", solicitantes.Select(x => Punto($"{x.ProgramaId}-{x.PeriodoAcademico}-{x.Grupo}-s", $"{x.ProgramaNombre} · {x.Grupo}", x.TasaSolicitantes)).ToArray()),
                    new("Grupo (%)", solicitantes.Select(x => Punto($"{x.ProgramaId}-{x.PeriodoAcademico}-{x.Grupo}-g", $"{x.ProgramaNombre} · {x.Grupo}", x.TasaGrupo)).ToArray())
                ])
        ];
    }

    public async Task<ArchivoPdf> ExportarHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro, int? page, int? pageSize, bool incluirGraficos,
        ContextoExportacion contexto, CancellationToken ct)
    {
        IReadOnlyList<HorarioGeneradoReporte> filas = await RecolectarAsync(
            (p, tam, token) => reportes.ListarHorariosGeneradosAsync(filtro, p, tam, token), page, pageSize, ct);

        var metadatos = new List<MetadatoPdf>
        {
            new("Programa", filas.FirstOrDefault()?.ProgramaNombre ?? filtro.ProgramaId.ToString())
        };
        if (filtro.PeriodoAcademico is { } periodo) metadatos.Add(new("Período académico", periodo));
        if (filtro.Estado is { } estado) metadatos.Add(new("Estado", EtiquetasReporte.Estado(estado)));
        AgregarComunes(metadatos, filtro.Orden, page, pageSize, filas.Count, incluirGraficos);

        var secciones = new List<SeccionPdf>
        {
            new TablaPdf(null,
            [
                new("Programa", 1.3), new("Creador", 1.5), new("Creado (UTC)", 1.1), new("Período", 1.5),
                new("Estado", 1.2), new("Imp.", .6, true), new("Teoría %", .7, true), new("Práct. %", .7, true),
                new("Lab. %", .6, true), new("Cob. %", .6, true), new("Compl.", .8)
            ],
            filas.Select(f => (IReadOnlyList<string>)
            [
                f.ProgramaNombre, f.CreadorNombre, Fecha(f.FechaCreacion), f.PeriodoAcademico,
                EtiquetasReporte.Estado(f.Estado), Num(f.CantidadImparticiones),
                Num(Porcentaje(f.ProporcionTeoria)), Num(Porcentaje(f.ProporcionPractica)),
                Num(Porcentaje(f.ProporcionLaboratorio)), Num(Porcentaje(f.Cobertura)),
                EtiquetasReporte.Nivel(f.NivelComplejidad)
            ]).ToList())
        };
        if (incluirGraficos)
        {
            secciones.AddRange((await reportes.ObtenerGraficosHorariosGeneradosAsync(filtro, ct))
                .Select(g => new GraficoPdf(g)));
        }

        return Construir("reporte-horarios-generados", "Horarios generados", metadatos, secciones, contexto);
    }

    public async Task<ArchivoPdf> ExportarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro, bool incluirGraficos,
        ContextoExportacion contexto, CancellationToken ct)
    {
        IReadOnlyList<BloqueMasImpartidoReporte> filas = await reportes.ListarBloquesMasImpartidosAsync(filtro, ct);

        var metadatos = new List<MetadatoPdf> { new("Programa", filtro.ProgramaId.ToString()) };
        if (filtro.Complejidad is { } complejidad) metadatos.Add(new("Complejidad", EtiquetasReporte.Nivel(complejidad)));
        if (filtro.PeriodoAcademico is { } periodo) metadatos.Add(new("Período académico", periodo));
        metadatos.Add(new("Límite de bloques", Num(filtro.Limite)));
        AgregarComunes(metadatos, filtro.Orden, null, null, filas.Count, incluirGraficos);

        var secciones = new List<SeccionPdf>
        {
            new TablaPdf(null,
            [
                new("Bloque", 2.4), new("Asignatura", 1.6), new("Tipo", .9), new("Complejidad", .9),
                new("Imparticiones", .9, true)
            ],
            filas.Select(f => (IReadOnlyList<string>)
            [
                f.Descripcion, f.AsignaturaNombre, EtiquetasReporte.Tipo(f.TipoActividad),
                EtiquetasReporte.Nivel(f.NivelComplejidad), Num(f.Imparticiones)
            ]).ToList())
        };
        if (incluirGraficos)
        {
            secciones.AddRange((await reportes.ObtenerGraficosBloquesMasImpartidosAsync(filtro, ct))
                .Select(g => new GraficoPdf(g)));
        }

        return Construir("reporte-bloques-mas-impartidos", "Bloques más impartidos", metadatos, secciones, contexto);
    }

    public async Task<ArchivoPdf> ExportarHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro, int? page, int? pageSize, bool incluirGraficos,
        ContextoExportacion contexto, CancellationToken ct)
    {
        IReadOnlyList<HorarioValidadoReporte> filas = await RecolectarAsync(
            (p, tam, token) => reportes.ListarHorariosValidadosAsync(filtro, p, tam, token), page, pageSize, ct);

        var metadatos = new List<MetadatoPdf> { new("Coordinador", filtro.CoordinadorId.ToString()) };
        if (filtro.ProgramaId is { } programa) metadatos.Add(new("Programa", programa.ToString()));
        if (filtro.Desde is { } desde) metadatos.Add(new("Desde", desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        if (filtro.Hasta is { } hasta) metadatos.Add(new("Hasta", hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        AgregarComunes(metadatos, filtro.Orden, page, pageSize, filas.Count, incluirGraficos);

        var secciones = new List<SeccionPdf>
        {
            new TablaPdf(null,
            [
                new("Programa", 1.4), new("Horario", 1.8), new("Fecha de validación (UTC)", 1.2),
                new("Observaciones", 3.2)
            ],
            filas.Select(f => (IReadOnlyList<string>)
            [
                f.ProgramaNombre, f.HorarioId.ToString(), Fecha(f.FechaValidacion), f.Observaciones ?? "-"
            ]).ToList())
        };
        if (incluirGraficos)
        {
            secciones.AddRange((await reportes.ObtenerGraficosHorariosValidadosAsync(filtro, ct))
                .Select(g => new GraficoPdf(g)));
        }

        return Construir("reporte-horarios-validados", "Horarios validados", metadatos, secciones, contexto);
    }

    public async Task<ArchivoPdf> ExportarComparacionProgramasAsync(
        ReporteComparacionProgramasFilter filtro, bool incluirGraficos,
        ContextoExportacion contexto, CancellationToken ct)
    {
        IReadOnlyList<ComparacionProgramaReporte> filas = await reportes.CompararProgramasAsync(filtro, ct);

        var metadatos = new List<MetadatoPdf>
        {
            new("Programas", string.Join(", ", filas.Select(f => f.ProgramaNombre)))
        };
        if (filtro.PeriodoAcademico is { } periodo) metadatos.Add(new("Período académico", periodo));
        AgregarComunes(metadatos, filtro.Orden, null, null, filas.Count, incluirGraficos);

        var secciones = new List<SeccionPdf>
        {
            new TablaPdf(null,
            [
                new("Programa", 1.6), new("Horarios", .7, true), new("Imparticiones", .9, true),
                new("Teoría %", .8, true), new("Práct. %", .8, true), new("Lab. %", .7, true),
                new("Compl. prom.", .9, true), new("Nivel", .8), new("En equilibrio", 1.1, true), new("Equilibrado", .9)
            ],
            filas.Select(f => (IReadOnlyList<string>)
            [
                f.ProgramaNombre, Num(f.HorariosConsiderados), Num(f.Imparticiones),
                Num(ReporteOrdenador.Porcentaje(f.Teoria, f.Imparticiones)),
                Num(ReporteOrdenador.Porcentaje(f.Practica, f.Imparticiones)),
                Num(ReporteOrdenador.Porcentaje(f.Laboratorio, f.Imparticiones)),
                f.ComplejidadPromedio is { } promedio ? promedio.ToString("0.##", CultureInfo.InvariantCulture) : "-",
                f.NivelComplejidad is { } nivel ? EtiquetasReporte.Nivel(nivel) : "-",
                $"{f.Equilibrio.HorariosEnEquilibrio} de {f.Equilibrio.HorariosEvaluados}",
                f.Equilibrio.Equilibrado ? "Sí" : "No"
            ]).ToList())
        };

        foreach (ComparacionProgramaReporte programa in filas)
        {
            secciones.Add(new TablaPdf($"Asignaturas - {programa.ProgramaNombre}",
            [
                new("Asignatura", 3), new("Imparticiones", 1, true), new("Bloques distintos", 1, true)
            ],
            programa.PorAsignatura.Select(a => (IReadOnlyList<string>)
                [a.AsignaturaNombre, Num(a.Imparticiones), Num(a.BloquesDistintos)]).ToList()));
        }
        if (incluirGraficos)
        {
            secciones.AddRange((await reportes.ObtenerGraficosComparacionProgramasAsync(filtro, ct))
                .Select(g => new GraficoPdf(g)));
        }

        return Construir("reporte-comparacion-programas", "Comparación de programas", metadatos, secciones, contexto);
    }

    /// <summary>
    /// Documento genérico (listados y vista personal): cabecera estándar más los
    /// metadatos y secciones que prepara el llamador con datos ya autorizados.
    /// </summary>
    public ArchivoPdf ExportarDocumento(
        string nombreBase, string titulo, IReadOnlyList<MetadatoPdf> metadatos,
        IReadOnlyList<SeccionPdf> secciones, ContextoExportacion contexto) =>
        Construir(nombreBase, titulo, [.. metadatos], secciones, contexto);

    /// <summary>
    /// Recoge las filas de un listado paginado. Con <paramref name="page"/> y
    /// <paramref name="pageSize"/> devuelve solo esa página; sin ellos, todo el
    /// conjunto, con el máximo de <see cref="ExportacionLimites.MaxFilas"/>.
    /// </summary>
    public static async Task<IReadOnlyList<T>> RecolectarAsync<T>(
        Func<int, int, CancellationToken, Task<PagedResult<T>>> obtenerPagina,
        int? page, int? pageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(obtenerPagina);

        if ((page is null) != (pageSize is null))
        {
            throw new ValidacionCamposException(new Dictionary<string, string[]>
            {
                [page is null ? "page" : "pageSize"] = ["Envía page y pageSize juntos, o ninguno."]
            });
        }
        if (page is { } unica && pageSize is { } tamano)
            return (await obtenerPagina(unica, tamano, ct)).Items;

        PagedResult<T> primera = await obtenerPagina(1, ExportacionLimites.TamanoPagina, ct);
        if (primera.TotalItems > ExportacionLimites.MaxFilas)
        {
            throw new ValidacionCamposException(new Dictionary<string, string[]>
            {
                ["filtros"] =
                [
                    $"El resultado tiene {primera.TotalItems} filas y el máximo de un PDF es {ExportacionLimites.MaxFilas}. Acota los filtros."
                ]
            });
        }

        var todas = new List<T>(primera.Items);
        for (int siguiente = 2; todas.Count < primera.TotalItems; siguiente++)
        {
            PagedResult<T> pagina = await obtenerPagina(siguiente, ExportacionLimites.TamanoPagina, ct);
            if (pagina.Items.Count == 0) break;
            todas.AddRange(pagina.Items);
        }
        return todas;
    }

    /// <summary>
    /// Variante para los servicios de personas y cuentas, que devuelven su propio
    /// tipo de página (<see cref="Personas.PagedResult{T}"/>).
    /// </summary>
    public static Task<IReadOnlyList<T>> RecolectarAsync<T>(
        Func<int, int, CancellationToken, Task<Personas.PagedResult<T>>> obtenerPagina,
        int? page, int? pageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(obtenerPagina);

        return RecolectarAsync<T>(
            async (p, tam, token) =>
            {
                Personas.PagedResult<T> resultado = await obtenerPagina(p, tam, token);
                return new PagedResult<T>(resultado.Items, resultado.Page, resultado.PageSize, resultado.TotalItems);
            },
            page, pageSize, ct);
    }

    private ArchivoPdf Construir(
        string nombreBase, string titulo, List<MetadatoPdf> metadatos,
        IReadOnlyList<SeccionPdf> secciones, ContextoExportacion contexto)
    {
        ArgumentNullException.ThrowIfNull(contexto);

        var cabecera = new List<MetadatoPdf>
        {
            new("Generado el", contexto.GeneradoEn.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC"),
            new("Usuario", contexto.Usuario)
        };
        cabecera.AddRange(metadatos);

        byte[] contenido = generador.Generar(new DocumentoPdf(titulo, contexto.GeneradoEn, cabecera, secciones));
        string fecha = contexto.GeneradoEn.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new ArchivoPdf($"{nombreBase}-{fecha}.pdf", contenido);
    }

    private static void AgregarComunes(
        List<MetadatoPdf> metadatos, ReporteOrden? orden, int? page, int? pageSize, int filas, bool graficos)
    {
        metadatos.Add(new("Orden", DescribirOrden(orden)));
        metadatos.Add(new("Contenido", page is { } p && pageSize is { } t
            ? $"Página {p} (tamaño {t}) de la tabla: {filas} filas"
            : $"Todo el resultado: {filas} filas"));
        if (graficos && page is not null)
            metadatos.Add(new("Gráficos", "Calculados sobre todo el resultado, no solo sobre la página"));
    }

    private static string DescribirOrden(ReporteOrden? orden)
    {
        if (orden is null || orden.EsPorDefecto) return "Por defecto";
        string direccion = orden.Descendente == true ? "descendente" : "ascendente";
        return orden.Columna is { } columna ? $"{columna} ({direccion})" : $"Por defecto ({direccion})";
    }

    private static string Fecha(DateTimeOffset fecha) =>
        fecha.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Num(int valor) => valor.ToString(CultureInfo.InvariantCulture);

    private static int Porcentaje(decimal fraccion) =>
        (int)decimal.Round(fraccion * 100m, MidpointRounding.AwayFromZero);
}
