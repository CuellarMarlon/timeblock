using Timeblock.Domain.Common;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Domain.Tests.Solicitudes;

public sealed class SolicitudCambioTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private static SolicitudCambio Crear(string? motivo = "Choque con el trabajo", Guid? apoyo = null) =>
        SolicitudCambio.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Ahora, motivo, apoyo);

    [Fact]
    public void Crear_QuedaPendienteSinResolucionYConFechaEnUtc()
    {
        var local = new DateTimeOffset(2026, 11, 2, 5, 30, 0, TimeSpan.FromHours(-4)).AddTicks(1234567);
        Guid apoyo = Guid.NewGuid();

        SolicitudCambio solicitud = SolicitudCambio.Crear(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), local, "  Choque con el trabajo  ", apoyo);

        Assert.Equal(EstadoSolicitud.Pendiente, solicitud.Estado);
        Assert.True(solicitud.EstaActiva);
        Assert.Equal("Choque con el trabajo", solicitud.Motivo);
        Assert.Equal(apoyo, solicitud.CoordinadorApoyoId);
        Assert.Equal(TimeSpan.Zero, solicitud.FechaSolicitud.Offset);
        Assert.Equal(Ahora.AddTicks(1234560), solicitud.FechaSolicitud);
        Assert.Null(solicitud.FechaResolucion);
        Assert.Null(solicitud.Resultado);
        Assert.Null(solicitud.HorarioNuevoId);
        Assert.Null(solicitud.CoordinadorResolutorId);
    }

    [Fact]
    public void Crear_SinApoyo_LoDejaParaDespues()
    {
        Assert.Null(Crear().CoordinadorApoyoId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_SinMotivo_EsValidacion(string? motivo)
    {
        DomainException error = Assert.Throws<DomainException>(() => Crear(motivo));

        Assert.Equal(TipoErrorDominio.Validacion, error.Tipo);
    }

    [Fact]
    public void Crear_ConMotivoDemasiadoLargo_EsValidacion()
    {
        Assert.Throws<DomainException>(() => Crear(new string('a', SolicitudCambio.LongitudMaximaMotivo + 1)));
        Assert.Equal(
            SolicitudCambio.LongitudMaximaMotivo,
            Crear(new string('a', SolicitudCambio.LongitudMaximaMotivo)).Motivo.Length);
    }

    [Fact]
    public void Crear_ConIdentificadoresVacios_EsValidacion()
    {
        Assert.Throws<DomainException>(() =>
            SolicitudCambio.Crear(Guid.Empty, Guid.NewGuid(), Guid.NewGuid(), Ahora, "m", null));
        Assert.Throws<DomainException>(() =>
            SolicitudCambio.Crear(Guid.NewGuid(), Guid.Empty, Guid.NewGuid(), Ahora, "m", null));
        Assert.Throws<DomainException>(() =>
            SolicitudCambio.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty, Ahora, "m", null));
        Assert.Throws<DomainException>(() =>
            SolicitudCambio.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Ahora, "m", Guid.Empty));
    }

    [Fact]
    public void CambiarApoyo_EnSolicitudActiva_AnadeOCambiaElCoordinador()
    {
        SolicitudCambio solicitud = Crear();
        Guid primero = Guid.NewGuid();
        Guid segundo = Guid.NewGuid();

        solicitud.CambiarApoyo(primero);
        Assert.Equal(primero, solicitud.CoordinadorApoyoId);

        solicitud.CambiarApoyo(segundo);
        Assert.Equal(segundo, solicitud.CoordinadorApoyoId);
    }

    [Fact]
    public void CambiarApoyo_ConIdentificadorVacio_EsValidacion()
    {
        Assert.Throws<DomainException>(() => Crear().CambiarApoyo(Guid.Empty));
    }

    [Theory]
    [InlineData(EstadoSolicitud.Pendiente, true)]
    [InlineData(EstadoSolicitud.EnRevision, true)]
    [InlineData(EstadoSolicitud.Aprobada, false)]
    [InlineData(EstadoSolicitud.Rechazada, false)]
    [InlineData(EstadoSolicitud.Cancelada, false)]
    public void EsActivo_SoloPendienteYEnRevision(EstadoSolicitud estado, bool activo)
    {
        Assert.Equal(activo, SolicitudCambio.EsActivo(estado));
    }

    // ------------------------------------------------------------- Gestión

    [Fact]
    public void PonerEnRevision_DesdePendiente_PasaAEnRevisionSinDatosDeResolucion()
    {
        SolicitudCambio solicitud = Crear();

        solicitud.PonerEnRevision();

        Assert.Equal(EstadoSolicitud.EnRevision, solicitud.Estado);
        Assert.True(solicitud.EstaActiva);
        Assert.Null(solicitud.FechaResolucion);
    }

    [Fact]
    public void PonerEnRevision_DosVeces_EsConflicto()
    {
        SolicitudCambio solicitud = Crear();
        solicitud.PonerEnRevision();

        var error = Assert.Throws<DomainException>(solicitud.PonerEnRevision);

        Assert.Equal(TipoErrorDominio.Conflicto, error.Tipo);
    }

    [Fact]
    public void Aprobar_RegistraResolutorFechaResultadoYHorarioNuevo()
    {
        SolicitudCambio solicitud = Crear();
        solicitud.PonerEnRevision();
        Guid coordinador = Guid.NewGuid();
        Guid nuevo = Guid.NewGuid();

        solicitud.Aprobar(coordinador, nuevo, Ahora.AddHours(2).AddTicks(7), "  Cambio al grupo de la tarde  ");

        Assert.Equal(EstadoSolicitud.Aprobada, solicitud.Estado);
        Assert.False(solicitud.EstaActiva);
        Assert.Equal(coordinador, solicitud.CoordinadorResolutorId);
        Assert.Equal(nuevo, solicitud.HorarioNuevoId);
        Assert.Equal(Ahora.AddHours(2), solicitud.FechaResolucion);
        Assert.Equal("Cambio al grupo de la tarde", solicitud.Resultado);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Aprobar_SinResultado_GuardaElTextoPorDefecto(string? resultado)
    {
        SolicitudCambio solicitud = Crear();

        solicitud.Aprobar(Guid.NewGuid(), Guid.NewGuid(), Ahora, resultado);

        Assert.Equal(SolicitudCambio.ResultadoAprobadaPorDefecto, solicitud.Resultado);
    }

    [Fact]
    public void Aprobar_AlMismoHorarioOriginal_EsValidacion()
    {
        SolicitudCambio solicitud = Crear();

        var error = Assert.Throws<DomainException>(
            () => solicitud.Aprobar(Guid.NewGuid(), solicitud.HorarioOriginalId, Ahora, null));

        Assert.Equal(TipoErrorDominio.Validacion, error.Tipo);
        Assert.True(solicitud.EstaActiva);
    }

    [Fact]
    public void Rechazar_ExigeResultadoYLoRegistraConElResolutor()
    {
        SolicitudCambio solicitud = Crear();
        Guid coordinador = Guid.NewGuid();

        Assert.Throws<DomainException>(() => solicitud.Rechazar(coordinador, Ahora, " "));
        Assert.True(solicitud.EstaActiva);

        solicitud.Rechazar(coordinador, Ahora, "No hay plazas en otro grupo");

        Assert.Equal(EstadoSolicitud.Rechazada, solicitud.Estado);
        Assert.Equal(coordinador, solicitud.CoordinadorResolutorId);
        Assert.Equal("No hay plazas en otro grupo", solicitud.Resultado);
        Assert.Null(solicitud.HorarioNuevoId);
    }

    [Fact]
    public void Rechazar_ConResultadoDemasiadoLargo_EsValidacion()
    {
        SolicitudCambio solicitud = Crear();

        Assert.Throws<DomainException>(() => solicitud.Rechazar(
            Guid.NewGuid(), Ahora, new string('x', SolicitudCambio.LongitudMaximaResultado + 1)));
        Assert.True(solicitud.EstaActiva);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData(" Ya no lo necesito ", "Ya no lo necesito")]
    public void Cancelar_PorElEstudiante_ElMotivoEsOpcionalYNoHayResolutor(string? motivo, string? esperado)
    {
        SolicitudCambio solicitud = Crear();

        solicitud.Cancelar(null, Ahora, motivo);

        Assert.Equal(EstadoSolicitud.Cancelada, solicitud.Estado);
        Assert.Equal(Ahora, solicitud.FechaResolucion);
        Assert.Equal(esperado, solicitud.Resultado);
        Assert.Null(solicitud.CoordinadorResolutorId);
        Assert.Null(solicitud.HorarioNuevoId);
    }

    [Fact]
    public void Cancelar_PorUnCoordinador_ExigeMotivoYLoRegistraComoResolutor()
    {
        SolicitudCambio solicitud = Crear();
        Guid coordinador = Guid.NewGuid();

        Assert.Throws<DomainException>(() => solicitud.Cancelar(coordinador, Ahora, null));
        Assert.True(solicitud.EstaActiva);

        solicitud.Cancelar(coordinador, Ahora, "El estudiante pidió la baja del grupo");

        Assert.Equal(EstadoSolicitud.Cancelada, solicitud.Estado);
        Assert.Equal(coordinador, solicitud.CoordinadorResolutorId);
        Assert.Equal("El estudiante pidió la baja del grupo", solicitud.Resultado);
    }

    [Fact]
    public void Concluida_NoPuedeResolverseCancelarseNiCambiarElApoyo()
    {
        SolicitudCambio solicitud = Crear();
        solicitud.Cancelar(null, Ahora, null);

        Assert.Equal(TipoErrorDominio.Conflicto, Assert.Throws<DomainException>(
            () => solicitud.Aprobar(Guid.NewGuid(), Guid.NewGuid(), Ahora, null)).Tipo);
        Assert.Equal(TipoErrorDominio.Conflicto, Assert.Throws<DomainException>(
            () => solicitud.Rechazar(Guid.NewGuid(), Ahora, "r")).Tipo);
        Assert.Equal(TipoErrorDominio.Conflicto, Assert.Throws<DomainException>(
            () => solicitud.Cancelar(null, Ahora, null)).Tipo);
        Assert.Equal(TipoErrorDominio.Conflicto, Assert.Throws<DomainException>(
            solicitud.PonerEnRevision).Tipo);
        Assert.Equal(TipoErrorDominio.Conflicto, Assert.Throws<DomainException>(
            () => solicitud.CambiarApoyo(Guid.NewGuid())).Tipo);
        Assert.Equal(EstadoSolicitud.Cancelada, solicitud.Estado);
    }

    [Fact]
    public void Resolver_ConFechaAnteriorALaSolicitud_EsValidacion()
    {
        SolicitudCambio solicitud = Crear();

        Assert.Throws<DomainException>(() => solicitud.Rechazar(Guid.NewGuid(), Ahora.AddSeconds(-1), "r"));
        Assert.True(solicitud.EstaActiva);
    }
}
