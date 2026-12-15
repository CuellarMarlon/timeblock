using System.Diagnostics;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Domain.Tests.Horarios;

public sealed class GeneradorSemestralTests
{
    private static readonly PeriodoAcademico Periodo = new(new DateOnly(2026, 9, 7), new DateOnly(2026, 12, 18)); // 15 semanas
    private static readonly LimitesBusqueda Limites = new(2_000_000, TimeSpan.FromSeconds(10));
    private static readonly DayOfWeek[] Dias = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private static BloqueContenido Bloque(Guid asignatura, string nombre, TipoActividad tipo, NivelComplejidad nivel = NivelComplejidad.Medio) =>
        BloqueContenido.Crear(nombre, tipo, nivel, asignatura, Guid.NewGuid());

    private static FranjaSemanal[] Franjas(int cantidad) =>
        Enumerable.Range(0, cantidad)
            .Select(i => new FranjaSemanal(Dias[i % 5], new TimeOnly(8 + 2 * (i / 5), 0), new TimeOnly(9 + 2 * (i / 5), 30)))
            .ToArray();

    private static SolicitudGeneracion Solicitud(
        IReadOnlyList<BloqueContenido> candidatos, ParametrosGeneracion parametros, int franjas = 2, int aulas = 1,
        IReadOnlyList<ImparticionOcupada>? ocupadas = null, Guid[]? aulaIds = null, LimitesBusqueda? limites = null) =>
        new(Periodo, Franjas(franjas), candidatos, parametros,
            aulaIds ?? Enumerable.Range(0, aulas).Select(_ => Guid.NewGuid()).ToArray(), ocupadas ?? [], limites ?? Limites);

    private static ParametrosGeneracion Parametros(
        int cantidad, decimal teoria = 1m, decimal practica = 0m, decimal laboratorio = 0m, decimal cobertura = 0m,
        NivelComplejidad nivel = NivelComplejidad.Medio) =>
        new(cantidad, teoria, practica, laboratorio, cobertura, nivel);

    private static ResultadoGeneracion.Generado Generado(SolicitudGeneracion solicitud)
    {
        ResultadoGeneracion resultado = GeneradorSemestral.Generar(solicitud);
        var generado = Assert.IsType<ResultadoGeneracion.Generado>(resultado);
        Assert.Empty(ValidadorProgramacion.VerificarGeneracion(solicitud, generado.Clases));
        return generado;
    }

    [Fact]
    public void Genera_CantidadProporcionesYComplejidadSolicitadas()
    {
        Guid asignatura = Guid.NewGuid();
        BloqueContenido[] candidatos =
        [
            Bloque(asignatura, "t1", TipoActividad.Teoria), Bloque(asignatura, "t2", TipoActividad.Teoria),
            Bloque(asignatura, "p1", TipoActividad.Practica), Bloque(asignatura, "l1", TipoActividad.Laboratorio),
        ];

        var generado = Generado(Solicitud(candidatos, Parametros(10, 0.5m, 0.4m, 0.1m)));

        Assert.Equal(10, generado.Clases.Count);
        var porTipo = generado.Clases.GroupBy(c => candidatos.Single(b => b.Id == c.BloqueId).TipoActividad)
            .ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(5, porTipo[TipoActividad.Teoria]);
        Assert.Equal(4, porTipo[TipoActividad.Practica]);
        Assert.Equal(1, porTipo[TipoActividad.Laboratorio]);
    }

    [Fact]
    public void PrefiereMasBloquesDistintosYDespuesMenosCambiosDeTipo()
    {
        Guid asignatura = Guid.NewGuid();
        // Con 4 imparticiones al 50/50 se pueden usar 4 bloques distintos (2 teoría y 2 práctica).
        // t1,p1,t2,p2 cambia de tipo 3 veces; t1,p1,p2,t3 solo 2: es la mejor.
        BloqueContenido[] candidatos =
        [
            Bloque(asignatura, "t1", TipoActividad.Teoria), Bloque(asignatura, "p1", TipoActividad.Practica),
            Bloque(asignatura, "t2", TipoActividad.Teoria), Bloque(asignatura, "p2", TipoActividad.Practica),
            Bloque(asignatura, "t3", TipoActividad.Teoria),
        ];

        var generado = Generado(Solicitud(candidatos, Parametros(4, 0.5m, 0.5m), franjas: 1));

        Assert.Equal(4, generado.Preferencia.BloquesDistintos);
        Assert.Equal(2, generado.Preferencia.CambiosDeTipo);
    }

