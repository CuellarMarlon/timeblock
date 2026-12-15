using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Horarios;

public sealed class HorariosServiceTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly InicioAutorizacion = new(2026, 9, 7);
    private static readonly DateOnly Inicio = new(2026, 9, 7);
    private static readonly DateOnly Fin = new(2026, 12, 18);
    private const string PeriodoTexto = "07-09-2026 - 18-12-2026";

    private readonly FakeHorarioRepository _repositorio = new();
    private readonly HorariosService _servicio;
    private readonly ProgramaAcademico _programa;
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly Guid _asignatura = Guid.NewGuid();
    private readonly Guid _aula1 = Guid.NewGuid();
    private readonly Guid _aula2 = Guid.NewGuid();
    private readonly List<BloqueContenido> _teoria = [];
    private readonly List<BloqueContenido> _practica = [];

    public HorariosServiceTests()
    {
        _servicio = new HorariosService(_repositorio, new RelojFijo(Ahora));

        _programa = ProgramaAcademico.Crear(Guid.NewGuid(), "Informática", "Plan 2026");
        _programa.AsociarAsignatura(_asignatura);
        _repositorio.Programas.Add(_programa.Id);
        _repositorio.Coordinadores.Add(_coordinador);
        _repositorio.Aulas.Add(_aula1);
        _repositorio.Aulas.Add(_aula2);
        _repositorio.Autorizaciones.Add(Autorizacion(InicioAutorizacion, null, puedeGenerar: true));

        for (int i = 1; i <= 4; i++) _teoria.Add(Sembrar($"Teoría {i}", TipoActividad.Teoria));
        for (int i = 1; i <= 2; i++) _practica.Add(Sembrar($"Práctica {i}", TipoActividad.Practica));
    }

    private AutorizacionCoordinador Autorizacion(DateOnly inicio, DateOnly? fin, bool puedeGenerar, Guid? programaId = null) =>
        new(_coordinador, programaId ?? _programa.Id, inicio, fin, puedeGenerar, puedeValidar: false);

    private BloqueContenido Sembrar(
        string descripcion, TipoActividad tipo, NivelComplejidad nivel = NivelComplejidad.Medio,
        Guid? asignatura = null, bool asociarAlPrograma = true)
    {
        BloqueContenido bloque = BloqueContenido.Crear(descripcion, tipo, nivel, asignatura ?? _asignatura, _coordinador);
        if (asociarAlPrograma) bloque.AsociarPrograma(_programa);
        _repositorio.Bloques.Add(bloque.Id, bloque);
        return bloque;
    }

    private static readonly FranjaCommand[] LunesYMiercoles =
    [
        new(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(9, 30)),
        new(DayOfWeek.Wednesday, new TimeOnly(10, 0), new TimeOnly(11, 30)),
    ];

    /// <summary>
    /// Por defecto 10 imparticiones (6 de teoría y 4 de práctica) con cobertura
    /// total de los 6 bloques candidatos, que se dan en el orden de siembra.
    /// </summary>
    private DatosGeneracionCommand Datos(
        int cantidad = 10, int teoria = 60, int practica = 40, int laboratorio = 0, int cobertura = 100,
        NivelComplejidad nivel = NivelComplejidad.Medio, IReadOnlyList<Guid>? bloques = null,
        IReadOnlyList<FranjaCommand>? franjas = null, Guid? coordinador = null) =>
        new(coordinador ?? _coordinador, Inicio, Fin, franjas ?? LunesYMiercoles,
            bloques ?? _teoria.Concat(_practica).Select(b => b.Id).ToArray(),
            cantidad, teoria, practica, laboratorio, cobertura, nivel);

    private Task<HorarioDetalle> Generar(DatosGeneracionCommand? datos = null, Guid? programa = null) =>
        _servicio.GenerarAsync(new GenerarHorarioCommand(programa ?? _programa.Id, datos ?? Datos()), CancellationToken.None);

    private Task<HorarioDetalle> Regenerar(Guid horarioId, DatosGeneracionCommand datos) =>
        _servicio.RegenerarAsync(new RegenerarHorarioCommand(horarioId, datos), CancellationToken.None);

    private static async Task<ProblemaGeneracionException> Problema(Func<Task> accion) =>
        await Assert.ThrowsAsync<ProblemaGeneracionException>(accion);

    // ------------------------------------------------------------- Generar

    [Fact]
    public async Task Generar_Valido_GuardaElHorarioGeneradoConParametrosYAutorizacion()
    {
        HorarioDetalle detalle = await Generar();

        Horario horario = Assert.Single(_repositorio.Horarios);
        Assert.Same(horario, detalle.Horario);
        Assert.Equal(EstadoHorario.Generado, horario.Estado);
        Assert.Equal(Ahora, horario.FechaCreacion);
        Assert.Equal(PeriodoTexto, horario.PeriodoAcademico);
        Assert.Equal(_programa.Id, horario.ProgramaId);
        Assert.Equal(_coordinador, horario.CoordinadorId);
        Assert.Equal(InicioAutorizacion, horario.FechaInicioAutorizacion);
        Assert.Equal(10, horario.CantidadImparticionesSolicitada);
        Assert.Equal(0.6m, horario.ProporcionTeoria);
        Assert.Equal(0.4m, horario.ProporcionPractica);
        Assert.Equal(0m, horario.ProporcionLaboratorio);
        Assert.Equal(1m, horario.CoberturaSolicitada);
        Assert.Equal(NivelComplejidad.Medio, horario.ComplejidadSolicitada);
        Assert.Equal(10, detalle.CantTotalBloques);
        foreach (BloqueEnHorarioDetalle b in detalle.Bloques)
        {
            Assert.NotNull(b.Asociacion.HoraInicio);
            Assert.NotNull(b.Asociacion.AulaId);
            Assert.Equal(PeriodoTexto, b.Asociacion.PeriodoImp);
        }
    }

    [Fact]
    public async Task Generar_ResumenInformaCantidadTiposComplejidadYCobertura()
    {
        HorarioDetalle detalle = await Generar();

        ResumenHorario resumen = Assert.IsType<ResumenHorario>(detalle.Resumen);
        Assert.Equal(10, resumen.Imparticiones);
        Assert.Equal(6, resumen.BloquesDistintos);
        Assert.Equal(6, resumen.Teoria);
        Assert.Equal(4, resumen.Practica);
        Assert.Equal(0, resumen.Laboratorio);
        Assert.Equal(2m, resumen.ComplejidadPromedio);
        Assert.Equal(NivelComplejidad.Medio, resumen.NivelComplejidad);
        CoberturaAsignatura cobertura = Assert.Single(resumen.Cobertura!);
        Assert.Equal(_asignatura, cobertura.AsignaturaId);
        Assert.Equal(6, cobertura.BloquesSeleccionados);
        Assert.Equal(6, cobertura.BloquesRequeridos);
        Assert.Equal(6, cobertura.BloquesUtilizados);
    }

    [Fact]
    public async Task Obtener_DespuesDeGenerar_NoCalculaLaCoberturaPorqueLosCandidatosNoSeConservan()
    {
        HorarioDetalle creado = await Generar();

        HorarioDetalle obtenido = await _servicio.ObtenerAsync(creado.Horario.Id, CancellationToken.None);

        Assert.Null(obtenido.Resumen!.Cobertura);
        Assert.Equal(6, obtenido.Resumen.BloquesDistintos);
    }

    [Fact]
    public async Task Generar_ConRestosMayores_RepartePorTipoComoLaReglaDeProporciones()
    {
        // 7 imparticiones al 50/40/10: 3 de teoría, 3 de práctica y 1 de laboratorio.
        BloqueContenido laboratorio = Sembrar("Laboratorio 1", TipoActividad.Laboratorio);

        HorarioDetalle detalle = await Generar(Datos(
            cantidad: 7, teoria: 50, practica: 40, laboratorio: 10, cobertura: 0,
            bloques: _teoria.Concat(_practica).Append(laboratorio).Select(b => b.Id).ToArray()));

        Assert.Equal(7, detalle.Bloques.Count);
        Assert.Equal(3, detalle.Bloques.Count(b => b.Bloque.TipoActividad == TipoActividad.Teoria));
        Assert.Equal(3, detalle.Bloques.Count(b => b.Bloque.TipoActividad == TipoActividad.Practica));
        Assert.Equal(1, detalle.Bloques.Count(b => b.Bloque.TipoActividad == TipoActividad.Laboratorio));
    }

    [Fact]
    public async Task Generar_PrefiereUsarMasBloquesDistintosAunqueLaCoberturaPidaMenos()
    {
        HorarioDetalle detalle = await Generar(Datos(cantidad: 6, teoria: 100, practica: 0, cobertura: 0));

        Assert.Equal(4, detalle.Bloques.Select(b => b.Bloque.Id).Distinct().Count());
        Assert.Equal(6, detalle.Bloques.Count);
    }

    [Fact]
    public async Task Generar_RespetaElOrdenDeLosCandidatosDentroDeLaAsignatura()
    {
        // Candidatos en orden inverso: el generador debe seguir ese orden, no el de creación.
        Guid[] orden = _teoria.AsEnumerable().Reverse().Concat(_practica.AsEnumerable().Reverse()).Select(b => b.Id).ToArray();

        HorarioDetalle detalle = await Generar(Datos(bloques: orden));

        Guid[] cronologico = detalle.Bloques
            .OrderBy(b => b.Asociacion.Fecha).ThenBy(b => b.Asociacion.HoraInicio)
            .Select(b => b.Bloque.Id).ToArray();
        int posicion = -1;
        foreach (Guid id in cronologico)
        {
            int actual = Array.IndexOf(orden, id);
            Assert.True(actual >= posicion, "Un bloque anterior en la lista apareció después de uno posterior.");
            posicion = actual;
        }
    }

    [Fact]
    public async Task Generar_CadaEspacioSemanalConservaAsignaturaDiaHoraYAula()
    {
        HorarioDetalle detalle = await Generar();

        var espacios = detalle.Bloques.GroupBy(b => (b.Asociacion.Fecha.DayOfWeek, b.Asociacion.HoraInicio));
        foreach (var g in espacios)
        {
            Assert.Single(g.Select(b => b.Bloque.AsignaturaId).Distinct());
            Assert.Single(g.Select(b => b.Asociacion.HoraFin).Distinct());
            Assert.Single(g.Select(b => b.Asociacion.AulaId).Distinct());
        }
        foreach (BloqueEnHorarioDetalle b in detalle.Bloques)
        {
            Assert.True(b.Asociacion.Fecha.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday);
        }
    }

    [Fact]
    public async Task Generar_NoUsaUnAulaOcupadaPorOtroHorario()
    {
        for (DateOnly d = Inicio; d <= Fin; d = d.AddDays(1))
            _repositorio.OcupacionesExtra.Add(new ImparticionOcupada(_aula1, d, new TimeOnly(7, 0), new TimeOnly(12, 0)));

        HorarioDetalle detalle = await Generar();

        foreach (BloqueEnHorarioDetalle b in detalle.Bloques) Assert.Equal(_aula2, b.Asociacion.AulaId);
    }

    [Fact]
    public async Task Generar_UnIntervaloContiguoNoOcupaElAula()
    {
        for (DateOnly d = Inicio; d <= Fin; d = d.AddDays(1))
            _repositorio.OcupacionesExtra.Add(new ImparticionOcupada(_aula1, d, new TimeOnly(9, 30), new TimeOnly(10, 0)));
        _repositorio.Aulas.Remove(_aula2);

        HorarioDetalle detalle = await Generar();

        foreach (BloqueEnHorarioDetalle b in detalle.Bloques) Assert.Equal(_aula1, b.Asociacion.AulaId);
    }

    [Fact]
    public async Task Generar_OtroHorarioSoloUsaLasFechasQueElAulaTieneLibres()
    {
        _repositorio.Aulas.Remove(_aula2);
        HorarioDetalle primero = await Generar();
        HashSet<DateOnly> ocupadas = primero.Bloques.Select(b => b.Asociacion.Fecha).ToHashSet();

        // Con la misma plantilla y el aula única, solo quedan libres las fechas que el primero no usa.
        HorarioDetalle segundo = await Generar(Datos(cantidad: 20, cobertura: 0));
        foreach (BloqueEnHorarioDetalle b in segundo.Bloques) Assert.False(ocupadas.Contains(b.Asociacion.Fecha));

        ProblemaGeneracionException problema = await Problema(() => Generar(Datos(cantidad: 5, cobertura: 0)));
        Assert.Equal(TipoProblemaGeneracion.SinSolucion, problema.Tipo);
        Assert.Equal(2, _repositorio.Horarios.Count);
    }

    [Fact]
    public async Task Generar_CantidadMayorQueLosEspacios_ComprobadaSinSolucionYNoGuardaNada()
    {
        ProblemaGeneracionException problema = await Problema(() => Generar(Datos(cantidad: 61, cobertura: 0)));

        Assert.Equal(TipoProblemaGeneracion.SinSolucion, problema.Tipo);
        Assert.Contains("cantidadImparticiones", problema.Errores.Keys);
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_ComplejidadInalcanzable_SinSolucionIndicaElCampo()
    {
        ProblemaGeneracionException problema = await Problema(() => Generar(Datos(nivel: NivelComplejidad.Alto)));

        Assert.Equal(TipoProblemaGeneracion.SinSolucion, problema.Tipo);
        Assert.Contains("nivelComplejidad", problema.Errores.Keys);
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_BusquedaInterrumpida_NoAfirmaQueNoExisteSolucionNiGuarda()
    {
        var servicio = new HorariosService(_repositorio, new RelojFijo(Ahora), new LimitesBusqueda(0, TimeSpan.FromSeconds(1)));

        ProblemaGeneracionException problema = await Problema(
            () => servicio.GenerarAsync(new GenerarHorarioCommand(_programa.Id, Datos()), CancellationToken.None));

        Assert.Equal(TipoProblemaGeneracion.BusquedaInterrumpida, problema.Tipo);
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_ConErrorDePersistencia_LoPropagaYNoQuedaHorario()
    {
        _repositorio.ErrorAlGuardar = new ResourceConflictException("fallo");

        await Assert.ThrowsAsync<ResourceConflictException>(() => Generar());

        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_UsaLaAutorizacionVigenteDeInicioMasReciente()
    {
        _repositorio.Autorizaciones.Clear();
        _repositorio.Autorizaciones.Add(Autorizacion(new DateOnly(2026, 1, 1), null, true));
        _repositorio.Autorizaciones.Add(Autorizacion(new DateOnly(2026, 10, 1), null, true));

        HorarioDetalle detalle = await Generar();

        Assert.Equal(new DateOnly(2026, 10, 1), detalle.Horario.FechaInicioAutorizacion);
    }

    [Fact]
    public async Task Generar_ConUnaAutorizacionQueVenceHoy_LaConsideraVigente()
    {
        _repositorio.Autorizaciones.Clear();
        _repositorio.Autorizaciones.Add(Autorizacion(InicioAutorizacion, new DateOnly(2026, 10, 12), true));

        await Generar();

        Assert.Single(_repositorio.Horarios);
    }

    [Theory]
    [InlineData("sin")]
    [InlineData("vencida")]
    [InlineData("sinPermiso")]
    [InlineData("otroPrograma")]
    public async Task Generar_SinAutorizacionVigenteConPermiso_LanzaAutorizacionDeNegocio(string caso)
    {
        _repositorio.Autorizaciones.Clear();
        switch (caso)
        {
            case "vencida": _repositorio.Autorizaciones.Add(Autorizacion(InicioAutorizacion, new DateOnly(2026, 10, 11), true)); break;
            case "sinPermiso": _repositorio.Autorizaciones.Add(Autorizacion(InicioAutorizacion, null, false)); break;
            case "otroPrograma": _repositorio.Autorizaciones.Add(Autorizacion(InicioAutorizacion, null, true, Guid.NewGuid())); break;
        }

        var error = await Assert.ThrowsAsync<DomainException>(() => Generar());

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_ProgramaOCoordinadorInexistente_LanzaNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Generar(programa: Guid.NewGuid()));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Generar(Datos(coordinador: Guid.NewGuid())));
    }

    [Fact]
    public async Task Generar_BloqueInexistente_LanzaNoEncontradoYNoGuardaNada()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => Generar(Datos(bloques: [_teoria[0].Id, Guid.NewGuid()])));

        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_BloqueNoAsociadoOInactivo_IndicaSuPosicion()
    {
        BloqueContenido ajeno = Sembrar("Ajeno", TipoActividad.Teoria, asociarAlPrograma: false);
        BloqueContenido inactivo = Sembrar("Inactivo", TipoActividad.Teoria);
        inactivo.CambiarEstado(false);

        ProblemaGeneracionException problema = await Problema(
            () => Generar(Datos(bloques: [_teoria[0].Id, ajeno.Id, inactivo.Id])));

        Assert.Equal(TipoProblemaGeneracion.BloqueNoAsociado, problema.Tipo);
        Assert.Equal(["bloqueIds[1]", "bloqueIds[2]"], problema.Errores.Keys.Order().ToArray());
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_ConDatosInvalidos_InformaCadaCampoSinConsultar()
    {
        DatosGeneracionCommand invalido = Datos(
            cantidad: 0, teoria: 50, practica: 40, laboratorio: 20, cobertura: 101,
            bloques: [_teoria[0].Id, _teoria[0].Id],
            franjas:
            [
                new(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(10, 0)),
                new(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(11, 0)),
                new(DayOfWeek.Sunday, new TimeOnly(9, 0), new TimeOnly(8, 0)),
            ]) with { FechaFin = Inicio.AddDays(-1) };

        var error = await Assert.ThrowsAsync<ValidacionCamposException>(() => Generar(invalido));

        IReadOnlyDictionary<string, string[]> campos = error.Errores;
        Assert.Contains("fechaFin", campos.Keys);
        Assert.Contains("franjas[1].horaInicio", campos.Keys);
        Assert.Contains("franjas[2].diaSemana", campos.Keys);
        Assert.Contains("franjas[2].horaFin", campos.Keys);
        Assert.Contains("bloqueIds[1]", campos.Keys);
        Assert.Contains("cantidadImparticiones", campos.Keys);
        Assert.Contains("proporciones", campos.Keys);
        Assert.Contains("coberturaMinima", campos.Keys);
        Assert.Equal(0, _repositorio.Consultas);
    }

    [Fact]
    public async Task Generar_PeriodoMayorDe366Dias_LoRechaza()
    {
        var error = await Assert.ThrowsAsync<ValidacionCamposException>(
            () => Generar(Datos() with { FechaFin = Inicio.AddDays(367) }));

        Assert.Contains("fechaFin", error.Errores.Keys);
    }

    // ----------------------------------------------------------- Regenerar

    [Fact]
    public async Task Regenerar_ConservaElMismoHorarioYCambiaCriteriosYProgramacion()
    {
        HorarioDetalle original = await Generar();

        HorarioDetalle nuevo = await Regenerar(original.Horario.Id,
            Datos(cantidad: 5, teoria: 40, practica: 60, cobertura: 0) with { FechaFin = new DateOnly(2026, 11, 27) });

        Horario horario = Assert.Single(_repositorio.Horarios);
        Assert.Equal(original.Horario.Id, nuevo.Horario.Id);
        Assert.Equal(original.Horario.FechaCreacion, horario.FechaCreacion);
        Assert.Equal(original.Horario.FechaInicioAutorizacion, horario.FechaInicioAutorizacion);
        Assert.Equal("07-09-2026 - 27-11-2026", horario.PeriodoAcademico);
        Assert.Equal(5, horario.CantidadImparticionesSolicitada);
        Assert.Equal(5, horario.Bloques.Count);
        Assert.Equal(2, horario.Bloques.Count(b => _teoria.Any(t => t.Id == b.BloqueId)));
        foreach (BloqueEnHorario b in horario.Bloques) Assert.Equal("07-09-2026 - 27-11-2026", b.PeriodoImp);
        Assert.NotNull(nuevo.Resumen!.Cobertura);
    }

    [Fact]
    public async Task Regenerar_PuedeReutilizarLasAulasDeSuPropiaProgramacion()
    {
        _repositorio.Aulas.Remove(_aula2);
        HorarioDetalle original = await Generar();

        await Regenerar(original.Horario.Id, Datos(cantidad: 8, teoria: 50, practica: 50));

        Assert.Equal(8, Assert.Single(_repositorio.Horarios).Bloques.Count);
    }

    [Fact]
    public async Task Regenerar_SinSolucion_ConservaLaProgramacionYLosCriteriosAnteriores()
    {
        HorarioDetalle original = await Generar();
        string antes = Firma(original.Horario);

        ProblemaGeneracionException problema = await Problema(
            () => Regenerar(original.Horario.Id, Datos(cantidad: 500, cobertura: 0)));

        Assert.Equal(TipoProblemaGeneracion.SinSolucion, problema.Tipo);
        Assert.Equal(10, original.Horario.CantidadImparticionesSolicitada);
        Assert.Equal(antes, Firma(original.Horario));
    }

    [Fact]
    public async Task Regenerar_ConErrorAlGuardar_ConservaLaVersionValida()
    {
        HorarioDetalle original = await Generar();
        string antes = Firma(original.Horario);
        _repositorio.ErrorAlGuardar = new ResourceConflictException("fallo");

        await Assert.ThrowsAsync<ResourceConflictException>(
            () => Regenerar(original.Horario.Id, Datos(cantidad: 5, cobertura: 0)));

        Assert.Equal(10, original.Horario.CantidadImparticionesSolicitada);
        Assert.Equal(antes, Firma(original.Horario));
    }

    [Fact]
    public async Task Regenerar_OtroCoordinadorOSinAutorizacion_LanzaAutorizacionDeNegocio()
    {
        HorarioDetalle original = await Generar();
        Guid otro = Guid.NewGuid();
        _repositorio.Coordinadores.Add(otro);
        _repositorio.Autorizaciones.Add(new(otro, _programa.Id, InicioAutorizacion, null, true, false));

        var ajeno = await Assert.ThrowsAsync<DomainException>(() => Regenerar(original.Horario.Id, Datos(coordinador: otro)));
        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, ajeno.Tipo);

        _repositorio.Autorizaciones.RemoveAll(a => a.CoordinadorId == _coordinador);
        var sinAutorizacion = await Assert.ThrowsAsync<DomainException>(() => Regenerar(original.Horario.Id, Datos()));
        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, sinAutorizacion.Tipo);
    }

    [Fact]
    public async Task Regenerar_HorarioInexistente_LanzaNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Regenerar(Guid.NewGuid(), Datos()));
    }

    private static string Firma(Horario horario) =>
        string.Join("|", horario.Bloques.OrderBy(b => b.Fecha).ThenBy(b => b.HoraInicio)
            .Select(b => $"{b.Fecha:yyyyMMdd}/{b.HoraInicio}/{b.BloqueId}"));

    // ------------------------------------------------------------ Corregir

    private async Task<(HorarioDetalle Detalle, ImparticionCommand[] Clases)> GenerarParaCorregir()
    {
        // 5 imparticiones con 6 candidatos de teoría y práctica: queda un bloque sin usar.
        HorarioDetalle detalle = await Generar(Datos(cantidad: 5, teoria: 60, practica: 40, cobertura: 0));
        ImparticionCommand[] clases = detalle.Bloques
            .OrderBy(b => b.Asociacion.Fecha).ThenBy(b => b.Asociacion.HoraInicio)
            .Select(b => new ImparticionCommand(
                b.Bloque.Id, b.Asociacion.Fecha, b.Asociacion.HoraInicio!.Value, b.Asociacion.HoraFin!.Value, b.Asociacion.AulaId!.Value))
            .ToArray();
        return (detalle, clases);
    }

    private Task<HorarioDetalle> Corregir(Guid horarioId, IReadOnlyList<ImparticionCommand> clases, Guid? coordinador = null) =>
        _servicio.CorregirAsync(new CorregirProgramacionCommand(horarioId, coordinador ?? _coordinador, clases), CancellationToken.None);

    private ImparticionCommand[] SustituirPorUnBloqueSinUsar(ImparticionCommand[] clases)
    {
        Guid[] usados = clases.Select(c => c.BloqueId).ToArray();
        // Toda la teoría o práctica sin usar sirve; se elige una del mismo tipo que alguna clase.
        BloqueContenido sinUsar = _teoria.Concat(_practica).First(b => !usados.Contains(b.Id) &&
            clases.Any(c => _repositorio.Bloques[c.BloqueId].TipoActividad == b.TipoActividad));
        int indice = Array.FindIndex(clases, c => _repositorio.Bloques[c.BloqueId].TipoActividad == sinUsar.TipoActividad);
        ImparticionCommand[] corregidas = [.. clases];
        corregidas[indice] = clases[indice] with { BloqueId = sinUsar.Id };
        return corregidas;
    }

    [Fact]
    public async Task Corregir_SustituirUnBloquePorOtroDeLaMismaAsignaturaYTipo_ActualizaLaProgramacion()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();
        ImparticionCommand[] corregidas = SustituirPorUnBloqueSinUsar(clases);
        Guid nuevo = corregidas.Select(c => c.BloqueId).Except(clases.Select(c => c.BloqueId)).Single();

        HorarioDetalle resultado = await Corregir(detalle.Horario.Id, corregidas);

        Assert.Contains(resultado.Horario.Bloques, b => b.BloqueId == nuevo);
        Assert.Equal(5, resultado.Horario.Bloques.Count);
        Assert.Equal(5, resultado.Horario.CantidadImparticionesSolicitada);
    }

    [Fact]
    public async Task Corregir_ReduciendoLosBloquesDistintos_LoRechazaYConservaLaProgramacion()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();
        string antes = Firma(detalle.Horario);
        ImparticionCommand[] corregidas = [.. clases];
        corregidas[1] = clases[1] with { BloqueId = clases[0].BloqueId };

        ProblemaGeneracionException problema = await Problema(() => Corregir(detalle.Horario.Id, corregidas));

        Assert.Equal(TipoProblemaGeneracion.CorreccionInvalida, problema.Tipo);
        Assert.Equal(antes, Firma(detalle.Horario));
    }

    [Fact]
    public async Task Corregir_ConUnaClaseFueraDeLaPlantilla_LoRechaza()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();
        ImparticionCommand[] corregidas = [.. clases];
        corregidas[0] = clases[0] with { HoraInicio = new TimeOnly(13, 0), HoraFin = new TimeOnly(14, 30) };

        ProblemaGeneracionException problema = await Problema(() => Corregir(detalle.Horario.Id, corregidas));

        Assert.Equal(TipoProblemaGeneracion.CorreccionInvalida, problema.Tipo);
        Assert.Contains("bloques", problema.Errores.Keys);
    }

    [Fact]
    public async Task Corregir_ConUnaCantidadDistintaALaSolicitada_LoRechaza()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();

        ProblemaGeneracionException problema = await Problema(() => Corregir(detalle.Horario.Id, clases.Take(4).ToArray()));

        Assert.Contains("cantidadImparticiones", problema.Errores.Keys);
        Assert.Equal(5, detalle.Horario.Bloques.Count);
    }

    [Fact]
    public async Task Corregir_ConUnAulaOcupadaPorOtroHorario_LoRechaza()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();
        Guid aulaActual = clases[0].AulaId;
        // Cada espacio conserva su aula, así que el conflicto aparece si otro horario ocupa esa aula después de generar.
        _repositorio.OcupacionesExtra.Add(new ImparticionOcupada(aulaActual, clases[0].Fecha, clases[0].HoraInicio, clases[0].HoraFin));

        ProblemaGeneracionException problema = await Problema(() => Corregir(detalle.Horario.Id, clases));

        Assert.Equal(TipoProblemaGeneracion.CorreccionInvalida, problema.Tipo);
        Assert.Contains("aulaId", problema.Errores.Keys);
    }

    [Fact]
    public async Task Corregir_ConBloqueDeOtraAsignatura_LoRechaza()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();
        Guid otraAsignatura = Guid.NewGuid();
        _programa.AsociarAsignatura(otraAsignatura);
        BloqueContenido ajeno = Sembrar("Otra", _repositorio.Bloques[clases[0].BloqueId].TipoActividad, asignatura: otraAsignatura);
        ImparticionCommand[] corregidas = [.. clases];
        corregidas[0] = clases[0] with { BloqueId = ajeno.Id };

        ProblemaGeneracionException problema = await Problema(() => Corregir(detalle.Horario.Id, corregidas));

        Assert.Equal(TipoProblemaGeneracion.CorreccionInvalida, problema.Tipo);
    }

    [Fact]
    public async Task Corregir_OtroCoordinadorOBloqueInactivoOAulaInexistente_SeRechaza()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();

        var ajeno = await Assert.ThrowsAsync<DomainException>(() => Corregir(detalle.Horario.Id, clases, Guid.NewGuid()));
        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, ajeno.Tipo);

        ImparticionCommand[] aulaFalsa = [.. clases];
        aulaFalsa[0] = clases[0] with { AulaId = Guid.NewGuid() };
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Corregir(detalle.Horario.Id, aulaFalsa));

        _repositorio.Bloques[clases[0].BloqueId].CambiarEstado(false);
        ProblemaGeneracionException inactivo = await Problema(() => Corregir(detalle.Horario.Id, clases));
        Assert.Equal(TipoProblemaGeneracion.BloqueNoAsociado, inactivo.Tipo);
    }

    [Fact]
    public async Task Corregir_ConErrorAlGuardar_ConservaLaVersionAnterior()
    {
        (HorarioDetalle detalle, ImparticionCommand[] clases) = await GenerarParaCorregir();
        string antes = Firma(detalle.Horario);
        ImparticionCommand[] corregidas = SustituirPorUnBloqueSinUsar(clases);
        _repositorio.ErrorAlGuardar = new ResourceConflictException("fallo");

        await Assert.ThrowsAsync<ResourceConflictException>(() => Corregir(detalle.Horario.Id, corregidas));

        Assert.Equal(antes, Firma(detalle.Horario));
    }

    [Fact]
    public async Task Corregir_SinImparticiones_LanzaSolicitudInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Corregir(Guid.NewGuid(), []));
    }

    // ------------------------------------------------------------- Obtener

    [Fact]
    public async Task Obtener_Existente_DevuelveElHorarioConSusBloquesOrdenadosPorFechaYHora()
    {
        HorarioDetalle creado = await Generar();

        HorarioDetalle obtenido = await _servicio.ObtenerAsync(creado.Horario.Id, CancellationToken.None);

        Assert.Same(creado.Horario, obtenido.Horario);
        var orden = obtenido.Bloques.Select(b => (b.Asociacion.Fecha, b.Asociacion.HoraInicio)).ToArray();
        Assert.Equal(orden.OrderBy(o => o.Fecha).ThenBy(o => o.HoraInicio).ToArray(), orden);
    }

    [Fact]
    public async Task Obtener_Inexistente_LanzaNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(
            () => _servicio.ObtenerAsync(Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task Obtener_ConIdentificadorVacio_LanzaSolicitudInvalidaSinConsultar()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(
            () => _servicio.ObtenerAsync(Guid.Empty, CancellationToken.None));

        Assert.Equal(0, _repositorio.Consultas);
    }

    // -------------------------------------------------------------- Listar

    private Task<PagedResult<HorarioDetalle>> Listar(
        HorarioFilter? filtro = null, int? page = null, int? pageSize = null) =>
        _servicio.ListarAsync(filtro ?? new HorarioFilter(), page, pageSize, CancellationToken.None);

    [Fact]
    public async Task Listar_SinFiltros_UsaLaPaginacionPorDefectoYOrdenaDelMasReciente()
    {
        HorarioDetalle antiguo = await Generar(Datos(cantidad: 4, cobertura: 0));
        var posterior = new HorariosService(_repositorio, new RelojFijo(Ahora.AddDays(1)));
        HorarioDetalle reciente = await posterior.GenerarAsync(
            new GenerarHorarioCommand(_programa.Id, Datos(cantidad: 4, cobertura: 0)), CancellationToken.None);

        PagedResult<HorarioDetalle> resultado = await Listar();

        Assert.Equal(1, resultado.Page);
        Assert.Equal(20, resultado.PageSize);
        Assert.Equal(2, resultado.TotalItems);
        Assert.Equal(
            new[] { reciente.Horario.Id, antiguo.Horario.Id }, resultado.Items.Select(item => item.Horario.Id).ToArray());
        Assert.Equal(4, resultado.Items[0].Bloques.Count);
    }

    [Fact]
    public async Task Listar_FiltraPorProgramaPeriodoYEstado()
    {
        await Generar(Datos(cantidad: 4, cobertura: 0));

        Assert.Single((await Listar(new(ProgramaId: _programa.Id))).Items);
        Assert.Single((await Listar(new(PeriodoAcademico: $"  {PeriodoTexto} "))).Items);
        Assert.Equal(1, (await Listar(new(Estado: EstadoHorario.Generado))).TotalItems);
        Assert.Empty((await Listar(new(ProgramaId: Guid.NewGuid()))).Items);
        Assert.Empty((await Listar(new(PeriodoAcademico: "2030-2031"))).Items);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    public async Task Listar_ConPaginacionInvalida_LanzaErrorDeValidacion(int page, int pageSize)
    {
        var excepcion = await Assert.ThrowsAsync<DomainException>(() => Listar(page: page, pageSize: pageSize));

        Assert.Equal(TipoErrorDominio.Validacion, excepcion.Tipo);
    }

    [Fact]
    public async Task Listar_ConEstadoInvalido_LanzaSolicitudInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(
            () => Listar(new HorarioFilter(Estado: (EstadoHorario)99)));
    }
}
