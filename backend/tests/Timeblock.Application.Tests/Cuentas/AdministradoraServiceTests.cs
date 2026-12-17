using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Application.Tests.Cuentas;

public sealed class AdministradoraServiceTests
{
    [Fact]
    public async Task Inicializar_SinAdministradora_GuardaHashYCuentaIndependiente()
    {
        var cuentas = new FakeCuentas();
        var hasher = new FakeContrasenas();
        var servicio = new AdministradoraService(cuentas, hasher);

        bool creada = await servicio.InicializarAsync(" admin ", " clave ", CancellationToken.None);

        Cuenta cuenta = Assert.Single(cuentas.Guardadas);
        Assert.True(creada);
        Assert.True(cuenta.EsAdministradora);
        Assert.Null(cuenta.PersonaId);
        Assert.Equal("admin", cuenta.Usuario);
        Assert.Equal("hash-generado", cuenta.HashContrasena);
        Assert.Equal(" clave ", hasher.ContrasenaRecibida);
    }

    [Fact]
    public async Task Inicializar_SiYaExiste_NoCambiaSuContrasenaNiEstado()
    {
        var cuentas = new FakeCuentas();
        Cuenta existente = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash-anterior");
        existente.CambiarEstado(false);
        Guid version = existente.VersionSeguridad;
        cuentas.Guardadas.Add(existente);
        var hasher = new FakeContrasenas();
        var servicio = new AdministradoraService(cuentas, hasher);

        bool creada = await servicio.InicializarAsync("otro", "otra-clave", CancellationToken.None);

        Assert.False(creada);
        Assert.Equal("admin", existente.Usuario);
        Assert.Equal("hash-anterior", existente.HashContrasena);
        Assert.Equal(version, existente.VersionSeguridad);
        Assert.False(existente.Activa);
        Assert.Null(hasher.ContrasenaRecibida);
        Assert.Single(cuentas.Guardadas);
    }

    [Theory]
    [InlineData(null, "clave")]
    [InlineData(" ", "clave")]
    [InlineData("admin", null)]
    [InlineData("admin", "")]
    public async Task Inicializar_SinCredenciales_RechazaSinGuardar(string? usuario, string? clave)
    {
        var cuentas = new FakeCuentas();
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            servicio.InicializarAsync(usuario, clave, CancellationToken.None));

        Assert.Empty(cuentas.Guardadas);
    }

    [Fact]
    public async Task Inicializar_UsuarioDeCuentaAcademicaEnUso_RechazaSinCambios()
    {
        var cuentas = new FakeCuentas();
        cuentas.Guardadas.Add(Cuenta.CrearParaPersona(Guid.NewGuid(), "admin", "hash", Guid.NewGuid()));
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            servicio.InicializarAsync("admin", "clave", CancellationToken.None));

        Assert.Single(cuentas.Guardadas);
    }

    [Fact]
    public async Task Inicializar_SiOtraOperacionLaCrea_NoSobrescribeLaCuenta()
    {
        var cuentas = new FakeCuentas { SimularInicializacionConcurrente = true };
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());

        bool creada = await servicio.InicializarAsync("admin", "clave", CancellationToken.None);

        Assert.False(creada);
        Assert.Equal("hash-de-otra-operacion", Assert.Single(cuentas.Guardadas).HashContrasena);
    }

    [Fact]
    public async Task Recuperar_CambiaHashReactivaEInvalidaVersionAnterior()
    {
        var cuentas = new FakeCuentas();
        Cuenta existente = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash-anterior");
        existente.CambiarEstado(false);
        Guid version = existente.VersionSeguridad;
        cuentas.Guardadas.Add(existente);
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());

        await servicio.RecuperarAccesoAsync("nueva", CancellationToken.None);

        Assert.Equal("hash-generado", existente.HashContrasena);
        Assert.True(existente.Activa);
        Assert.NotEqual(version, existente.VersionSeguridad);
        Assert.True(cuentas.SeGuardaronCambios);
    }

    [Fact]
    public async Task Recuperar_SinAdministradora_NoCreaUnaNueva()
    {
        var cuentas = new FakeCuentas();
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            servicio.RecuperarAccesoAsync("clave", CancellationToken.None));

        Assert.Empty(cuentas.Guardadas);
    }

    [Fact]
    public async Task Recuperar_SinContrasena_NoModificaLaCuenta()
    {
        var cuentas = new FakeCuentas();
        Cuenta existente = Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", "hash-anterior");
        Guid version = existente.VersionSeguridad;
        cuentas.Guardadas.Add(existente);
        var servicio = new AdministradoraService(cuentas, new FakeContrasenas());

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            servicio.RecuperarAccesoAsync("", CancellationToken.None));

        Assert.Equal("hash-anterior", existente.HashContrasena);
        Assert.Equal(version, existente.VersionSeguridad);
        Assert.False(cuentas.SeGuardaronCambios);
    }

    private sealed class FakeContrasenas : IContrasenas
    {
        public string? ContrasenaRecibida { get; private set; }

        public string GenerarHash(string contrasena)
        {
            ContrasenaRecibida = contrasena;
            return "hash-generado";
        }

        public ResultadoVerificacionContrasena Verificar(string? hash, string? contrasena) =>
            throw new NotSupportedException();
    }

    private sealed class FakeCuentas : ICuentaRepository
    {
        public List<Cuenta> Guardadas { get; } = [];
        public bool SimularInicializacionConcurrente { get; init; }
        public bool SeGuardaronCambios { get; private set; }

        public Task<Cuenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(cuenta => cuenta.Id == id));

        public Task<Cuenta?> ObtenerPorUsuarioAsync(string usuario, CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(cuenta => cuenta.Usuario == usuario));

        public Task<Cuenta?> ObtenerPorPersonaAsync(Guid personaId, CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(cuenta => cuenta.PersonaId == personaId));

        public Task<Cuenta?> ObtenerAdministradoraAsync(CancellationToken ct) =>
            Task.FromResult(Guardadas.SingleOrDefault(cuenta => cuenta.EsAdministradora));

        public Task AgregarAsync(Cuenta cuenta, CancellationToken ct)
        {
            if (SimularInicializacionConcurrente)
            {
                Guardadas.Add(Cuenta.CrearAdministradora(Guid.NewGuid(), "otra", "hash-de-otra-operacion"));
                throw new ResourceConflictException("La administradora ya existe.");
            }

            Guardadas.Add(cuenta);
            return Task.CompletedTask;
        }

        public Task GuardarCambiosAsync(CancellationToken ct)
        {
            SeGuardaronCambios = true;
            return Task.CompletedTask;
        }
    }
}
