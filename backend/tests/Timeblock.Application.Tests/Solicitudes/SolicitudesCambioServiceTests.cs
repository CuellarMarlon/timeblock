using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Application.Tests.Horarios;
using Timeblock.Domain.Common;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Tests.Solicitudes;

public sealed class SolicitudesCambioServiceTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private readonly FakeSolicitudCambioRepository _repositorio = new();
    private readonly Guid _programa = Guid.NewGuid();
    private readonly Guid _asignado;
    private readonly Guid _apoyo;
    private readonly Guid _estudiante;
    private readonly HorarioSolicitable _horario;

    public SolicitudesCambioServiceTests()
    {
        _asignado = _repositorio.AgregarCoordinador("Asignado", _programa);
        _apoyo = _repositorio.AgregarCoordinador("Apoyo", _programa);
        _estudiante = _repositorio.AgregarEstudiante(_asignado);
        _horario = _repositorio.AgregarHorario(_programa);
        _repositorio.Asignar(_estudiante, _horario.Id, Ahora.AddDays(-10));
    }

    private SolicitudesCambioService Servicio(DateTimeOffset? ahora = null) =>
        new(_repositorio, new RelojFijo(ahora ?? Ahora));

    private Task<SolicitudCambioDetalle> Crear(
        Guid? horarioId = null,
        string? motivo = "Choque con el trabajo",
        Guid? apoyo = null,
        Guid? estudiante = null,
        DateTimeOffset? ahora = null) =>
        Servicio(ahora).CrearAsync(
            new CrearSolicitudCambioCommand(estudiante ?? _estudiante, horarioId ?? _horario.Id, motivo, apoyo),
            CancellationToken.None);

    // ---------------------------------------------------------------- Crear

    [Fact]
    public async Task Crear_ConAsignacionVigente_GuardaUnaSolicitudPendienteConFechaDelServidor()
    {
        SolicitudCambioDetalle detalle = await Crear(apoyo: _apoyo);

        SolicitudCambio solicitud = Assert.Single(_repositorio.Solicitudes);
        Assert.Same(solicitud, detalle.Solicitud);
        Assert.Equal(_estudiante, solicitud.EstudianteId);
        Assert.Equal(_horario.Id, solicitud.HorarioOriginalId);
        Assert.Equal(Ahora, solicitud.FechaSolicitud);
        Assert.Equal(EstadoSolicitud.Pendiente, solicitud.Estado);
        Assert.Equal("Choque con el trabajo", solicitud.Motivo);
        Assert.Equal(_apoyo, solicitud.CoordinadorApoyoId);
        Assert.Equal(_programa, detalle.ProgramaId);
        Assert.Equal("2026-2027", detalle.PeriodoAcademico);
        Assert.Equal("Apoyo", detalle.NombreCoordinadorApoyo);
    }

    [Fact]
    public async Task Crear_SinApoyo_EsValida()
    {
        SolicitudCambioDetalle detalle = await Crear();

        Assert.Null(detalle.Solicitud.CoordinadorApoyoId);
        Assert.Null(detalle.NombreCoordinadorApoyo);
    }

    [Fact]
    public async Task Crear_SinAsignacionAlHorario_EsConflictoPorRII06()
    {
        HorarioSolicitable ajeno = _repositorio.AgregarHorario(_programa);

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(ajeno.Id));

        Assert.Equal(SolicitudesCambioService.MensajeSinAsignacion, error.Message);
        Assert.Empty(_repositorio.Solicitudes);
    }

    [Fact]
    public async Task Crear_ConAsignacionCerradaOFutura_EsConflictoPorRII06()
    {
        HorarioSolicitable cerrado = _repositorio.AgregarHorario(_programa, "2025-2026");
        _repositorio.Asignar(_estudiante, cerrado.Id, Ahora.AddDays(-30), Ahora.AddDays(-1));
        HorarioSolicitable futuro = _repositorio.AgregarHorario(_programa, "2027-2028");
        _repositorio.Asignar(_estudiante, futuro.Id, Ahora.AddMinutes(1));

        await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(cerrado.Id));
        await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(futuro.Id));
    }

    [Fact]
    public async Task Crear_ConAsignacionCerradaEnElMismoInstante_EsConflicto()
    {
        HorarioSolicitable horario = _repositorio.AgregarHorario(_programa, "2025-2026");
        _repositorio.Asignar(_estudiante, horario.Id, Ahora.AddDays(-30), Ahora);

        await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(horario.Id));
    }

    [Fact]
    public async Task Crear_ConOtraSolicitudActivaParaElMismoHorario_EsConflicto()
    {
        await Crear();

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(motivo: "Otra vez"));

        Assert.Equal(SolicitudesCambioService.MensajeSolicitudActiva, error.Message);
        Assert.Single(_repositorio.Solicitudes);
    }

    [Theory]
    [InlineData(EstadoSolicitud.Rechazada)]
    [InlineData(EstadoSolicitud.Cancelada)]
    [InlineData(EstadoSolicitud.Aprobada)]
    public async Task Crear_TrasUnaSolicitudConcluida_PermiteOtraSiSigueAsignado(EstadoSolicitud estado)
    {
        SolicitudCambio anterior = (await Crear()).Solicitud;
        FakeSolicitudCambioRepository.FijarEstado(anterior, estado);

        await Crear(motivo: "Segundo intento");

        Assert.Equal(2, _repositorio.Solicitudes.Count);
    }

    [Fact]
    public async Task Crear_EnRevision_CuentaComoActiva()
    {
        SolicitudCambio anterior = (await Crear()).Solicitud;
        FakeSolicitudCambioRepository.FijarEstado(anterior, EstadoSolicitud.EnRevision);

        await Assert.ThrowsAsync<ResourceConflictException>(() => Crear());
    }

    [Fact]
    public async Task Crear_ParaOtroHorario_NoChocaConLaSolicitudActiva()
    {
        HorarioSolicitable otro = _repositorio.AgregarHorario(Guid.NewGuid(), "2026-2027");
        _repositorio.Asignar(_estudiante, otro.Id, Ahora.AddDays(-1));
        await Crear();

        await Crear(otro.Id);

        Assert.Equal(2, _repositorio.Solicitudes.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task Crear_SinMotivo_EsValidacion(string? motivo)
    {
        DomainException error = await Assert.ThrowsAsync<DomainException>(() => Crear(motivo: motivo));

        Assert.Equal(TipoErrorDominio.Validacion, error.Tipo);
    }

    [Fact]
    public async Task Crear_ConIdentificadoresVacios_EsSolicitudInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Crear(Guid.Empty));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Crear(apoyo: Guid.Empty));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Crear(estudiante: Guid.Empty));
    }

    [Fact]
    public async Task Crear_ConEstudianteOHorarioInexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Crear(estudiante: Guid.NewGuid()));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Crear(Guid.NewGuid()));
    }

    [Fact]
    public async Task Crear_ConApoyoInexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => Crear(apoyo: Guid.NewGuid()));
        Assert.Empty(_repositorio.Solicitudes);
    }

    [Fact]
    public async Task Crear_ConElCoordinadorAsignadoComoApoyo_EsConflicto()
    {
        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(apoyo: _asignado));

        Assert.Equal(SolicitudesCambioService.MensajeApoyoAsignado, error.Message);
    }

    [Fact]
    public async Task Crear_ConApoyoQueNoAtiendeElPrograma_EsConflicto()
    {
        Guid ajeno = _repositorio.AgregarCoordinador("Ajeno", Guid.NewGuid());
        Guid futuro = _repositorio.AgregarCoordinador("Futuro", _programa, desde: new DateOnly(2026, 11, 3));

        var error = await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(apoyo: ajeno));
        await Assert.ThrowsAsync<ResourceConflictException>(() => Crear(apoyo: futuro));

        Assert.Equal(SolicitudesCambioService.MensajeApoyoSinPrograma, error.Message);
        Assert.Empty(_repositorio.Solicitudes);
    }

    [Fact]
    public async Task Crear_RechazadaAlGuardar_PropagaElConflicto()
    {
        _repositorio.RechazoAlGuardar = SolicitudesCambioService.MensajeSolicitudActiva;

        await Assert.ThrowsAsync<ResourceConflictException>(() => Crear());
    }

    // ---------------------------------------------------------------- Consultar

    [Fact]
    public async Task Obtener_DelPropioEstudiante_DevuelveElDetalle()
    {
        SolicitudCambio creada = (await Crear()).Solicitud;

        SolicitudCambioDetalle detalle =
            await Servicio().ObtenerAsync(creada.Id, _estudiante, CancellationToken.None);

        Assert.Same(creada, detalle.Solicitud);
    }

    [Fact]
    public async Task Obtener_DeOtroEstudiante_EsAutorizacionDeNegocio()
    {
        SolicitudCambio creada = (await Crear()).Solicitud;

        DomainException error = await Assert.ThrowsAsync<DomainException>(() =>
            Servicio().ObtenerAsync(creada.Id, Guid.NewGuid(), CancellationToken.None));

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);
    }

    [Fact]
    public async Task Obtener_Inexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Servicio().ObtenerAsync(Guid.NewGuid(), _estudiante, CancellationToken.None));
    }

    [Fact]
    public async Task Listar_DevuelveSoloLasPropiasDeMasRecienteAMasAntiguaYFiltra()
    {
        HorarioSolicitable otro = _repositorio.AgregarHorario(Guid.NewGuid());
        _repositorio.Asignar(_estudiante, otro.Id, Ahora.AddDays(-1));
        SolicitudCambio primera = (await Crear()).Solicitud;
        SolicitudCambio segunda = (await Crear(otro.Id, ahora: Ahora.AddHours(1))).Solicitud;
        FakeSolicitudCambioRepository.FijarEstado(primera, EstadoSolicitud.Rechazada);
        Guid ajeno = _repositorio.AgregarEstudiante(_asignado);
        _repositorio.Asignar(ajeno, _horario.Id, Ahora.AddDays(-1));
        await Crear(estudiante: ajeno);

        PagedResult<SolicitudCambioDetalle> todas = await Servicio().ListarPorEstudianteAsync(
            _estudiante, null, null, null, null, CancellationToken.None);
        PagedResult<SolicitudCambioDetalle> rechazadas = await Servicio().ListarPorEstudianteAsync(
            _estudiante, EstadoSolicitud.Rechazada, null, null, null, CancellationToken.None);
        PagedResult<SolicitudCambioDetalle> porHorario = await Servicio().ListarPorEstudianteAsync(
            _estudiante, null, otro.Id, null, null, CancellationToken.None);

        Assert.Equal([segunda.Id, primera.Id], todas.Items.Select(d => d.Solicitud.Id));
        Assert.Equal(2, todas.TotalItems);
        Assert.Equal(primera.Id, Assert.Single(rechazadas.Items).Solicitud.Id);
        Assert.Equal(segunda.Id, Assert.Single(porHorario.Items).Solicitud.Id);
    }

    [Fact]
    public async Task Listar_ConPaginacionInvalida_EsSolicitudInvalida()
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => Servicio().ListarPorEstudianteAsync(
            _estudiante, null, null, 0, null, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => Servicio().ListarPorEstudianteAsync(
            _estudiante, null, Guid.Empty, null, null, CancellationToken.None));
    }

    // ---------------------------------------------------------------- Apoyo

    private Task<SolicitudCambioDetalle> CambiarApoyo(Guid solicitudId, Guid apoyo, Guid? estudiante = null) =>
        Servicio().CambiarApoyoAsync(
            solicitudId, new CambiarApoyoCommand(estudiante ?? _estudiante, apoyo), CancellationToken.None);

    [Fact]
    public async Task CambiarApoyo_AnadeYDespuesCambiaElCoordinador()
    {
        SolicitudCambio solicitud = (await Crear()).Solicitud;
        Guid otroApoyo = _repositorio.AgregarCoordinador("Otro apoyo", _programa);

        SolicitudCambioDetalle conApoyo = await CambiarApoyo(solicitud.Id, _apoyo);
        Assert.Equal(_apoyo, conApoyo.Solicitud.CoordinadorApoyoId);
        Assert.Equal("Apoyo", conApoyo.NombreCoordinadorApoyo);

        SolicitudCambioDetalle cambiado = await CambiarApoyo(solicitud.Id, otroApoyo);
        Assert.Equal(otroApoyo, cambiado.Solicitud.CoordinadorApoyoId);
        Assert.Equal("Otro apoyo", cambiado.NombreCoordinadorApoyo);
    }

    [Fact]
    public async Task CambiarApoyo_EnRevision_EstaPermitido()
    {
        SolicitudCambio solicitud = (await Crear()).Solicitud;
        FakeSolicitudCambioRepository.FijarEstado(solicitud, EstadoSolicitud.EnRevision);

        await CambiarApoyo(solicitud.Id, _apoyo);

        Assert.Equal(_apoyo, solicitud.CoordinadorApoyoId);
    }

    [Theory]
    [InlineData(EstadoSolicitud.Aprobada)]
    [InlineData(EstadoSolicitud.Rechazada)]
    [InlineData(EstadoSolicitud.Cancelada)]
    public async Task CambiarApoyo_EnSolicitudConcluida_EsConflicto(EstadoSolicitud estado)
    {
        SolicitudCambio solicitud = (await Crear()).Solicitud;
        FakeSolicitudCambioRepository.FijarEstado(solicitud, estado);

        await Assert.ThrowsAsync<ResourceConflictException>(() => CambiarApoyo(solicitud.Id, _apoyo));
        Assert.Null(solicitud.CoordinadorApoyoId);
    }

    [Fact]
    public async Task CambiarApoyo_DeOtroEstudiante_EsAutorizacionDeNegocio()
    {
        SolicitudCambio solicitud = (await Crear()).Solicitud;

        DomainException error = await Assert.ThrowsAsync<DomainException>(() =>
            CambiarApoyo(solicitud.Id, _apoyo, Guid.NewGuid()));

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);
        Assert.Null(solicitud.CoordinadorApoyoId);
    }

    [Fact]
    public async Task CambiarApoyo_ConApoyoNoValido_NoModificaLaSolicitud()
    {
        SolicitudCambio solicitud = (await Crear(apoyo: _apoyo)).Solicitud;
        Guid ajeno = _repositorio.AgregarCoordinador("Ajeno", Guid.NewGuid());

        await Assert.ThrowsAsync<ResourceConflictException>(() => CambiarApoyo(solicitud.Id, _asignado));
        await Assert.ThrowsAsync<ResourceConflictException>(() => CambiarApoyo(solicitud.Id, ajeno));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => CambiarApoyo(solicitud.Id, Guid.NewGuid()));
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => CambiarApoyo(Guid.NewGuid(), _apoyo));

        Assert.Equal(_apoyo, solicitud.CoordinadorApoyoId);
    }

    // ---------------------------------------------------------------- Coordinadores de apoyo

    [Fact]
    public async Task ListarCoordinadoresApoyo_DevuelveLosQueAtiendenHoyElProgramaSalvoElAsignado()
    {
        Guid otro = _repositorio.AgregarCoordinador("Beatriz", _programa);
        _repositorio.AgregarCoordinador("Ajeno", Guid.NewGuid());
        _repositorio.AgregarCoordinador("Futuro", _programa, desde: new DateOnly(2026, 11, 3));

        IReadOnlyList<CoordinadorApoyo> coordinadores = await Servicio().ListarCoordinadoresApoyoAsync(
            _horario.Id, _estudiante, CancellationToken.None);

        Assert.Equal([_apoyo, otro], coordinadores.Select(c => c.Id));
    }

    [Fact]
    public async Task ListarCoordinadoresApoyo_SinElHorarioAsignado_EsAutorizacionDeNegocio()
    {
        HorarioSolicitable ajeno = _repositorio.AgregarHorario(_programa);

        DomainException error = await Assert.ThrowsAsync<DomainException>(() =>
            Servicio().ListarCoordinadoresApoyoAsync(ajeno.Id, _estudiante, CancellationToken.None));

        Assert.Equal(TipoErrorDominio.AutorizacionNegocio, error.Tipo);
    }

    [Fact]
    public async Task ListarCoordinadoresApoyo_ConHorarioInexistente_EsNoEncontrado()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            Servicio().ListarCoordinadoresApoyoAsync(Guid.NewGuid(), _estudiante, CancellationToken.None));
    }
}
