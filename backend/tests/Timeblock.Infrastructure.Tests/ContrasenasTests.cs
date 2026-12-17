using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Timeblock.Application.Cuentas;
using Timeblock.Infrastructure.Seguridad;

namespace Timeblock.Infrastructure.Tests;

public sealed class ContrasenasTests
{
    private readonly Contrasenas contrasenas = new();

    [Fact]
    public void GenerarHash_YVerificar_AceptaLaContrasenaOriginal()
    {
        const string original = "clave de prueba";

        string hash = contrasenas.GenerarHash(original);

        Assert.NotEqual(original, hash);
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, contrasenas.Verificar(hash, original));
        Assert.Equal(ResultadoVerificacionContrasena.Incorrecta, contrasenas.Verificar(hash, "otra clave"));
    }

    [Fact]
    public void GenerarHash_LaMismaContrasenaProduceHashesDiferentes()
    {
        const string original = "clave de prueba";

        string primero = contrasenas.GenerarHash(original);
        string segundo = contrasenas.GenerarHash(original);

        Assert.NotEqual(primero, segundo);
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, contrasenas.Verificar(primero, original));
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, contrasenas.Verificar(segundo, original));
    }

    [Fact]
    public void Verificar_ConservaLosEspaciosDeLaContrasena()
    {
        string hash = contrasenas.GenerarHash(" clave ");

        Assert.Equal(ResultadoVerificacionContrasena.Correcta, contrasenas.Verificar(hash, " clave "));
        Assert.Equal(ResultadoVerificacionContrasena.Incorrecta, contrasenas.Verificar(hash, "clave"));
    }

    [Theory]
    [InlineData(null, "clave")]
    [InlineData("", "clave")]
    [InlineData("hash-invalido", "clave")]
    [InlineData("AA==", "clave")]
    [InlineData("hash", null)]
    [InlineData("hash", "")]
    public void Verificar_DatosInvalidos_NoAutentica(string? hash, string? contrasena)
    {
        Assert.Equal(ResultadoVerificacionContrasena.Incorrecta, contrasenas.Verificar(hash, contrasena));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void GenerarHash_ContrasenaAusente_RechazaLaOperacion(string? contrasena)
    {
        Assert.ThrowsAny<ArgumentException>(() => contrasenas.GenerarHash(contrasena!));
    }

    [Fact]
    public void Verificar_HashAnteriorValido_IndicaQueDebeActualizarse()
    {
        var anterior = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions
        {
            CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
            IterationCount = 1_000
        }));
        string hashAnterior = anterior.HashPassword(new object(), "clave de prueba");

        Assert.Equal(
            ResultadoVerificacionContrasena.CorrectaRequiereActualizacion,
            contrasenas.Verificar(hashAnterior, "clave de prueba"));
        Assert.Equal(
            ResultadoVerificacionContrasena.Incorrecta,
            contrasenas.Verificar(hashAnterior, "clave incorrecta"));
    }
}