    [Fact]
    public void ConImparticionesDeSobra_RepiteBloquesConsecutivosYUsaTodosLosCandidatos()
    {
        Guid asignatura = Guid.NewGuid();
        BloqueContenido[] candidatos = [Bloque(asignatura, "t1", TipoActividad.Teoria), Bloque(asignatura, "t2", TipoActividad.Teoria), Bloque(asignatura, "t3", TipoActividad.Teoria)];

        var generado = Generado(Solicitud(candidatos, Parametros(10)));

        Assert.Equal(3, generado.Preferencia.BloquesDistintos);
        // Orden estricto: cada bloque forma un tramo continuo en el tiempo.
        Guid[] secuencia = generado.Clases.OrderBy(c => c.Fecha).ThenBy(c => c.HoraInicio).Select(c => c.BloqueId).ToArray();
        Assert.Equal(secuencia.OrderBy(id => Array.FindIndex(candidatos, b => b.Id == id)).ToArray(), secuencia);
    }

    [Fact]
    public void LaCoberturaMinimaObligaAUsarBloquesDeCadaAsignatura()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        BloqueContenido[] candidatos = Enumerable.Range(0, 4).Select(i => Bloque(a, $"a{i}", TipoActividad.Teoria))
            .Concat(Enumerable.Range(0, 4).Select(i => Bloque(b, $"b{i}", TipoActividad.Teoria))).ToArray();

        var generado = Generado(Solicitud(candidatos, Parametros(8, cobertura: 0.5m), franjas: 2));

