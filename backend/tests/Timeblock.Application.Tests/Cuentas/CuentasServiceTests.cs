using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Cuentas;

public sealed class CuentasServiceTests
{
    [Fact]
    public async Task CrearParaPersona_UsaHashYDevuelveSoloDatosDeCuenta()
    {
        Persona persona = Persona.Crear("Ana", new PerfilJefeDepartamento());
        var cuentas = new FakeCuentas();
        var hasher = new FakeContrasenas();
        var service = new CuentasService(cuentas, new FakePersonas(persona), hasher);

        CuentaCreada resultado = await service.CrearParaPersonaAsync(
            persona.Id, " ana ", " clave ", CancellationToken.None);

        Cuenta guardada = Assert.Single(cuentas.Guardadas);
        Assert.Equal(persona.Id, resultado.PersonaId);
        Assert.Equal("ana", resultado.Usuario);
        Assert.Equal(guardada.Id, resultado.Id);
        Assert.True(resultado.Activa);
        Assert.Equal("hash-generado", guardada.HashContrasena);
        Assert.Equal(" clave ", hasher.ContrasenaRecibida);
    }

    [Fact]
    public async Task CrearParaPersona_PersonaInexistente_NoGeneraHashNiGuarda()
    {
        var cuentas = new FakeCuentas();
        var hasher = new FakeContrasenas();
        var service = new CuentasService(cuentas, new FakePersonas(), hasher);

        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            service.CrearParaPersonaAsync(Guid.NewGuid(), "ana", "clave", CancellationToken.None));

        Assert.Null(hasher.ContrasenaRecibida);
        Assert.Empty(cuentas.Guardadas);
    }

    [Fact]
    public async Task CrearParaPersona_PersonaInactiva_NoGeneraHashNiGuarda()
    {
        Persona persona = Persona.Crear("Ana", new PerfilJefeDepartamento());
        persona.CambiarEstado(false);
        var cuentas = new FakeCuentas();
        var hasher = new FakeContrasenas();
        var service = new CuentasService(cuentas, new FakePersonas(persona), hasher);

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            service.CrearParaPersonaAsync(persona.Id, "ana", "clave", CancellationToken.None));

        Assert.Null(hasher.ContrasenaRecibida);
        Assert.Empty(cuentas.Guardadas);
    }

    [Fact]
    public async Task CrearParaPersona_UsuarioYaExistente_NoGuardaOtraCuenta()
    {
        Persona persona = Persona.Crear("Ana", new PerfilJefeDepartamento());
        var cuentas = new FakeCuentas();
        cuentas.Guardadas.Add(Cuenta.CrearParaPersona(Guid.NewGuid(), "ana", "hash", Guid.NewGuid()));
        var hasher = new FakeContrasenas();
        var service = new CuentasService(cuentas, new FakePersonas(persona), hasher);

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            service.CrearParaPersonaAsync(persona.Id, " ana ", "clave", CancellationToken.None));

        Assert.Single(cuentas.Guardadas);
        Assert.Null(hasher.ContrasenaRecibida);
    }

    [Fact]
    public async Task CrearParaPersona_PersonaConCuenta_NoGuardaOtraCuenta()
    {
        Persona persona = Persona.Crear("Ana", new PerfilJefeDepartamento());
        var cuentas = new FakeCuentas();
        cuentas.Guardadas.Add(Cuenta.CrearParaPersona(Guid.NewGuid(), "ana", "hash", persona.Id));
        var hasher = new FakeContrasenas();
        var service = new CuentasService(cuentas, new FakePersonas(persona), hasher);

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            service.CrearParaPersonaAsync(persona.Id, "otro", "clave", CancellationToken.None));

        Assert.Single(cuentas.Guardadas);
        Assert.Null(hasher.ContrasenaRecibida);
    }

    [Theory]
    [InlineData("", "clave")]
    [InlineData("   ", "clave")]
    [InlineData("ana", "")]
    [InlineData(null, "clave")]
    [InlineData("ana", null)]
    public async Task CrearParaPersona_DatosInvalidos_NoGeneraHashNiGuarda(string? usuario, string? clave)
    {
        var cuentas = new FakeCuentas();
        var hasher = new FakeContrasenas();
        var service = new CuentasService(cuentas, new FakePersonas(), hasher);

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            service.CrearParaPersonaAsync(Guid.NewGuid(), usuario, clave, CancellationToken.None));

        Assert.Null(hasher.ContrasenaRecibida);
        Assert.Empty(cuentas.Guardadas);
    }

    [Fact]
    public async Task CrearParaPersona_IdVacio_RechazaSolicitud()
    {
        var service = new CuentasService(new FakeCuentas(), new FakePersonas(), new FakeContrasenas());

        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            service.CrearParaPersonaAsync(Guid.Empty, "ana", "clave", CancellationToken.None));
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
            Guardadas.Add(cuenta);
            return Task.CompletedTask;
        }

        public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePersonas(params Persona[] personas) : IPersonaRepository
    {
        public Task<Persona?> ObtenerAsync(Guid id, CancellationToken ct) =>
            Task.FromResult(personas.SingleOrDefault(persona => persona.Id == id));

        public Task<bool> ExisteCoordinadorAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExisteProgramaAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task AgregarAsync(Persona persona, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<Persona>> ListarAsync(PersonaFilter filter, CancellationToken ct) => throw new NotSupportedException();
        public Task GuardarCambiosAsync(Persona persona, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> EliminarAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<AutorizacionCoordinador>> ListarAutorizacionesAsync(Guid id, AutorizacionFilter filter, CancellationToken ct) => throw new NotSupportedException();
        public Task AgregarAutorizacionAsync(AutorizacionCoordinador autorizacion, CancellationToken ct) => throw new NotSupportedException();
        public Task<AutorizacionCoordinador?> ObtenerAutorizacionAsync(Guid id, Guid programaId, DateOnly fechaInicio, CancellationToken ct) => throw new NotSupportedException();
        public Task GuardarAutorizacionAsync(AutorizacionCoordinador autorizacion, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> EliminarAutorizacionAsync(Guid id, Guid programaId, DateOnly fechaInicio, CancellationToken ct) => throw new NotSupportedException();
    }
}
