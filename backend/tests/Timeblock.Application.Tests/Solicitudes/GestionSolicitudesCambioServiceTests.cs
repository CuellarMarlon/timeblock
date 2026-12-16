using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Application.Tests.Horarios;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Tests.Solicitudes;

public sealed class GestionSolicitudesCambioServiceTests
{
    private static readonly DateTimeOffset Alta = new(2026, 10, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Solicitada = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Ahora = new(2026, 11, 3, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeSolicitudCambioRepository _repositorio = new();
    private readonly Guid _programa = Guid.NewGuid();
    private readonly Guid _asignado;
    private readonly Guid _apoyo;
    private readonly Guid _ajeno;
    private readonly Guid _estudiante;
    private readonly HorarioSolicitable _original;
    private readonly HorarioSolicitable _nuevo;
    private readonly SolicitudCambio _solicitud;

    public GestionSolicitudesCambioServiceTests()
    {
        _asignado = _repositorio.AgregarCoordinador("Asignado", _programa);
        _apoyo = _repositorio.AgregarCoordinador("Apoyo", _programa);
        _ajeno = _repositorio.AgregarCoordinador("Ajeno", _programa);
        _estudiante = _repositorio.AgregarEstudiante(_asignado);
        _original = _repositorio.AgregarHorario(_programa);
        _nuevo = _repositorio.AgregarHorario(_programa);
        _repositorio.Asignar(_estudiante, _original.Id, Alta);
        _solicitud = SolicitudCambio.Crear(
            Guid.NewGuid(), _estudiante, _original.Id, Solicitada, "Choque con el trabajo", _apoyo);
        _repositorio.Solicitudes.Add(_solicitud);
    }

    private GestionSolicitudesCambioService Servicio(DateTimeOffset? ahora = null) =>
        new(_repositorio, new RelojFijo(ahora ?? Ahora));

    private Task<SolicitudCambioDetalle> Aprobar(
        Guid? coordinador = null,
        Guid? horarioNuevo = null,
        string? resultado = "Pasa al grupo de la tarde") =>
        Servicio().AprobarAsync(
            _solicitud.Id,
            new AprobarSolicitudCommand(coordinador ?? _asignado, horarioNuevo ?? _nuevo.Id, resultado),
            CancellationToken.None);

    private Task<SolicitudCambioDetalle> Cancelar(
        Guid persona,
        bool comoEstudiante,
        bool comoCoordinador,
        string? motivo = null) =>
        Servicio().CancelarAsync(
            _solicitud.Id,
            new CancelarSolicitudCommand(persona, comoEstudiante, comoCoordinador, motivo),
            CancellationToken.None);

    private static void EsAutorizacionDeNegocio(DomainException error) =>
        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);

    private void SigueActivaSinCambios()
    {
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
        Assert.Null(_solicitud.FechaResolucion);
        AsignacionHorario original = Assert.Single(_repositorio.Asignaciones);
        Assert.True(original.EstaAbierta);
    }

    // ---------------------------------------------------------------- Consultar

    [Fact]
    public async Task Obtener_ElEstudianteDuenoYLosCoordinadoresHabilitados()
    {
        foreach ((Guid persona, bool estudiante, bool coordinador) in new[]
                 {
                     (_estudiante, true, false), (_asignado, false, true), (_apoyo, false, true),
                 })
        {
            SolicitudCambioDetalle detalle = await Servicio().ObtenerAsync(
                _solicitud.Id, persona, estudiante, coordinador, CancellationToken.None);
            Assert.Same(_solicitud, detalle.Solicitud);
        }
    }

    [Fact]
    public async Task Obtener_OtroEstudianteOCoordinadorNoHabilitado_EsAutorizacionDeNegocio()
    {
        foreach ((Guid persona, bool estudiante, bool coordinador) in new[]
                 {
                     (Guid.NewGuid(), true, false), (_ajeno, false, true),
                     // El asignado sin el perfil de coordinador en la sesión no gestiona.
                     (_asignado, true, false),
                 })
        {
            EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() => Servicio().ObtenerAsync(
                _solicitud.Id, persona, estudiante, coordinador, CancellationToken.None)));
        }
    }

    [Fact]
    public async Task Obtener_CoordinadorQueYaNoAtiendeElPrograma_EsAutorizacionDeNegocio()
    {
        _repositorio.Autorizaciones.RemoveAll(autorizacion => autorizacion.CoordinadorId == _apoyo);

        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() => Servicio().ObtenerAsync(
            _solicitud.Id, _apoyo, false, true, CancellationToken.None)));
    }

    [Fact]
    public async Task Obtener_Inexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Servicio().ObtenerAsync(
            Guid.NewGuid(), _estudiante, true, false, CancellationToken.None));
    }

    [Fact]
    public async Task ListarBandeja_IncluyeLasDeSusAsignadosYLasDeApoyoDeProgramasQueAtiende()
    {
        HorarioSolicitable otroPrograma = _repositorio.AgregarHorario(Guid.NewGuid());
        Guid otroEstudiante = _repositorio.AgregarEstudiante(_ajeno);
        var ajena = SolicitudCambio.Crear(
            Guid.NewGuid(), otroEstudiante, _original.Id, Solicitada.AddHours(1), "m", null);
        var deOtroPrograma = SolicitudCambio.Crear(
            Guid.NewGuid(), _estudiante, otroPrograma.Id, Solicitada.AddHours(2), "m", null);
        _repositorio.Solicitudes.AddRange([ajena, deOtroPrograma]);

        PagedResult<SolicitudCambioDetalle> delAsignado = await Servicio().ListarBandejaAsync(
            _asignado, null, null, 1, 10, CancellationToken.None);
        PagedResult<SolicitudCambioDetalle> delApoyo = await Servicio().ListarBandejaAsync(
            _apoyo, null, null, 1, 10, CancellationToken.None);
        PagedResult<SolicitudCambioDetalle> delAjeno = await Servicio().ListarBandejaAsync(
            _ajeno, null, null, 1, 10, CancellationToken.None);

        Assert.Equal(_solicitud.Id, Assert.Single(delAsignado.Items).Solicitud.Id);
        Assert.Equal(_solicitud.Id, Assert.Single(delApoyo.Items).Solicitud.Id);
        Assert.Equal(ajena.Id, Assert.Single(delAjeno.Items).Solicitud.Id);
        Assert.Equal(FakeSolicitudCambioRepository.NombreEstudiante, delAsignado.Items[0].NombreEstudiante);
    }

    [Fact]
    public async Task ListarBandeja_FiltraPorEstado()
    {
        PagedResult<SolicitudCambioDetalle> aprobadas = await Servicio().ListarBandejaAsync(
            _asignado, EstadoSolicitud.Aprobada, null, 1, 10, CancellationToken.None);

        Assert.Empty(aprobadas.Items);
    }

    [Fact]
    public async Task ListarBandeja_ConPaginacionInvalida_EsPeticionInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Servicio().ListarBandejaAsync(
            _asignado, null, null, 0, 10, CancellationToken.None));
    }

    // ---------------------------------------------------------------- Revisión

    [Fact]
    public async Task PonerEnRevision_PorUnCoordinadorHabilitado_LaBloqueaYLaCambia()
    {
        SolicitudCambioDetalle detalle = await Servicio().PonerEnRevisionAsync(
            _solicitud.Id, _apoyo, CancellationToken.None);

        Assert.Equal(EstadoSolicitud.EnRevision, detalle.Solicitud.Estado);
        Assert.Equal(1, _repositorio.Transacciones);
        Assert.Equal(1, _repositorio.Bloqueos);
    }

    [Fact]
    public async Task PonerEnRevision_DosVecesOConcluida_EsConflicto()
    {
        await Servicio().PonerEnRevisionAsync(_solicitud.Id, _asignado, CancellationToken.None);

        var repetida = await Assert.ThrowsAsync<ResourceConflictException>(() =>
            Servicio().PonerEnRevisionAsync(_solicitud.Id, _asignado, CancellationToken.None));
        Assert.Equal("La solicitud ya está en revisión.", repetida.Message);

        FakeSolicitudCambioRepository.FijarEstado(_solicitud, EstadoSolicitud.Rechazada);
        var concluida = await Assert.ThrowsAsync<ResourceConflictException>(() =>
            Servicio().PonerEnRevisionAsync(_solicitud.Id, _asignado, CancellationToken.None));
        Assert.Equal(GestionSolicitudesCambioService.MensajeConcluida, concluida.Message);
    }

    [Fact]
    public async Task PonerEnRevision_PorUnCoordinadorNoHabilitado_EsAutorizacionDeNegocio()
    {
        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() =>
            Servicio().PonerEnRevisionAsync(_solicitud.Id, _ajeno, CancellationToken.None)));
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
    }

    // ---------------------------------------------------------------- Aprobar

    [Fact]
    public async Task Aprobar_CierraLaAsignacionAnteriorYCreaLaNuevaEnElMismoInstante()
    {
        SolicitudCambioDetalle detalle = await Aprobar();

        SolicitudCambio aprobada = detalle.Solicitud;
        Assert.Equal(EstadoSolicitud.Aprobada, aprobada.Estado);
        Assert.Equal(_asignado, aprobada.CoordinadorResolutorId);
        Assert.Equal(_nuevo.Id, aprobada.HorarioNuevoId);
        Assert.Equal(Ahora, aprobada.FechaResolucion);
        Assert.Equal("Pasa al grupo de la tarde", aprobada.Resultado);

        AsignacionHorario anterior = _repositorio.Asignaciones.Single(a => a.HorarioId == _original.Id);
        AsignacionHorario nueva = _repositorio.Asignaciones.Single(a => a.HorarioId == _nuevo.Id);
        Assert.Equal(Ahora, anterior.FechaFinAsignacion);
        Assert.Equal(Ahora, nueva.FechaAsignacion);
        Assert.True(nueva.EstaAbierta);
        Assert.False(anterior.SeSolapaCon(nueva));
        Assert.Equal(1, _repositorio.Transacciones);
    }

    [Fact]
    public async Task Aprobar_PorElApoyoYDesdeRevision_SinResultadoUsaElTextoPorDefecto()
    {
        _solicitud.PonerEnRevision();

        SolicitudCambioDetalle detalle = await Aprobar(_apoyo, resultado: null);

        Assert.Equal(_apoyo, detalle.Solicitud.CoordinadorResolutorId);
        Assert.Equal(SolicitudCambio.ResultadoAprobadaPorDefecto, detalle.Solicitud.Resultado);
    }

    [Fact]
    public async Task Aprobar_PorCoordinadorNoHabilitado_EsAutorizacionDeNegocioSinTocarNada()
    {
        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() => Aprobar(_ajeno)));
        SigueActivaSinCambios();
    }

    [Fact]
    public async Task Aprobar_PorElAsignadoQueYaNoAtiendeElPrograma_EsAutorizacionDeNegocio()
    {
        _repositorio.Autorizaciones.RemoveAll(autorizacion => autorizacion.CoordinadorId == _asignado);

        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() => Aprobar()));
        SigueActivaSinCambios();
    }

    [Fact]
    public async Task Aprobar_ElApoyoAnteriorTrasCambiarlo_NoEstaHabilitado()
    {
        Guid otroApoyo = _repositorio.AgregarCoordinador("Otro apoyo", _programa);
        _solicitud.CambiarApoyo(otroApoyo);

        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() => Aprobar(_apoyo)));
        SigueActivaSinCambios();
    }

    [Theory]
    [InlineData(EstadoSolicitud.Aprobada)]
    [InlineData(EstadoSolicitud.Rechazada)]
    [InlineData(EstadoSolicitud.Cancelada)]
    public async Task Aprobar_SolicitudConcluida_EsConflicto(EstadoSolicitud estado)
    {
        FakeSolicitudCambioRepository.FijarEstado(_solicitud, estado);

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Aprobar());

        Assert.Equal(GestionSolicitudesCambioService.MensajeConcluida, error.Message);
        Assert.True(Assert.Single(_repositorio.Asignaciones).EstaAbierta);
    }

    [Fact]
    public async Task Aprobar_AlMismoHorario_EsPeticionInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Aprobar(horarioNuevo: _original.Id));
        SigueActivaSinCambios();
    }

    [Fact]
    public async Task Aprobar_HorarioNuevoInexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Aprobar(horarioNuevo: Guid.NewGuid()));
        SigueActivaSinCambios();
    }

    [Fact]
    public async Task Aprobar_HorarioDeOtroProgramaOPeriodo_EsConflicto()
    {
        HorarioSolicitable otroPrograma = _repositorio.AgregarHorario(Guid.NewGuid());
        HorarioSolicitable otroPeriodo = _repositorio.AgregarHorario(_programa, "2027-2028");

        foreach (Guid horario in new[] { otroPrograma.Id, otroPeriodo.Id })
        {
            var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Aprobar(horarioNuevo: horario));
            Assert.Equal(GestionSolicitudesCambioService.MensajeOtroProgramaOPeriodo, error.Message);
        }

        SigueActivaSinCambios();
    }

    [Fact]
    public async Task Aprobar_HorarioNoAprobado_EsConflicto()
    {
        HorarioSolicitable validado = _repositorio.AgregarHorario(_programa, estado: EstadoHorario.Validado);

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Aprobar(horarioNuevo: validado.Id));

        Assert.Equal(GestionSolicitudesCambioService.MensajeHorarioNoAprobado, error.Message);
        SigueActivaSinCambios();
    }

    [Fact]
    public async Task Aprobar_SinAsignacionAbiertaAlOriginal_EsConflicto()
    {
        _repositorio.Asignaciones.Single().Cerrar(Solicitada.AddHours(1));

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Aprobar());

        Assert.Equal(GestionSolicitudesCambioService.MensajeSinAsignacionAbierta, error.Message);
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
    }

    [Fact]
    public async Task Aprobar_SiPostgreSqlRechazaLaNuevaAsignacion_PropagaElConflictoSinResolver()
    {
        _repositorio.RechazoAlAsignar =
            "El estudiante ya tiene asignado otro horario del mismo programa y período académico (RII08).";

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Aprobar());

        Assert.Equal(_repositorio.RechazoAlAsignar, error.Message);
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
        Assert.Equal(1, _repositorio.Transacciones);
    }

    [Fact]
    public async Task Aprobar_ConResultadoDemasiadoLargo_EsPeticionInvalidaAntesDeTocarAsignaciones()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            Aprobar(resultado: new string('x', SolicitudCambio.LongitudMaximaResultado + 1)));
        SigueActivaSinCambios();
        Assert.Equal(0, _repositorio.Transacciones);
    }

    [Fact]
    public async Task Aprobar_ConIdentificadoresVacios_EsPeticionInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Aprobar(horarioNuevo: Guid.Empty));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Servicio().AprobarAsync(
            Guid.Empty, new AprobarSolicitudCommand(_asignado, _nuevo.Id, null), CancellationToken.None));
    }

    [Fact]
    public async Task Aprobar_Inexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Servicio().AprobarAsync(
            Guid.NewGuid(), new AprobarSolicitudCommand(_asignado, _nuevo.Id, null), CancellationToken.None));
    }

    // ---------------------------------------------------------------- Rechazar

    [Fact]
    public async Task Rechazar_RegistraResultadoYResolutorSinTocarAsignaciones()
    {
        SolicitudCambioDetalle detalle = await Servicio().RechazarAsync(
            _solicitud.Id, new RechazarSolicitudCommand(_apoyo, " No hay plazas "), CancellationToken.None);

        Assert.Equal(EstadoSolicitud.Rechazada, detalle.Solicitud.Estado);
        Assert.Equal(_apoyo, detalle.Solicitud.CoordinadorResolutorId);
        Assert.Equal("No hay plazas", detalle.Solicitud.Resultado);
        Assert.Equal(Ahora, detalle.Solicitud.FechaResolucion);
        Assert.Null(detalle.Solicitud.HorarioNuevoId);
        Assert.True(Assert.Single(_repositorio.Asignaciones).EstaAbierta);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Rechazar_SinResultado_EsPeticionInvalida(string? resultado)
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Servicio().RechazarAsync(
            _solicitud.Id, new RechazarSolicitudCommand(_asignado, resultado), CancellationToken.None));
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
    }

    [Fact]
    public async Task Rechazar_PorCoordinadorNoHabilitadoOConcluida_EsRechazado()
    {
        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() => Servicio().RechazarAsync(
            _solicitud.Id, new RechazarSolicitudCommand(_ajeno, "No"), CancellationToken.None)));

        FakeSolicitudCambioRepository.FijarEstado(_solicitud, EstadoSolicitud.Cancelada);
        await Assert.ThrowsAsync<ResourceConflictException>(() => Servicio().RechazarAsync(
            _solicitud.Id, new RechazarSolicitudCommand(_asignado, "No"), CancellationToken.None));
    }

    // ---------------------------------------------------------------- Cancelar

    [Theory]
    [InlineData(null, null)]
    [InlineData(" Ya no lo necesito ", "Ya no lo necesito")]
    public async Task Cancelar_PorElEstudiante_ElMotivoEsOpcional(string? motivo, string? esperado)
    {
        _solicitud.PonerEnRevision();

        SolicitudCambioDetalle detalle = await Cancelar(_estudiante, true, false, motivo);

        Assert.Equal(EstadoSolicitud.Cancelada, detalle.Solicitud.Estado);
        Assert.Equal(esperado, detalle.Solicitud.Resultado);
        Assert.Null(detalle.Solicitud.CoordinadorResolutorId);
        Assert.Equal(Ahora, detalle.Solicitud.FechaResolucion);
        Assert.True(Assert.Single(_repositorio.Asignaciones).EstaAbierta);
        Assert.Equal(1, _repositorio.Bloqueos);
    }

    [Fact]
    public async Task Cancelar_PorUnCoordinadorHabilitado_ExigeMotivoYQuedaComoResolutor()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Cancelar(_asignado, false, true));
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);

        SolicitudCambioDetalle detalle = await Cancelar(_asignado, false, true, "Se dio de baja del grupo");

        Assert.Equal(EstadoSolicitud.Cancelada, detalle.Solicitud.Estado);
        Assert.Equal(_asignado, detalle.Solicitud.CoordinadorResolutorId);
        Assert.Equal("Se dio de baja del grupo", detalle.Solicitud.Resultado);
    }

    [Fact]
    public async Task Cancelar_PorOtraPersonaOCoordinadorNoHabilitado_EsAutorizacionDeNegocio()
    {
        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() =>
            Cancelar(Guid.NewGuid(), true, false)));
        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() =>
            Cancelar(_ajeno, false, true, "m")));
        // El dueño sin el perfil de estudiante en la sesión tampoco.
        EsAutorizacionDeNegocio(await Assert.ThrowsAsync<DomainException>(() =>
            Cancelar(_estudiante, false, true, "m")));
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
    }

    [Theory]
    [InlineData(EstadoSolicitud.Aprobada)]
    [InlineData(EstadoSolicitud.Rechazada)]
    [InlineData(EstadoSolicitud.Cancelada)]
    public async Task Cancelar_SolicitudConcluida_EsConflicto(EstadoSolicitud estado)
    {
        FakeSolicitudCambioRepository.FijarEstado(_solicitud, estado);

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Cancelar(_estudiante, true, false));

        Assert.Equal(GestionSolicitudesCambioService.MensajeConcluida, error.Message);
        Assert.Equal(estado, _solicitud.Estado);
    }

    [Fact]
    public async Task Cancelar_ConMotivoDemasiadoLargo_EsPeticionInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Cancelar(
            _estudiante, true, false, new string('x', SolicitudCambio.LongitudMaximaResultado + 1)));
        Assert.Equal(EstadoSolicitud.Pendiente, _solicitud.Estado);
    }
}
