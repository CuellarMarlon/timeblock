using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Personas;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Personas;

public sealed class PersonasServiceTests
{
    [Fact]
    public async Task ActualizarAutorizacion_UsaLaFechaUtcDelReloj()
    {
        var repository = new FakePersonaRepository();
        var instante = new DateTimeOffset(2026, 11, 30, 23, 30, 0, TimeSpan.FromHours(-5));
        var service = new PersonasService(repository, new RelojFijo(instante));

        await service.ActualizarAutorizacionAsync(Guid.NewGuid(), Guid.NewGuid(),
            new DateOnly(2026, 1, 1), null, true, false, CancellationToken.None);

        Assert.Equal(new DateOnly(2026, 12, 1), repository.FechaCambio);
    }

    [Fact]
    public async Task Crear_Coordinador_GuardaUnaPersonaConSuPerfil()
    {
        var repository = new FakePersonaRepository();
        var service = new PersonasService(repository);

        Persona result = await service.CrearAsync(
            new CrearPersonaCommand(" Luis García ", new PerfilCoordinadorCrearCommand("Bases de datos")),
            CancellationToken.None);

        Assert.Equal("Luis García", result.Nombre);
        Assert.IsType<PerfilCoordinador>(result.Perfil);
        Assert.Same(result, Assert.Single(repository.Personas.Values));
    }

    [Fact]
    public async Task Crear_EstudianteConCoordinadorInexistente_LanzaNotFound()
    {
        var service = new PersonasService(new FakePersonaRepository());

        await Assert.ThrowsAsync<ResourceNotFoundException>(() => service.CrearAsync(
            new CrearPersonaCommand("Ana", new PerfilEstudianteCrearCommand(20, "C311", Guid.NewGuid())),
            CancellationToken.None));
    }

    [Fact]
    public async Task Crear_EstudianteConEdadInvalida_LanzaBadRequestAntesDeConsultarCoordinador()
    {
        var repository = new FakePersonaRepository();
        var service = new PersonasService(repository);

        await Assert.ThrowsAsync<InvalidRequestException>(() => service.CrearAsync(
            new CrearPersonaCommand("Ana", new PerfilEstudianteCrearCommand(0, "C311", Guid.NewGuid())),
            CancellationToken.None));
        Assert.Equal(0, repository.CoordinatorChecks);
    }

    [Fact]
    public async Task ActualizarPerfil_NoPermiteCambiarElTipo()
    {
        var repository = new FakePersonaRepository();
        var coordinator = Persona.Crear(Guid.NewGuid(), "Luis", new PerfilCoordinador("Sistemas"));
        repository.Personas.Add(coordinator.Id, coordinator);
        var service = new PersonasService(repository);

        await Assert.ThrowsAsync<InvalidRequestException>(() => service.ActualizarPerfilAsync(
            coordinator.Id, new PerfilJefeDepartamentoCrearCommand(), CancellationToken.None));
    }

    [Fact]
    public async Task CrearAutorizacion_RechazaFechaFinAnteriorAInicio()
    {
        var repository = new FakePersonaRepository();
        Guid coordinatorId = Guid.NewGuid();
        Guid programId = Guid.NewGuid();
        repository.Coordinators.Add(coordinatorId);
        repository.Programs.Add(programId);
        var service = new PersonasService(repository);

        await Assert.ThrowsAsync<InvalidRequestException>(() => service.CrearAutorizacionAsync(
            coordinatorId, programId, new DateOnly(2026, 10, 12), new DateOnly(2026, 10, 11),
            true, false, CancellationToken.None));
    }

    [Fact]
    public async Task Listar_RechazaPaginacionFueraDeRango()
    {
        var service = new PersonasService(new FakePersonaRepository());
        await Assert.ThrowsAsync<InvalidRequestException>(() => service.ListarAsync(
            new PersonaFilter(null, null, 1, 101), CancellationToken.None));
    }

    [Fact]
    public async Task EliminarAutorizacion_EliminaSoloLaClaveYRechazaRepeticion()
    {
        var repository = new FakePersonaRepository();
        var service = new PersonasService(repository);
        Guid coordinador = Guid.NewGuid(), programa = Guid.NewGuid();
        var fecha = new DateOnly(2026, 1, 1);
        repository.Autorizaciones.Add((coordinador, programa, fecha));
        repository.Autorizaciones.Add((coordinador, programa, fecha.AddDays(1)));
        await service.EliminarAutorizacionAsync(coordinador, programa, fecha, CancellationToken.None);
        Assert.DoesNotContain((coordinador, programa, fecha), repository.Autorizaciones);
        Assert.Contains((coordinador, programa, fecha.AddDays(1)), repository.Autorizaciones);
        await Assert.ThrowsAsync<ResourceNotFoundException>(() =>
            service.EliminarAutorizacionAsync(coordinador, programa, fecha, CancellationToken.None));
    }

