using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Tests.Reportes;

public sealed class ReporteOrdenTests
{
    [Fact]
    public void Resolver_NormalizaLaColumnaYUsaLaDireccionPorDefectoDeCadaColumna()
    {
        ReporteOrden fecha = ReporteOrdenResolver.Resolver("FechaCreacion", null, ReporteColumnas.HorariosGenerados);
        ReporteOrden texto = ReporteOrdenResolver.Resolver("programaNombre", null, ReporteColumnas.HorariosGenerados);
        ReporteOrden explicita = ReporteOrdenResolver.Resolver("programaNombre", "DESC", ReporteColumnas.HorariosGenerados);

        Assert.Equal("fechaCreacion", fecha.Columna);
        Assert.True(fecha.Descendente);
        Assert.False(texto.Descendente);
        Assert.True(explicita.Descendente);
    }

    [Fact]
    public void Resolver_SinParametrosEsElOrdenPorDefectoYSoloDireccionNoTieneColumna()
    {
        Assert.True(ReporteOrdenResolver.Resolver(null, null, ReporteColumnas.HorariosValidados).EsPorDefecto);

        ReporteOrden soloDireccion = ReporteOrdenResolver.Resolver(" ", "asc", ReporteColumnas.HorariosValidados);
        Assert.Null(soloDireccion.Columna);
        Assert.False(soloDireccion.Descendente);
    }

    [Fact]
    public void Resolver_ReportaLosDosCamposInvalidosYListaLasColumnasPermitidas()
    {
        ValidacionCamposException error = Assert.Throws<ValidacionCamposException>(
            () => ReporteOrdenResolver.Resolver("noExiste", "arriba", ReporteColumnas.BloquesMasImpartidos));

        Assert.Contains("imparticiones", error.Errores["ordenarPor"][0]);
        Assert.True(error.Errores.ContainsKey("direccion"));
    }

    [Fact]
    public void Comprobar_RechazaUnaColumnaDeOtroReporte()
    {
        Assert.Throws<ValidacionCamposException>(
            () => ReporteOrdenResolver.Comprobar(new ReporteOrden("imparticiones"), ReporteColumnas.HorariosGenerados));
        ReporteOrdenResolver.Comprobar(null, ReporteColumnas.HorariosGenerados);
        ReporteOrdenResolver.Comprobar(ReporteOrden.PorDefecto, ReporteColumnas.HorariosGenerados);
    }