        foreach (Guid asignatura in new[] { a, b })
        {
            Assert.True(generado.Clases.Where(c => candidatos.Single(x => x.Id == c.BloqueId).AsignaturaId == asignatura)
                .Select(c => c.BloqueId).Distinct().Count() >= 2);
        }
    }

    [Fact]
    public void NoUsaAulasOcupadasNiSolapaConEllas()
    {
        Guid ocupada = Guid.NewGuid(), libre = Guid.NewGuid();
        var ocupaciones = new List<ImparticionOcupada>();
        for (DateOnly d = Periodo.Inicio; d <= Periodo.Fin; d = d.AddDays(1))
            ocupaciones.Add(new ImparticionOcupada(ocupada, d, new TimeOnly(9, 0), new TimeOnly(10, 0)));
        BloqueContenido[] candidatos = [Bloque(Guid.NewGuid(), "t1", TipoActividad.Teoria)];

        var generado = Generado(Solicitud(candidatos, Parametros(5), aulaIds: [ocupada, libre], ocupadas: ocupaciones));

        foreach (ClaseGenerada clase in generado.Clases) Assert.Equal(libre, clase.AulaId);
    }

    [Fact]
    public void UnAulaOcupadaSoloAlgunasFechas_QuedaLibreEnLasDemas()
    {
        Guid aula = Guid.NewGuid();
        var ocupaciones = new List<ImparticionOcupada>();
        for (DateOnly d = Periodo.Inicio; d <= Periodo.Fin; d = d.AddDays(1))
            if (d.DayOfWeek == DayOfWeek.Monday && d.Day % 2 == 0)
                ocupaciones.Add(new ImparticionOcupada(aula, d, new TimeOnly(8, 0), new TimeOnly(9, 30)));
        BloqueContenido[] candidatos = [Bloque(Guid.NewGuid(), "t1", TipoActividad.Teoria)];

        // De los 15 lunes del período, 8 caen en día par y están ocupados: quedan 7 libres.
        var generado = Generado(Solicitud(candidatos, Parametros(7), franjas: 1, aulaIds: [aula], ocupadas: ocupaciones));
        Assert.IsType<ResultadoGeneracion.SinSolucion>(
            GeneradorSemestral.Generar(Solicitud(candidatos, Parametros(8), franjas: 1, aulaIds: [aula], ocupadas: ocupaciones)));

        Assert.Equal(7, generado.Clases.Count);
        Assert.False(generado.Clases.Any(c => c.Fecha.Day % 2 == 0));
    }

    [Fact]
    public void LaImposibilidadComprobadaIndicaLosCamposImplicados()
    {
        Guid asignatura = Guid.NewGuid();
        BloqueContenido[] soloTeoria = [Bloque(asignatura, "t1", TipoActividad.Teoria)];

        var demasiadas = Assert.IsType<ResultadoGeneracion.SinSolucion>(
            GeneradorSemestral.Generar(Solicitud(soloTeoria, Parametros(31), franjas: 2)));
        Assert.Contains("cantidadImparticiones", demasiadas.Campos);

        var sinPractica = Assert.IsType<ResultadoGeneracion.SinSolucion>(
            GeneradorSemestral.Generar(Solicitud(soloTeoria, Parametros(4, 0.5m, 0.5m))));
        Assert.Contains("proporciones", sinPractica.Campos);

        var complejidad = Assert.IsType<ResultadoGeneracion.SinSolucion>(
            GeneradorSemestral.Generar(Solicitud(soloTeoria, Parametros(4, nivel: NivelComplejidad.Alto))));
        Assert.Contains("nivelComplejidad", complejidad.Campos);

        var cobertura = Assert.IsType<ResultadoGeneracion.SinSolucion>(GeneradorSemestral.Generar(
            Solicitud([.. soloTeoria, Bloque(Guid.NewGuid(), "x", TipoActividad.Teoria), Bloque(Guid.NewGuid(), "y", TipoActividad.Teoria)],
                Parametros(2, cobertura: 1m), franjas: 1)));
        Assert.Contains("franjas", cobertura.Campos);

        var sinAulas = Assert.IsType<ResultadoGeneracion.SinSolucion>(
            GeneradorSemestral.Generar(Solicitud(soloTeoria, Parametros(2), aulas: 0)));
        Assert.Contains("franjas", sinAulas.Campos);
    }

    [Fact]
    public void ElLimiteTecnicoSeInformaComoInterrumpidaYNoComoSinSolucion()
    {
        BloqueContenido[] candidatos = [Bloque(Guid.NewGuid(), "t1", TipoActividad.Teoria), Bloque(Guid.NewGuid(), "t2", TipoActividad.Teoria)];

        ResultadoGeneracion resultado = GeneradorSemestral.Generar(
            Solicitud(candidatos, Parametros(6), limites: new LimitesBusqueda(0, TimeSpan.FromSeconds(1))));

        Assert.IsType<ResultadoGeneracion.Interrumpida>(resultado);
    }

    [Fact]
    public void ElResultadoEsDeterminista()
    {
        Guid asignatura = Guid.NewGuid();
        BloqueContenido[] candidatos = Enumerable.Range(0, 8)
            .Select(i => Bloque(asignatura, $"b{i}", i % 2 == 0 ? TipoActividad.Teoria : TipoActividad.Practica)).ToArray();
        SolicitudGeneracion solicitud = Solicitud(candidatos, Parametros(12, 0.5m, 0.5m), franjas: 2);

        var uno = Generado(solicitud);
        var dos = Generado(solicitud);

        Assert.Equal(uno.Clases, dos.Clases);
    }

    [Fact]
    public void Toda_ProgramacionGeneradaEnCasosAleatoriosCumpleTodasLasReglas()
    {
        var azar = new Random(2026);
        int generadas = 0;
        for (int caso = 0; caso < 250; caso++)
        {
            var candidatos = new List<BloqueContenido>();
            for (int a = 0, total = azar.Next(1, 5); a < total; a++)
            {
                Guid asignatura = Guid.NewGuid();
                for (int i = 0, n = azar.Next(1, 9); i < n; i++)
                    candidatos.Add(Bloque(asignatura, $"c{caso}-{a}-{i}", (TipoActividad)azar.Next(1, 4), (NivelComplejidad)azar.Next(1, 4)));
            }
            int franjas = azar.Next(1, 6);
            int teoria = azar.Next(0, 11) * 10, practica = azar.Next(0, 11 - teoria / 10) * 10;
            var parametros = new ParametrosGeneracion(
                azar.Next(1, franjas * 15), teoria / 100m, practica / 100m, (100 - teoria - practica) / 100m,
                azar.Next(0, 11) / 10m, (NivelComplejidad)azar.Next(1, 4));
            SolicitudGeneracion solicitud = Solicitud(candidatos, parametros, franjas, aulas: azar.Next(1, 3),
                limites: new LimitesBusqueda(200_000, TimeSpan.FromSeconds(5)));

            if (GeneradorSemestral.Generar(solicitud) is ResultadoGeneracion.Generado g)
            {
                generadas++;
                Assert.Empty(ValidadorProgramacion.VerificarGeneracion(solicitud, g.Clases));
            }
        }
        Assert.True(generadas >= 25, $"Se esperaban suficientes casos con solución y hubo {generadas}.");
    }

    /// <summary>Volumen representativo: 8 asignaturas, 200 candidatos, 16 franjas y 200 imparticiones.</summary>
    [Fact]
    public void VolumenRepresentativo_SeResuelveEnPocosSegundos()
    {
        var azar = new Random(1);
        Guid[] asignaturas = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToArray();
        BloqueContenido[] candidatos = Enumerable.Range(0, 200)
            .Select(i => Bloque(asignaturas[i % 8], $"b{i}", (TipoActividad)azar.Next(1, 4), (NivelComplejidad)azar.Next(1, 4))).ToArray();
        var periodo = new PeriodoAcademico(new DateOnly(2026, 9, 7), new DateOnly(2027, 1, 29));
        var solicitud = new SolicitudGeneracion(periodo, Franjas(16), candidatos,
            Parametros(200, 0.5m, 0.4m, 0.1m, 0.4m), Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray(), [], Limites);

        var reloj = Stopwatch.StartNew();
        ResultadoGeneracion resultado = GeneradorSemestral.Generar(solicitud);
        reloj.Stop();

        var generado = Assert.IsType<ResultadoGeneracion.Generado>(resultado);
        Assert.Empty(ValidadorProgramacion.VerificarGeneracion(solicitud, generado.Clases));
        Assert.True(reloj.Elapsed < TimeSpan.FromSeconds(5), $"Tardó {reloj.Elapsed}.");
    }
}
