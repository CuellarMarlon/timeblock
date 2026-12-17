using Microsoft.Extensions.Configuration;
using Timeblock.Api.Commands;
using Timeblock.Application.Cuentas;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Api.Tests;

public sealed class AdministradoraCommandTests
{
    [Fact]
    public async Task Inicializar_LeeConfiguracionSinMostrarContrasena()
    {
        var cuentas = new FakeCuentas();
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());
        IConfiguration config = Configuracion("admin", "clave-secreta-de-prueba");
        using var salida = new StringWriter();
        using var errores = new StringWriter();

        int resultado = await AdministradoraCommand.EjecutarAsync(
            AdministradoraCommand.Inicializar, servicio, config, salida, errores, CancellationToken.None);

        Assert.Equal(0, resultado);
        Assert.Equal("hash", Assert.Single(cuentas.Guardadas).HashContrasena);
        Assert.DoesNotContain("clave-secreta-de-prueba", salida.ToString());
        Assert.DoesNotContain("clave-secreta-de-prueba", errores.ToString());
        Assert.Empty(errores.ToString());
    }

    [Fact]
    public async Task Inicializar_SinContrasena_DevuelveErrorSinCrearCuenta()
    {
        var cuentas = new FakeCuentas();
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());
        using var salida = new StringWriter();
        using var errores = new StringWriter();

        int resultado = await AdministradoraCommand.EjecutarAsync(
            AdministradoraCommand.Inicializar, servicio, Configuracion("admin", null),
            salida, errores, CancellationToken.None);

        Assert.Equal(1, resultado);
        Assert.Empty(cuentas.Guardadas);
        Assert.Contains("contraseña", errores.ToString());
    }

    [Fact]
    public async Task Recuperar_SinAdministradora_DevuelveError()
    {
        var cuentas = new FakeCuentas();
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());
        using var salida = new StringWriter();
        using var errores = new StringWriter();

        int resultado = await AdministradoraCommand.EjecutarAsync(
            AdministradoraCommand.Recuperar, servicio, Configuracion(null, "clave"),
            salida, errores, CancellationToken.None);

        Assert.Equal(1, resultado);
        Assert.Contains("No existe", errores.ToString());
        Assert.Empty(cuentas.Guardadas);
    }

    private static IConfiguration Configuracion(string? usuario, string? contrasena) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TIMEBLOCK_ADMIN_USUARIO"] = usuario,
            ["TIMEBLOCK_ADMIN_CONTRASENA"] = contrasena
        }).Build();

    private sealed class FakeContrasenas : IContrasenas
    {
        public string GenerarHash(string contrasena) => "hash";
        public ResultadoVerificacionContrasena Verificar(string? hash, string? contrasena) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCuentas : ICuentaRepository
    {
        public List<Cuenta> Guardadas { get; } = [];
        public Task<Cuenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(c => c.Id == id));
        public Task<Cuenta?> ObtenerPorUsuarioAsync(string usuario, CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(c => c.Usuario == usuario));
        public Task<Cuenta?> ObtenerPorPersonaAsync(Guid personaId, CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(c => c.PersonaId == personaId));
        public Task<Cuenta?> ObtenerAdministradoraAsync(CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(c => c.EsAdministradora));
        public Task AgregarAsync(Cuenta cuenta, CancellationToken ct)
        {
            Guardadas.Add(cuenta);
            return Task.CompletedTask;
        }
        public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
