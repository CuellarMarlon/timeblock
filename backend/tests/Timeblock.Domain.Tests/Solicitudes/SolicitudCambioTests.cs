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
}
