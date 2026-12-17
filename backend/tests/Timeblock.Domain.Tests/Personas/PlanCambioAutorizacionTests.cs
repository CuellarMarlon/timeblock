using Timeblock.Domain.Common;
using Timeblock.Domain.Personas;

namespace Timeblock.Domain.Tests.Personas;

public sealed class PlanCambioAutorizacionTests
{
    private static readonly DateOnly Hoy = new(2026, 11, 30);

    [Fact]
    public void CambiarPermisoVigente_ConservaHoyYCreaNuevaAutorizacionParaManana()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(-10), null, true, true);

        PlanCambioAutorizacion plan = PlanCambioAutorizacion.Calcular(original, Hoy, null, false, true);

        Assert.Equal(Hoy, plan.FechaFinOriginal);
        Assert.True(plan.PuedeGenerarOriginal);
        Assert.True(plan.PuedeValidarOriginal);
        AutorizacionCoordinador nueva = Assert.IsType<AutorizacionCoordinador>(plan.NuevaAutorizacion);
        Assert.Equal(original.CoordinadorId, nueva.CoordinadorId);
        Assert.Equal(original.ProgramaId, nueva.ProgramaId);
        Assert.Equal(Hoy.AddDays(1), nueva.FechaInicio);
        Assert.False(nueva.PuedeGenerar);
        Assert.True(nueva.PuedeValidar);
        Assert.Null(original.FechaFin); // Calcular el plan no modifica los datos todavía.
    }

    [Fact]
    public void CambiarAmbosPermisos_NuevaVigenciaPuedeSeguirAtendiendoPrograma()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy, null, true, true);

        PlanCambioAutorizacion plan = PlanCambioAutorizacion.Calcular(original, Hoy, null, false, false);

        AutorizacionCoordinador nueva = Assert.IsType<AutorizacionCoordinador>(plan.NuevaAutorizacion);
        Assert.True(nueva.EstaVigenteEn(Hoy.AddDays(1)));
        Assert.False(nueva.PermiteGenerarEn(Hoy.AddDays(1)));
        Assert.False(nueva.PermiteValidarEn(Hoy.AddDays(1)));
    }

    [Fact]
    public void CambiarPermisos_RespetaFechaDeFinSolicitada()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(-1), null, true, false);
        DateOnly fin = Hoy.AddDays(20);

        PlanCambioAutorizacion plan = PlanCambioAutorizacion.Calcular(original, Hoy, fin, false, true);

        Assert.Equal(fin, plan.NuevaAutorizacion?.FechaFin);
    }

    [Fact]
    public void MantenerPermisos_PermiteCerrarHoySinCrearOtraAutorizacion()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(-5), null, true, false);

        PlanCambioAutorizacion plan = PlanCambioAutorizacion.Calcular(original, Hoy, Hoy, true, false);

        Assert.Equal(Hoy, plan.FechaFinOriginal);
        Assert.Null(plan.NuevaAutorizacion);
        Assert.True(plan.PuedeGenerarOriginal);
    }

    [Fact]
    public void CorregirAutorizacionFutura_NoDivideUnaVigenciaQueAunNoEmpezo()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(1), null, true, true);

        PlanCambioAutorizacion plan = PlanCambioAutorizacion.Calcular(original, Hoy, null, false, true);

        Assert.Null(plan.NuevaAutorizacion);
        Assert.False(plan.PuedeGenerarOriginal);
        Assert.True(plan.PuedeValidarOriginal);
    }

    [Fact]
    public void CambiarAutorizacionVencida_RechazaModificarElHistorial()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(-10), Hoy.AddDays(-1), true, false);

        DomainException error = Assert.Throws<DomainException>(() =>
            PlanCambioAutorizacion.Calcular(original, Hoy, null, false, false));

        Assert.Equal(TipoErrorDominio.Conflicto, error.Tipo);
    }

    [Fact]
    public void TerminarUnaVigenciaRetroactivamente_SeRechaza()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(-10), null, true, false);

        DomainException error = Assert.Throws<DomainException>(() =>
            PlanCambioAutorizacion.Calcular(original, Hoy, Hoy.AddDays(-1), true, false));

        Assert.Equal(TipoErrorDominio.Conflicto, error.Tipo);
    }

    [Fact]
    public void CambiarPermisosYTerminarHoy_RechazaUnCambioQueNoLlegariaAAplicarse()
    {
        var original = new AutorizacionCoordinador(Guid.NewGuid(), Guid.NewGuid(), Hoy.AddDays(-10), null, true, false);

        DomainException error = Assert.Throws<DomainException>(() =>
            PlanCambioAutorizacion.Calcular(original, Hoy, Hoy, false, true));

        Assert.Equal(TipoErrorDominio.Conflicto, error.Tipo);
    }
}
