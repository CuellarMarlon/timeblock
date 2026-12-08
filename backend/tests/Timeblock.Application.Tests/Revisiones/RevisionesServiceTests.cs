using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Horarios;
using Timeblock.Application.Revisiones;
using Timeblock.Application.Tests.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Revisiones;

public sealed class RevisionesServiceTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Inicio = new(2026, 9, 7);
    private static readonly DateOnly Fin = new(2026, 12, 18);

    private readonly FakeHorarioRepository _horarios = new();
    private readonly FakeRevisionRepository _revisiones;
    private readonly HorariosService _generador;
    private readonly RevisionesService _servicio;
    private readonly ProgramaAcademico _programa;
    private readonly Guid _creador = Guid.NewGuid();
    private readonly Guid _otroCoordinador = Guid.NewGuid();
    private readonly Guid _jefe = Guid.NewGuid();
    private readonly Guid _otroJefe = Guid.NewGuid();
    private readonly Guid _asignatura = Guid.NewGuid();
    private readonly List<BloqueContenido> _bloques = [];

    public RevisionesServiceTests()
    {
        _revisiones = new FakeRevisionRepository(_horarios);
        _generador = new HorariosService(_horarios, new RelojFijo(Ahora));
        _servicio = new RevisionesService(_revisiones, _horarios, _generador, new RelojFijo(Ahora));

        _programa = ProgramaAcademico.Crear(Guid.NewGuid(), "Informática", "Plan 2026");
        _programa.AsociarAsignatura(_asignatura);
        _horarios.Programas.Add(_programa.Id);
        _horarios.Coordinadores.Add(_creador);
        _horarios.Coordinadores.Add(_otroCoordinador);
        _horarios.Aulas.Add(Guid.NewGuid());
        _horarios.Aulas.Add(Guid.NewGuid());
        _horarios.Autorizaciones.Add(new(_creador, _programa.Id, new DateOnly(2026, 9, 7), null, true, false));
        _horarios.Autorizaciones.Add(new(_otroCoordinador, _programa.Id, new DateOnly(2026, 9, 7), null, true, false));
        _revisiones.Jefes.Add(_jefe);
        _revisiones.Jefes.Add(_otroJefe);

        for (int i = 1; i <= 4; i++) _bloques.Add(Sembrar($"Teoría {i}", TipoActividad.Teoria));
        for (int i = 1; i <= 2; i++) _bloques.Add(Sembrar($"Práctica {i}", TipoActividad.Practica));
    }

    private BloqueContenido Sembrar(string descripcion, TipoActividad tipo, bool asociar = true)
    {
        BloqueContenido bloque = BloqueContenido.Crear(descripcion, tipo, NivelComplejidad.Medio, _asignatura, _creador);
        if (asociar) bloque.AsociarPrograma(_programa);
        _horarios.Bloques.Add(bloque.Id, bloque);
        return bloque;
    }

    private DatosGeneracionCommand Datos(Guid? coordinador = null, int cantidad = 10, int cobertura = 100, IReadOnlyList<Guid>? bloques = null) =>
        new(coordinador ?? _creador, Inicio, Fin,
            [new(DayOfWeek.Monday, new TimeOnly(8, 0), new TimeOnly(9, 30)), new(DayOfWeek.Wednesday, new TimeOnly(10, 0), new TimeOnly(11, 30))],
            bloques ?? _bloques.Select(b => b.Id).ToArray(), cantidad, 60, 40, 0, cobertura, NivelComplejidad.Medio);

    /// <summary>Un horario generado por el creador y llevado a <c>EN_REVISION</c>.</summary>
    private async Task<Horario> HorarioEnRevision(EstadoHorario estado = EstadoHorario.EnRevision)
    {
        HorarioDetalle detalle = await _generador.GenerarAsync(new GenerarHorarioCommand(_programa.Id, Datos()), CancellationToken.None);
        LlevarA(detalle.Horario, estado);
        return detalle.Horario;
    }

    /// <summary><c>EN_REVISION</c> se alcanza con el flujo real de M6-13; los demás estados se fuerzan.</summary>
    private static void LlevarA(Horario horario, EstadoHorario estado)
    {
        if (estado == EstadoHorario.EnRevision)
        {
            horario.EnviarAValidacion();
            horario.ValidarYEnviarARevision();
        }
        else
        {
            EstadosDePrueba.Forzar(horario, estado);
        }
    }

    private Task<RevisionDetalle> Revisar(
        Guid horarioId, DecisionRevision decision = DecisionRevision.Aprobado, string? observaciones = null,
        string? criterios = null, Guid? jefe = null) =>
        _servicio.RevisarAsync(new RevisarHorarioCommand(horarioId, jefe ?? _jefe, decision, observaciones, criterios), CancellationToken.None);

    private async Task<(Horario Original, RevisionDetalle Revision)> SolicitarRegeneracion()
    {
        Horario original = await HorarioEnRevision();
        RevisionDetalle revision = await Revisar(original.Id, DecisionRevision.SolicitarNuevaGeneracion, "Demasiada teoría", "Más práctica y menos teoría");
        return (original, revision);
    }

    private Task<HorarioDetalle> Sustituir(Guid revisionId, DatosGeneracionCommand? datos = null, HorariosService? generador = null) =>
        new RevisionesService(_revisiones, _horarios, generador ?? _generador, new RelojFijo(Ahora))
            .GenerarSustitutoAsync(new GenerarSustitutoCommand(revisionId, datos ?? Datos(_otroCoordinador)), CancellationToken.None);

    // ------------------------------------------------------------- Revisar

    [Fact]
    public async Task Aprobar_RegistraLaRevisionYDejaElHorarioAprobado()
    {
        Horario horario = await HorarioEnRevision();

        RevisionDetalle detalle = await Revisar(horario.Id, DecisionRevision.Aprobado, "  Cumple  ");

        Revision revision = Assert.Single(_revisiones.Revisiones);
        Assert.Same(revision, detalle.Revision);
        Assert.Equal(horario.Id, revision.HorarioId);
        Assert.Equal(_jefe, revision.JefeDepartamentoId);
        Assert.Equal(Ahora, revision.Fecha);
        Assert.Equal(DecisionRevision.Aprobado, revision.Decision);
        Assert.Equal("Cumple", revision.Observaciones);
        Assert.Null(revision.CriteriosNuevaGeneracion);
        Assert.Equal(EstadoHorario.Aprobado, horario.Estado);
        Assert.Equal(EstadoHorario.Aprobado, detalle.EstadoHorario);
        Assert.Null(detalle.HorarioSustitutoId);
    }

    [Fact]
    public async Task SolicitarNuevaGeneracion_GuardaObservacionesYCriteriosYDejaRequiereRegeneracion()
    {
        Horario horario = await HorarioEnRevision();

        RevisionDetalle detalle = await Revisar(
            horario.Id, DecisionRevision.SolicitarNuevaGeneracion, "Poca práctica", "  Subir la práctica al 60 %  ");

        Assert.Equal(EstadoHorario.RequiereRegeneracion, horario.Estado);
        Assert.Equal("Poca práctica", detalle.Revision.Observaciones);
        Assert.Equal("Subir la práctica al 60 %", detalle.Revision.CriteriosNuevaGeneracion);
        Assert.Equal(DecisionRevision.SolicitarNuevaGeneracion, detalle.Revision.Decision);
    }

    [Fact]
    public async Task CualquierJefeDeDepartamentoPuedeRevisarSinEstarAsociadoAlPrograma()
    {
        Horario uno = await HorarioEnRevision();
        Horario dos = (await _generador.GenerarAsync(new GenerarHorarioCommand(_programa.Id, Datos(cantidad: 4, cobertura: 0)), CancellationToken.None)).Horario;
        LlevarA(dos, EstadoHorario.EnRevision);

        await Revisar(uno.Id, jefe: _jefe);
        await Revisar(dos.Id, jefe: _otroJefe);

        Assert.Equal([_jefe, _otroJefe], _revisiones.Revisiones.Select(r => r.JefeDepartamentoId).ToArray());
    }

    [Theory]
    [InlineData(DecisionRevision.SolicitarNuevaGeneracion, null)]
    [InlineData(DecisionRevision.SolicitarNuevaGeneracion, "   ")]
    [InlineData(DecisionRevision.Aprobado, "No debería haber criterios")]
    public async Task RevisarConCriteriosInconsistentes_LanzaValidacionYNoCambiaNada(DecisionRevision decision, string? criterios)
    {
        Horario horario = await HorarioEnRevision();

        var error = await Assert.ThrowsAsync<DomainException>(() => Revisar(horario.Id, decision, criterios: criterios));

        Assert.Equal(TipoErrorDominio.Validacion, error.Tipo);
        Assert.Empty(_revisiones.Revisiones);
        Assert.Equal(EstadoHorario.EnRevision, horario.Estado);
    }

    [Fact]
    public async Task RevisarConTextosDemasiadoLargos_LoRechaza()
    {
        Horario horario = await HorarioEnRevision();

        await Assert.ThrowsAsync<DomainException>(() => Revisar(horario.Id, observaciones: new string('a', Revision.LongitudMaximaObservaciones + 1)));
        await Assert.ThrowsAsync<DomainException>(() => Revisar(
            horario.Id, DecisionRevision.SolicitarNuevaGeneracion, criterios: new string('a', Revision.LongitudMaximaCriterios + 1)));
        Assert.Empty(_revisiones.Revisiones);
    }

    [Fact]
    public async Task RevisarSiNoEsJefe_LanzaAutorizacionDeNegocioYNoCambiaNada()
    {
        Horario horario = await HorarioEnRevision();

        // Un coordinador, aunque genere o valide, no revisa: la revisión es del jefe de departamento.
        var error = await Assert.ThrowsAsync<DomainException>(() => Revisar(horario.Id, jefe: _creador));

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);
        Assert.Empty(_revisiones.Revisiones);
        Assert.Equal(EstadoHorario.EnRevision, horario.Estado);
    }

    [Fact]
    public async Task Revisar_HorarioInexistenteOIdentificadoresInvalidos()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Revisar(Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Revisar(Guid.Empty));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Revisar(Guid.NewGuid(), jefe: Guid.Empty));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Revisar(Guid.NewGuid(), (DecisionRevision)99));
    }

    [Theory]
    [InlineData(EstadoHorario.Generado)]
    [InlineData(EstadoHorario.PendienteValidacion)]
    [InlineData(EstadoHorario.Validado)]
    [InlineData(EstadoHorario.Aprobado)]
    [InlineData(EstadoHorario.RequiereRegeneracion)]
    [InlineData(EstadoHorario.Rechazado)]
    [InlineData(EstadoHorario.Cancelado)]
    public async Task Revisar_SoloAdmiteHorariosEnRevision(EstadoHorario estado)
    {
        Horario horario = await HorarioEnRevision(estado);

        var error = await Assert.ThrowsAsync<ProblemaRevisionException>(() => Revisar(horario.Id));

        Assert.Equal(TipoProblemaRevision.EstadoInvalido, error.Tipo);
        Assert.Empty(_revisiones.Revisiones);
        Assert.Equal(estado, horario.Estado);
    }

    [Fact]
    public async Task UnSegundoJefeNoPuedeRevisarElMismoHorario()
    {
        Horario horario = await HorarioEnRevision();
        await Revisar(horario.Id, jefe: _jefe);

        await Assert.ThrowsAsync<ProblemaRevisionException>(
            () => Revisar(horario.Id, DecisionRevision.SolicitarNuevaGeneracion, criterios: "otro", jefe: _otroJefe));

        Assert.Single(_revisiones.Revisiones);
        Assert.Equal(EstadoHorario.Aprobado, horario.Estado);
    }

    [Fact]
    public async Task Revisar_ConErrorAlGuardar_ConservaElEstadoYNoQuedaRevision()
    {
        Horario horario = await HorarioEnRevision();
        _revisiones.ErrorAlGuardar = new ResourceConflictException("fallo");

        await Assert.ThrowsAsync<ResourceConflictException>(() => Revisar(horario.Id));

        Assert.Empty(_revisiones.Revisiones);
        Assert.Equal(EstadoHorario.EnRevision, horario.Estado);
    }

    // ---------------------------------------------------- Sustituto vinculado

    [Fact]
    public async Task GenerarSustituto_CreaElHorarioVinculadoYSoloEntoncesRechazaAlOriginal()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();

        HorarioDetalle nuevo = await Sustituir(revision.Revision.Id, Datos(_otroCoordinador, cantidad: 6, cobertura: 0));

        Assert.Equal(EstadoHorario.Rechazado, original.Estado);
        Assert.Equal(2, _horarios.Horarios.Count);
        Assert.Equal(EstadoHorario.Generado, nuevo.Horario.Estado);
        Assert.Equal(revision.Revision.Id, nuevo.Horario.RevisionOrigenId);
        Assert.Equal(original.ProgramaId, nuevo.Horario.ProgramaId);
        Assert.Equal(_otroCoordinador, nuevo.Horario.CoordinadorId);
        Assert.Equal(6, nuevo.Horario.CantidadImparticionesSolicitada);
        Assert.Equal(6, nuevo.Bloques.Count);
        RevisionDetalle consultada = await _servicio.ObtenerAsync(revision.Revision.Id, CancellationToken.None);
        Assert.Equal(nuevo.Horario.Id, consultada.HorarioSustitutoId);
        Assert.Equal(EstadoHorario.Rechazado, consultada.EstadoHorario);
        // Los criterios del jefe siguen en la revisión; los parámetros usados, en el nuevo horario.
        Assert.Equal("Más práctica y menos teoría", consultada.Revision.CriteriosNuevaGeneracion);
    }

    [Fact]
    public async Task GenerarSustituto_PuedeHacerloElMismoCreadorOUnoQueNoCreoElOriginal()
    {
        (_, RevisionDetalle revision) = await SolicitarRegeneracion();

        HorarioDetalle nuevo = await Sustituir(revision.Revision.Id, Datos(_creador, cantidad: 6, cobertura: 0));

        Assert.Equal(_creador, nuevo.Horario.CoordinadorId);
    }

    [Fact]
    public async Task GenerarSustituto_SinSolucion_ConservaElOriginalEnRequiereRegeneracion()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();

        var problema = await Assert.ThrowsAsync<ProblemaGeneracionException>(
            () => Sustituir(revision.Revision.Id, Datos(_otroCoordinador, cantidad: 500, cobertura: 0)));

        Assert.Equal(TipoProblemaGeneracion.SinSolucion, problema.Tipo);
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
        Assert.Null((await _servicio.ObtenerAsync(revision.Revision.Id, CancellationToken.None)).HorarioSustitutoId);
    }

    [Fact]
    public async Task GenerarSustituto_ConBusquedaInterrumpida_ConservaElOriginal()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();
        var limitado = new HorariosService(_horarios, new RelojFijo(Ahora), new LimitesBusqueda(0, TimeSpan.FromSeconds(1)));

        var problema = await Assert.ThrowsAsync<ProblemaGeneracionException>(
            () => Sustituir(revision.Revision.Id, generador: limitado));

        Assert.Equal(TipoProblemaGeneracion.BusquedaInterrumpida, problema.Tipo);
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task GenerarSustituto_ConErrorAlGuardar_NoDejaSustitutoNiRechazaAlOriginal()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();
        _revisiones.ErrorAlGuardar = new ResourceConflictException("fallo");

        await Assert.ThrowsAsync<ResourceConflictException>(() => Sustituir(revision.Revision.Id));

        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task CadaRevisionOriginaComoMaximoUnSustituto()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();
        HorarioDetalle primero = await Sustituir(revision.Revision.Id, Datos(_otroCoordinador, cantidad: 6, cobertura: 0));

        var segundo = await Assert.ThrowsAsync<ProblemaRevisionException>(
            () => Sustituir(revision.Revision.Id, Datos(_creador, cantidad: 4, cobertura: 0)));

        Assert.Equal(TipoProblemaRevision.SustitutoExistente, segundo.Tipo);
        Assert.Equal(2, _horarios.Horarios.Count);
        Assert.Equal(1, _horarios.Horarios.Count(h => h.RevisionOrigenId == revision.Revision.Id));
        Assert.Equal(primero.Horario.Id, _horarios.Horarios.Single(h => h.RevisionOrigenId == revision.Revision.Id).Id);
        Assert.Equal(EstadoHorario.Rechazado, original.Estado);
    }

    [Fact]
    public async Task GenerarSustituto_DeUnaRevisionAprobada_LoRechaza()
    {
        Horario horario = await HorarioEnRevision();
        RevisionDetalle revision = await Revisar(horario.Id);

        var error = await Assert.ThrowsAsync<ProblemaRevisionException>(() => Sustituir(revision.Revision.Id));

        Assert.Equal(TipoProblemaRevision.EstadoInvalido, error.Tipo);
        Assert.Equal(EstadoHorario.Aprobado, horario.Estado);
    }

    [Fact]
    public async Task GenerarSustituto_SiElOriginalNoEstaEnRequiereRegeneracion_LoRechaza()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();
        EstadosDePrueba.Forzar(original, EstadoHorario.EnRevision);

        var error = await Assert.ThrowsAsync<ProblemaRevisionException>(() => Sustituir(revision.Revision.Id));

        Assert.Equal(TipoProblemaRevision.EstadoInvalido, error.Tipo);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task GenerarSustituto_SinPuedeGenerarVigenteEnElProgramaDelOriginal_LanzaAutorizacionDeNegocio()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();
        Guid sinPermiso = Guid.NewGuid();
        _horarios.Coordinadores.Add(sinPermiso);
        _horarios.Autorizaciones.Add(new(sinPermiso, _programa.Id, new DateOnly(2026, 9, 7), null, puedeGenerar: false, puedeValidar: true));
        Guid sinAutorizar = Guid.NewGuid();
        _horarios.Coordinadores.Add(sinAutorizar);

        var sinPuedeGenerar = await Assert.ThrowsAsync<DomainException>(() => Sustituir(revision.Revision.Id, Datos(sinPermiso)));
        var sinAutorizacion = await Assert.ThrowsAsync<DomainException>(() => Sustituir(revision.Revision.Id, Datos(sinAutorizar)));

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, sinPuedeGenerar.Tipo);
        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, sinAutorizacion.Tipo);
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task GenerarSustituto_ConUnBloqueDeOtroProgramaODatosInvalidos_NoCambiaElOriginal()
    {
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion();
        BloqueContenido ajeno = Sembrar("Ajeno", TipoActividad.Teoria, asociar: false);

        var bloque = await Assert.ThrowsAsync<ProblemaGeneracionException>(
            () => Sustituir(revision.Revision.Id, Datos(_otroCoordinador, bloques: [_bloques[0].Id, ajeno.Id])));
        var invalido = await Assert.ThrowsAsync<ValidacionCamposException>(
            () => Sustituir(revision.Revision.Id, Datos(_otroCoordinador, cantidad: 0)));

        Assert.Equal(TipoProblemaGeneracion.BloqueNoAsociado, bloque.Tipo);
        Assert.Contains("cantidadImparticiones", invalido.Errores.Keys);
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task GenerarSustituto_RevisionInexistenteOIdentificadorVacio()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Sustituir(Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Sustituir(Guid.Empty));
    }

    [Fact]
    public async Task ElOriginalRechazadoSigueOcupandoSusAulas_ElSustitutoNoReutilizaSusFechas()
    {
        // Mientras no se decida qué estados liberan aulas, el original conserva sus imparticiones y la
        // restricción de aulas de la base no distingue estados: el sustituto solo usa fechas libres.
        _horarios.Aulas.Clear();
        _horarios.Aulas.Add(Guid.NewGuid());
        (Horario original, RevisionDetalle revision) = await SolicitarRegeneracion(); // usa 10 de las 30 fechas posibles

        var problema = await Assert.ThrowsAsync<ProblemaGeneracionException>(
            () => Sustituir(revision.Revision.Id, Datos(_otroCoordinador, cantidad: 25, cobertura: 0)));

        Assert.Equal(TipoProblemaGeneracion.SinSolucion, problema.Tipo);
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
    }

    // ------------------------------------------------------------ Consultas

    [Fact]
    public async Task Obtener_ListarYFiltrar_InformanDecisionYSustituto()
    {
        (Horario original, RevisionDetalle pendiente) = await SolicitarRegeneracion();
        Horario aprobado = (await _generador.GenerarAsync(new GenerarHorarioCommand(_programa.Id, Datos(cantidad: 4, cobertura: 0)), CancellationToken.None)).Horario;
        LlevarA(aprobado, EstadoHorario.EnRevision);
        await Revisar(aprobado.Id);

        var todas = await _servicio.ListarAsync(new RevisionFilter(), null, null, CancellationToken.None);
        var pendientes = await _servicio.ListarAsync(new RevisionFilter(PendienteRegeneracion: true), null, null, CancellationToken.None);
        var porHorario = await _servicio.ListarAsync(new RevisionFilter(HorarioId: aprobado.Id), null, null, CancellationToken.None);
        var porDecision = await _servicio.ListarAsync(new RevisionFilter(Decision: DecisionRevision.Aprobado), null, null, CancellationToken.None);
        var otroPrograma = await _servicio.ListarAsync(new RevisionFilter(ProgramaId: Guid.NewGuid()), null, null, CancellationToken.None);

        Assert.Equal(2, todas.TotalItems);
        Assert.Equal(pendiente.Revision.Id, Assert.Single(pendientes.Items).Revision.Id);
        Assert.Equal(aprobado.Id, Assert.Single(porHorario.Items).Revision.HorarioId);
        Assert.Equal(DecisionRevision.Aprobado, Assert.Single(porDecision.Items).Revision.Decision);
        Assert.Empty(otroPrograma.Items);

        await Sustituir(pendiente.Revision.Id, Datos(_otroCoordinador, cantidad: 4, cobertura: 0));
        var sinPendientes = await _servicio.ListarAsync(new RevisionFilter(PendienteRegeneracion: true), null, null, CancellationToken.None);
        Assert.Empty(sinPendientes.Items);
        Assert.Equal(EstadoHorario.Rechazado, original.Estado);
    }

    [Fact]
    public async Task Listar_ElCoordinadorSoloVeRevisionesDeProgramasQueAtiendeConAutorizacionVigente()
    {
        await SolicitarRegeneracion();
        Guid sinAcceso = Guid.NewGuid();
        var fecha = new DateOnly(2026, 10, 12);

        var conAcceso = await _servicio.ListarAsync(new RevisionFilter(CoordinadorConAcceso: _otroCoordinador, VigenteEn: fecha), null, null, CancellationToken.None);
        var sin = await _servicio.ListarAsync(new RevisionFilter(CoordinadorConAcceso: sinAcceso, VigenteEn: fecha), null, null, CancellationToken.None);

        Assert.Single(conAcceso.Items);
        Assert.Empty(sin.Items);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(1, 101)]
    public async Task Listar_ConPaginacionOFiltroInvalidos_LanzaError(int page, int pageSize)
    {
        await Assert.ThrowsAsync<DomainException>(() => _servicio.ListarAsync(new RevisionFilter(), page, pageSize, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(
            () => _servicio.ListarAsync(new RevisionFilter(Decision: (DecisionRevision)9), null, null, CancellationToken.None));
    }

    [Fact]
    public async Task Obtener_InexistenteOIdVacio_LanzaError()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => _servicio.ObtenerAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => _servicio.ObtenerAsync(Guid.Empty, CancellationToken.None));
    }
}
