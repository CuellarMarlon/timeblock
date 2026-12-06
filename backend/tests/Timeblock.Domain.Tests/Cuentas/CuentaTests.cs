using Timeblock.Domain.Common;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Domain.Tests.Cuentas;

public class CuentaTests
{
    [Fact]
    public void CrearParaPersona_VinculaPersonaYNoEsAdministradora()
    {
        Guid personaId = Guid.NewGuid();

        Cuenta cuenta = Cuenta.CrearParaPersona(Guid.NewGuid(), " ana ", "hash", personaId);

        Assert.Equal(personaId, cuenta.PersonaId);
        Assert.Equal("ana", cuenta.Usuario);
        Assert.True(cuenta.Activa);
        Assert.False(cuenta.EsAdministradora);
        Assert.NotEqual(Guid.Empty, cuenta.VersionSeguridad);
    }

    [Fact]
    public void CrearAdministradora_NoTienePersonaAcademica()
    {
        Cuenta cuenta = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash");

        Assert.True(cuenta.EsAdministradora);
        Assert.Null(cuenta.PersonaId);
    }

    [Fact]
    public void CrearParaPersona_ConPersonaVacia_RechazaLaCuenta()
    {
        Assert.Throws<DomainException>(() =>
            Cuenta.CrearParaPersona(Guid.NewGuid(), "ana", "hash", Guid.Empty));
    }

    [Fact]
    public void CambiarContrasena_ActualizaHashEInvalidaVersionAnterior()
    {
        Cuenta cuenta = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash-anterior");
        Guid versionAnterior = cuenta.VersionSeguridad;

        cuenta.CambiarHashContrasena("hash-nuevo");

        Assert.Equal("hash-nuevo", cuenta.HashContrasena);
        Assert.NotEqual(versionAnterior, cuenta.VersionSeguridad);
    }

    [Fact]
    public void CambiarContrasena_ConHashVacio_ConservaDatos()
    {
        Cuenta cuenta = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash-anterior");
        Guid versionAnterior = cuenta.VersionSeguridad;

        Assert.Throws<DomainException>(() => cuenta.CambiarHashContrasena(" "));
        Assert.Equal("hash-anterior", cuenta.HashContrasena);
        Assert.Equal(versionAnterior, cuenta.VersionSeguridad);
    }

    [Fact]
    public void DesactivarYReactivar_InvalidaVersionesDeSesion()
    {
        Cuenta cuenta = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash");
        Guid versionInicial = cuenta.VersionSeguridad;

        cuenta.CambiarEstado(false);
        Guid versionDesactivada = cuenta.VersionSeguridad;

        Assert.False(cuenta.Activa);
        Assert.NotEqual(versionInicial, versionDesactivada);

        cuenta.CambiarEstado(true);

        Assert.True(cuenta.Activa);
        Assert.NotEqual(versionDesactivada, cuenta.VersionSeguridad);
    }

    [Fact]
    public void CambiarEstado_SinCambio_NoInvalidaLaSesion()
    {
        Cuenta cuenta = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash");
        Guid versionAnterior = cuenta.VersionSeguridad;

        cuenta.CambiarEstado(true);

        Assert.Equal(versionAnterior, cuenta.VersionSeguridad);
    }
}