    [Fact]
    public void Ordenador_Bloques_OrdenaTextoSinMayusculasYEnumsPorValor()
    {
        BloqueMasImpartidoReporte[] filas =
        [
            Bloque("B", "Zeta", TipoActividad.Laboratorio, NivelComplejidad.Alto, 9),
            Bloque("a", "alfa", TipoActividad.Teoria, NivelComplejidad.Bajo, 5),
            Bloque("C", "Beta", TipoActividad.Practica, NivelComplejidad.Medio, 5)
        ];

        Assert.Equal(
            new[] { "a", "B", "C" },
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("descripcion", false)).Select(f => f.Descripcion).ToArray());
        Assert.Equal(
            "B",
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("tipoActividad", true))[0].Descripcion);
        Assert.Equal(
            "a",
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("nivelComplejidad", false))[0].Descripcion);
    }

    [Fact]
    public void Ordenador_Bloques_ConservaElOrdenDeEntradaEnLosEmpatesYElOrdenPorDefecto()
    {
        BloqueMasImpartidoReporte[] filas =
        [
            Bloque("x", "A", TipoActividad.Teoria, NivelComplejidad.Bajo, 5),
            Bloque("y", "A", TipoActividad.Teoria, NivelComplejidad.Bajo, 5),
            Bloque("z", "A", TipoActividad.Teoria, NivelComplejidad.Bajo, 9)
        ];

        Assert.Same(filas, ReporteOrdenador.Ordenar(filas, ReporteOrden.PorDefecto));
        Assert.Equal(
            new[] { "x", "y", "z" },
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("imparticiones", false)).Select(f => f.Descripcion).ToArray());
        // Solo dirección: se aplica a la columna por defecto (imparticiones).
        Assert.Equal(
            "z",
            ReporteOrdenador.Ordenar(filas, new ReporteOrden(null, true))[0].Descripcion);
    }

    [Fact]
    public void Ordenador_Comparacion_PonePromedioNuloAlFinalEnAmbasDirecciones()
    {
        ComparacionProgramaReporte[] filas =
        [
            Programa("Sin datos", 0, null, null),
            Programa("Alto", 10, 2.8m, NivelComplejidad.Alto),
            Programa("Bajo", 4, 1.2m, NivelComplejidad.Bajo)
        ];

        Assert.Equal(
            new[] { "Bajo", "Alto", "Sin datos" },
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("complejidadPromedio", false)).Select(f => f.ProgramaNombre).ToArray());
        Assert.Equal(
            new[] { "Alto", "Bajo", "Sin datos" },
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("complejidadPromedio", true)).Select(f => f.ProgramaNombre).ToArray());
        Assert.Equal(
            new[] { "Alto", "Bajo", "Sin datos" },
            ReporteOrdenador.Ordenar(filas, new ReporteOrden("programaNombre", false)).Select(f => f.ProgramaNombre).ToArray());
    }

    [Fact]
    public void Ordenador_Comparacion_SoloDireccionDescendenteInvierteElOrdenSolicitado()
    {
        ComparacionProgramaReporte[] filas = [Programa("Uno", 1, null, null), Programa("Dos", 2, null, null)];

        Assert.Equal(
            new[] { "Dos", "Uno" },
            ReporteOrdenador.Ordenar(filas, new ReporteOrden(null, true)).Select(f => f.ProgramaNombre).ToArray());
        Assert.Same(filas, ReporteOrdenador.Ordenar(filas, new ReporteOrden(null, false)));
    }

    [Fact]
    public void Graficos_HorariosGenerados_IncluyeTodosLosEstadosEnElOrdenDelFlujoConCeros()
    {
        IReadOnlyList<GraficoReporte> graficos = ReporteGraficos.HorariosGenerados(new ResumenHorariosGenerados(
            new Dictionary<EstadoHorario, int> { [EstadoHorario.Aprobado] = 3 },
            new Dictionary<NivelComplejidad, int> { [NivelComplejidad.Medio] = 3 }));

        PuntoGrafico[] estados = graficos[0].Series[0].Puntos.ToArray();
        Assert.Equal("horariosPorEstado", graficos[0].Id);
        Assert.Equal(8, estados.Length);
        Assert.Equal("pendienteValidacion", estados[1].Clave);
        Assert.Equal("aprobado", estados[4].Clave);
        Assert.Equal(3m, estados[4].Valor);
        Assert.Equal(0m, estados[0].Valor);
        Assert.Equal(
            new[] { 0m, 3m, 0m },
            graficos[1].Series[0].Puntos.Select(p => p.Valor ?? -1).ToArray());
    }

    [Fact]
    public void Graficos_HorariosValidados_RellenaMesesIntermediosYCruzaElAnio()
    {
        IReadOnlyList<GraficoReporte> graficos = ReporteGraficos.HorariosValidados(new ResumenHorariosValidados(
            [new MesValidaciones(2026, 11, 2), new MesValidaciones(2027, 1, 1)], []));

        PuntoGrafico[] meses = graficos[0].Series[0].Puntos.ToArray();
        Assert.Equal(new[] { "2026-11", "2026-12", "2027-01" }, meses.Select(p => p.Clave).ToArray());
        Assert.Equal(0m, meses[1].Valor);
        Assert.Equal("dic 2026", meses[1].Etiqueta);
        Assert.Empty(ReporteGraficos.HorariosValidados(new ResumenHorariosValidados([], []))[0].Series[0].Puntos);
    }

    [Fact]
    public void Graficos_Comparacion_UsaUnaSeriePorProgramaYDejaNuloElPromedioSinDatos()
    {
        IReadOnlyList<GraficoReporte> graficos = ReporteGraficos.ComparacionProgramas(
        [
            Programa("Informática", 4, 1.5m, NivelComplejidad.Medio),
            Programa("Biología", 0, null, null)
        ]);

        Assert.Equal(new[] { "Informática", "Biología" }, graficos[0].Series.Select(s => s.Nombre).ToArray());
        Assert.Equal(
            new[] { "bajo", "medio", "alto" },
            graficos[0].Series[0].Puntos.Select(p => p.Clave).ToArray());
        Assert.Equal(new[] { "teoria", "practica", "laboratorio" }, graficos[1].Series[0].Puntos.Select(p => p.Clave).ToArray());
        Assert.Equal(50m, graficos[1].Series[0].Puntos[0].Valor);
        Assert.Equal(1.5m, graficos[2].Series[0].Puntos[0].Valor);
        Assert.Null(graficos[2].Series[0].Puntos[1].Valor);
    }

    [Fact]
    public void Graficos_Bloques_SumaImparticionesPorComplejidadDeLasFilasDelResultado()
    {
        IReadOnlyList<GraficoReporte> graficos = ReporteGraficos.BloquesMasImpartidos(
        [
            Bloque("a", "A", TipoActividad.Teoria, NivelComplejidad.Bajo, 4),
            Bloque("b", "A", TipoActividad.Teoria, NivelComplejidad.Bajo, 2),
            Bloque("c", "A", TipoActividad.Teoria, NivelComplejidad.Alto, 1)
        ]);

        Assert.Equal(TipoGrafico.BarrasHorizontales, graficos[0].Tipo);
        Assert.Equal(3, graficos[0].Series[0].Puntos.Count);
        Assert.Equal(new[] { 6m, 0m, 1m }, graficos[1].Series[0].Puntos.Select(p => p.Valor ?? -1).ToArray());
    }

    private static BloqueMasImpartidoReporte Bloque(
        string descripcion, string asignatura, TipoActividad tipo, NivelComplejidad nivel, int imparticiones) =>
        new(Guid.NewGuid(), descripcion, Guid.NewGuid(), asignatura, tipo, nivel, imparticiones);

    private static ComparacionProgramaReporte Programa(
        string nombre, int imparticiones, decimal? promedio, NivelComplejidad? nivel) =>
        new(Guid.NewGuid(), nombre, imparticiones == 0 ? 0 : 1, imparticiones, [],
            [
                new DistribucionComplejidadReporte(NivelComplejidad.Bajo, imparticiones),
                new DistribucionComplejidadReporte(NivelComplejidad.Medio, 0),
                new DistribucionComplejidadReporte(NivelComplejidad.Alto, 0)
            ],
            imparticiones / 2, imparticiones - (imparticiones / 2), 0, promedio, nivel,
            new EquilibrioReporte(imparticiones == 0 ? 0 : 1, 0, 1, 1, 1, imparticiones != 0));
}