    [Fact]
    public async Task EliminarAutorizacion_IdVacio_RechazaLaSolicitud()
    {
        var service = new PersonasService(new FakePersonaRepository());
        var fecha = new DateOnly(2026, 1, 1);
        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            service.EliminarAutorizacionAsync(Guid.Empty, Guid.NewGuid(), fecha, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() =>
            service.EliminarAutorizacionAsync(Guid.NewGuid(), Guid.Empty, fecha, CancellationToken.None));
    }

    [Fact]
    public async Task EliminarPersona_ExistenteEliminaYRepetidaDevuelveNotFound()
    {
        var repository = new FakePersonaRepository();
        var persona = Persona.Crear(Guid.NewGuid(), "Jefe", new PerfilJefeDepartamento());
        repository.Personas.Add(persona.Id, persona);
        var service = new PersonasService(repository);
        await service.EliminarAsync(persona.Id, CancellationToken.None);
        Assert.Empty(repository.Personas);
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => service.EliminarAsync(persona.Id, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidRequestException>(() => service.EliminarAsync(Guid.Empty, CancellationToken.None));
    }

    [Fact]
    public async Task CambiarEstado_InactivaYReactivaPersona()
    {
        var repository = new FakePersonaRepository();
        var persona = Persona.Crear(Guid.NewGuid(), "Jefe", new PerfilJefeDepartamento());
        repository.Personas.Add(persona.Id, persona);
        var service = new PersonasService(repository);
        Assert.False((await service.CambiarEstadoAsync(persona.Id, false, CancellationToken.None)).Activo);
        Assert.True((await service.CambiarEstadoAsync(persona.Id, true, CancellationToken.None)).Activo);
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => service.CambiarEstadoAsync(Guid.NewGuid(), false, CancellationToken.None));
    }

    private sealed class FakePersonaRepository : IPersonaRepository
    {
        public Dictionary<Guid, Persona> Personas { get; } = [];
        public HashSet<Guid> Coordinators { get; } = [];
        public HashSet<Guid> Programs { get; } = [];
        public int CoordinatorChecks { get; private set; }
        public HashSet<(Guid, Guid, DateOnly)> Autorizaciones { get; } = [];
        public DateOnly? FechaCambio { get; private set; }

        public Task<bool> ExisteCoordinadorAsync(Guid id, CancellationToken ct)
        {
            CoordinatorChecks++;
            return Task.FromResult(Coordinators.Contains(id));
        }

        public Task<bool> ExisteProgramaAsync(Guid id, CancellationToken ct) => Task.FromResult(Programs.Contains(id));
        public Task AgregarAsync(Persona persona, CancellationToken ct)
        {
            Personas.Add(persona.Id, persona);
            if (persona.Perfil is PerfilCoordinador) Coordinators.Add(persona.Id);
            return Task.CompletedTask;
        }
        public Task<Persona?> ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Personas.GetValueOrDefault(id));
        public Task<PagedResult<Persona>> ListarAsync(PersonaFilter filter, CancellationToken ct) =>
            Task.FromResult(new PagedResult<Persona>(Personas.Values.ToArray(), filter.Page, filter.PageSize, Personas.Count));
        public Task GuardarCambiosAsync(Persona persona, CancellationToken ct) => Task.CompletedTask;
        public Task<bool> EliminarAsync(Guid id, CancellationToken ct) => Task.FromResult(Personas.Remove(id));
        public Task<IReadOnlyList<AutorizacionCoordinador>> ListarAutorizacionesAsync(Guid id, AutorizacionFilter filter, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<AutorizacionCoordinador>>([]);
        public Task AgregarAutorizacionAsync(AutorizacionCoordinador authorization, CancellationToken ct) => Task.CompletedTask;
        public Task<AutorizacionCoordinador> CambiarAutorizacionPorDiaAsync(Guid id, Guid programa, DateOnly inicio, DateOnly hoy, DateOnly? fin, bool generar, bool validar, CancellationToken ct)
        {
            FechaCambio = hoy;
            return Task.FromResult(new AutorizacionCoordinador(id, programa, inicio, fin, generar, validar));
        }
        public Task<bool> EliminarAutorizacionAsync(Guid coordinadorId, Guid programaId, DateOnly fechaInicio, DateOnly hoy, CancellationToken ct) =>
            Task.FromResult(Autorizaciones.Remove((coordinadorId, programaId, fechaInicio)));
    }

    private sealed class RelojFijo(DateTimeOffset instante) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instante;
    }
}
