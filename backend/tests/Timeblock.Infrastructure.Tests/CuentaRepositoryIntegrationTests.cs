using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Seguridad;

namespace Timeblock.Infrastructure.Tests;

public sealed class CuentaRepositoryIntegrationTests
{
    [PostgreSqlFact]
    public async Task Panel_AltaConjuntaYListado_SonAtomicosYFiltranAntesDePaginar()
    {
        var options = new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!).Options;
        await using var db = new TimeblockDbContext(options);
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        var repo = new PersonaRepository(db);
        var cuentas = new CuentaRepository(db);
        var hasher = new Contrasenas();
        var panel = new PanelCuentasService(repo, cuentas, new PersonasService(repo), hasher);
        string usuario = $"panel-{Guid.NewGuid():N}";
        var command = new CrearPersonaCommand("Ana panel", new PerfilJefeDepartamentoCrearCommand());

        PersonaYCuentaCreada creada = await panel.CrearAsync(command, usuario, "clave", CancellationToken.None);
        db.ChangeTracker.Clear();
        Assert.NotNull(await repo.ObtenerAsync(creada.Persona.Id, CancellationToken.None));
        Cuenta guardada = (await cuentas.ObtenerPorIdAsync(creada.Cuenta.Id, CancellationToken.None))!;
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, hasher.Verificar(guardada.HashContrasena, "clave"));
        var pagina = await panel.ListarAsync(creada.Persona.Id, 1, 1, CancellationToken.None);
        Assert.Equal(1, pagina.TotalItems);
        Assert.Equal(creada.Cuenta.Id, Assert.Single(pagina.Items).Id);
        Assert.Empty((await panel.ListarAsync(creada.Persona.Id, 2, 1, CancellationToken.None)).Items);
        Assert.Equal(0, (await panel.ListarAsync(Guid.NewGuid(), 1, 1, CancellationToken.None)).TotalItems);

        // Simula una carrera después de la comprobación del usuario en el servicio.
        Persona otra = Persona.Crear("No debe persistirse", new PerfilJefeDepartamento());
        Cuenta duplicada = Cuenta.CrearParaPersona(Guid.NewGuid(), usuario, hasher.GenerarHash("clave"), otra.Id);
        await Assert.ThrowsAsync<ResourceConflictException>(() => repo.AgregarPersonaYCuentaAsync(otra, duplicada, CancellationToken.None));
        db.ChangeTracker.Clear();
        Assert.Null(await repo.ObtenerAsync(otra.Id, CancellationToken.None));
        Assert.Null(await cuentas.ObtenerPorIdAsync(duplicada.Id, CancellationToken.None));
        Assert.False(await db.JefesDepartamento.AnyAsync(p => p.IdJefeDepartamento == otra.Id));
        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task Administradora_InicializacionYRecuperacion_ConservanUnaCuentaEInvalidanVersion()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        var options = new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(conexion)
            .Options;

        await using var db = new TimeblockDbContext(options);
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        var cuentas = new CuentaRepository(db);
        var hasher = new Contrasenas();
        var administradora = new AdministradoraService(cuentas, hasher);

        Assert.True(await administradora.InicializarAsync("admin-prueba", "clave-inicial", CancellationToken.None));
        Cuenta creada = (await cuentas.ObtenerAdministradoraAsync(CancellationToken.None))!;
        Guid id = creada.Id;
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, hasher.Verificar(creada.HashContrasena, "clave-inicial"));
        Assert.False(await administradora.InicializarAsync("otro", "no-debe-cambiar", CancellationToken.None));
        Assert.Equal(ResultadoVerificacionContrasena.Incorrecta, hasher.Verificar(creada.HashContrasena, "no-debe-cambiar"));

        creada.CambiarEstado(false);
        await cuentas.GuardarCambiosAsync(CancellationToken.None);
        Guid versionAnterior = creada.VersionSeguridad;
        db.ChangeTracker.Clear();

        await administradora.RecuperarAccesoAsync("clave-nueva", CancellationToken.None);
        db.ChangeTracker.Clear();
        Cuenta recuperada = (await cuentas.ObtenerAdministradoraAsync(CancellationToken.None))!;
        Assert.Equal(id, recuperada.Id);
        Assert.True(recuperada.Activa);
        Assert.NotEqual(versionAnterior, recuperada.VersionSeguridad);
        Assert.Equal(ResultadoVerificacionContrasena.Incorrecta, hasher.Verificar(recuperada.HashContrasena, "clave-inicial"));
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, hasher.Verificar(recuperada.HashContrasena, "clave-nueva"));
        Assert.Equal(1, await db.Cuentas.CountAsync(cuenta => cuenta.PersonaId == null));

        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task CrearCuentaMientrasSeInactivaPersona_NoCreaRelacionConPersonaInactiva()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        var options = new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(conexion)
            .Options;
        Guid personaId = Guid.NewGuid();

        await using (var preparacion = new TimeblockDbContext(options))
        {
            await preparacion.Database.MigrateAsync();
            preparacion.Personas.Add(new PersonaRecord { IdPersona = personaId, NombrePersona = "Prueba" });
            preparacion.JefesDepartamento.Add(new JefeDepartamentoPerfilRecord { IdJefeDepartamento = personaId });
            await preparacion.SaveChangesAsync();
        }

        try
        {
            await using var inactivacion = new TimeblockDbContext(options);
            await using var creacion = new TimeblockDbContext(options);
            await using var transaccion = await inactivacion.Database.BeginTransactionAsync();
            await inactivacion.Personas.Where(persona => persona.IdPersona == personaId)
                .ExecuteUpdateAsync(cambios => cambios.SetProperty(persona => persona.Activo, false));

            await creacion.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)creacion.Database.GetDbConnection()).ProcessID;
            var cuenta = Cuenta.CrearParaPersona(Guid.NewGuid(), $"carrera-{Guid.NewGuid():N}", "hash", personaId);
            Task guardar = new CuentaRepository(creacion).AgregarAsync(cuenta, CancellationToken.None);

            await using var monitor = new NpgsqlConnection(conexion);
            await monitor.OpenAsync();
            DateTime limite = DateTime.UtcNow.AddSeconds(10);
            bool bloqueada = false;
            while (!guardar.IsCompleted && DateTime.UtcNow < limite)
            {
                await using var comando = new NpgsqlCommand(
                    "SELECT wait_event_type = 'Lock' FROM pg_stat_activity WHERE pid = @pid", monitor);
                comando.Parameters.AddWithValue("pid", pid);
                bloqueada = await comando.ExecuteScalarAsync() is true;
                if (bloqueada) break;
                await Task.Delay(20);
            }

            Assert.True(bloqueada, "La creación debía esperar el resultado de la inactivación.");
            await transaccion.CommitAsync();
            await Assert.ThrowsAsync<ResourceConflictException>(() => guardar);
            Assert.False(await inactivacion.Cuentas.AnyAsync(c => c.PersonaId == personaId));
        }
        finally
        {
            await using var limpieza = new TimeblockDbContext(options);
            await limpieza.Cuentas.Where(cuenta => cuenta.PersonaId == personaId).ExecuteDeleteAsync();
            await limpieza.JefesDepartamento.Where(perfil => perfil.IdJefeDepartamento == personaId).ExecuteDeleteAsync();
            await limpieza.Personas.Where(persona => persona.IdPersona == personaId).ExecuteDeleteAsync();
        }
    }

    [PostgreSqlFact]
    public async Task CrearParaPersona_GuardaHashRealYRechazaPersonaInactiva()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        var options = new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(conexion)
            .Options;

        await using var db = new TimeblockDbContext(options);
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();

        Guid personaId = Guid.NewGuid();
        Guid otraPersonaId = Guid.NewGuid();
        db.Personas.AddRange(
            new PersonaRecord { IdPersona = personaId, NombrePersona = "Ana" },
            new PersonaRecord { IdPersona = otraPersonaId, NombrePersona = "Luis" });
        db.JefesDepartamento.AddRange(
            new JefeDepartamentoPerfilRecord { IdJefeDepartamento = personaId },
            new JefeDepartamentoPerfilRecord { IdJefeDepartamento = otraPersonaId });
        await db.SaveChangesAsync();

        var cuentas = new CuentaRepository(db);
        var hasher = new Contrasenas();
        var service = new CuentasService(cuentas, new PersonaRepository(db), hasher);
        string usuario = $"usuario-{Guid.NewGuid():N}";
        const string clave = " clave de prueba ";

        CuentaCreada creada = await service.CrearParaPersonaAsync(personaId, usuario, clave, CancellationToken.None);
        db.ChangeTracker.Clear();
        Cuenta guardada = (await cuentas.ObtenerPorIdAsync(creada.Id, CancellationToken.None))!;
        Assert.NotEqual(clave, guardada.HashContrasena);
        Assert.Equal(ResultadoVerificacionContrasena.Correcta, hasher.Verificar(guardada.HashContrasena, clave));
        Assert.Equal(ResultadoVerificacionContrasena.Incorrecta, hasher.Verificar(guardada.HashContrasena, "otra"));

        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            service.CrearParaPersonaAsync(personaId, $"otro-{Guid.NewGuid():N}", clave, CancellationToken.None));

        // Si otra solicitud llegara después de las comprobaciones del servicio,
        // los índices siguen rechazando duplicados y el repositorio los traduce.
        await transaccion.CreateSavepointAsync("antes_duplicado");
        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            cuentas.AgregarAsync(
                Cuenta.CrearParaPersona(Guid.NewGuid(), usuario, "hash", otraPersonaId),
                CancellationToken.None));
        await transaccion.RollbackToSavepointAsync("antes_duplicado");
        await transaccion.CreateSavepointAsync("antes_persona_repetida");
        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            cuentas.AgregarAsync(
                Cuenta.CrearParaPersona(Guid.NewGuid(), $"repetida-{Guid.NewGuid():N}", "hash", personaId),
                CancellationToken.None));
        await transaccion.RollbackToSavepointAsync("antes_persona_repetida");

        Guid personaInactivaId = Guid.NewGuid();
        db.Personas.Add(new PersonaRecord { IdPersona = personaInactivaId, NombrePersona = "Inactiva", Activo = false });
        db.JefesDepartamento.Add(new JefeDepartamentoPerfilRecord { IdJefeDepartamento = personaInactivaId });
        await db.SaveChangesAsync();

        // La base también rechaza la operación si se evita la validación del servicio.
        await transaccion.CreateSavepointAsync("antes_inactiva");
        Cuenta paraInactiva = Cuenta.CrearParaPersona(
            Guid.NewGuid(), $"inactiva-{Guid.NewGuid():N}", "hash", personaInactivaId);
        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            cuentas.AgregarAsync(paraInactiva, CancellationToken.None));
        await transaccion.RollbackToSavepointAsync("antes_inactiva");
        Assert.False(await db.Cuentas.AnyAsync(cuenta => cuenta.Id == paraInactiva.Id));

        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task Cuentas_SeGuardanYLaBaseProtegeSusRelacionesYUnicidad()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        var options = new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(conexion)
            .Options;

        await using var db = new TimeblockDbContext(options);
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();

        Guid personaId = Guid.NewGuid();
        Guid otraPersonaId = Guid.NewGuid();
        db.Personas.AddRange(
            new PersonaRecord { IdPersona = personaId, NombrePersona = "Ana" },
            new PersonaRecord { IdPersona = otraPersonaId, NombrePersona = "Luis" });
        db.JefesDepartamento.AddRange(
            new JefeDepartamentoPerfilRecord { IdJefeDepartamento = personaId },
            new JefeDepartamentoPerfilRecord { IdJefeDepartamento = otraPersonaId });
        await db.SaveChangesAsync();

        string usuario = $"usuario-{Guid.NewGuid():N}";
        var repository = new CuentaRepository(db);
        Cuenta cuenta = Cuenta.CrearParaPersona(Guid.NewGuid(), usuario, "hash-inicial", personaId);
        await repository.AgregarAsync(cuenta, CancellationToken.None);

        Cuenta encontrada = (await repository.ObtenerPorUsuarioAsync(usuario, CancellationToken.None))!;
        Guid versionAnterior = encontrada.VersionSeguridad;
        encontrada.CambiarHashContrasena("hash-nuevo");
        encontrada.CambiarEstado(false);
        await repository.GuardarCambiosAsync(CancellationToken.None);
        db.ChangeTracker.Clear();

        Cuenta guardada = (await repository.ObtenerPorIdAsync(cuenta.Id, CancellationToken.None))!;
        Assert.Equal(personaId, guardada.PersonaId);
        Assert.Equal("hash-nuevo", guardada.HashContrasena);
        Assert.False(guardada.Activa);
        Assert.NotEqual(versionAnterior, guardada.VersionSeguridad);

        await ComprobarConflictoAsync(
            db, transaccion, Cuenta.CrearParaPersona(Guid.NewGuid(), usuario, "hash", otraPersonaId),
            PostgresErrorCodes.UniqueViolation, "UX_CUENTA_Usuario");
        await ComprobarConflictoAsync(
            db, transaccion, Cuenta.CrearParaPersona(Guid.NewGuid(), $"otro-{Guid.NewGuid():N}", "hash", personaId),
            PostgresErrorCodes.UniqueViolation, "UX_CUENTA_Persona");
        await ComprobarConflictoAsync(
            db, transaccion, Cuenta.CrearParaPersona(Guid.NewGuid(), $"sin-persona-{Guid.NewGuid():N}", "hash", Guid.NewGuid()),
            PostgresErrorCodes.ForeignKeyViolation, "FK_CUENTA_PERSONA_idPersona");

        Cuenta administradora = Cuenta.CrearAdministradora(Guid.NewGuid(), $"admin-{Guid.NewGuid():N}", "hash");
        db.Cuentas.Add(administradora);
        await db.SaveChangesAsync();
        await ComprobarConflictoAsync(
            db, transaccion, Cuenta.CrearAdministradora(Guid.NewGuid(), $"otro-admin-{Guid.NewGuid():N}", "hash"),
            PostgresErrorCodes.UniqueViolation, "UX_CUENTA_Persona");

        // Simula que otra operación cambió la versión después de nuestra lectura.
        Cuenta desactualizada = (await repository.ObtenerPorIdAsync(cuenta.Id, CancellationToken.None))!;
        Guid nuevaVersion = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE \"CUENTA\" SET \"versionSeguridad\" = {nuevaVersion} WHERE \"idCuenta\" = {cuenta.Id}");
        desactualizada.CambiarHashContrasena("hash-desactualizado");
        await Assert.ThrowsAsync<ResourceConflictException>(() =>
            repository.GuardarCambiosAsync(CancellationToken.None));

        await transaccion.RollbackAsync();
    }

    private static async Task ComprobarConflictoAsync(
        TimeblockDbContext db,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion,
        Cuenta cuenta,
        string sqlState,
        string constraintName)
    {
        await transaccion.CreateSavepointAsync("antes_cuenta");
        db.Cuentas.Add(cuenta);

        DbUpdateException error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(sqlState, postgres.SqlState);
        Assert.Equal(constraintName, postgres.ConstraintName);

        await transaccion.RollbackToSavepointAsync("antes_cuenta");
        db.ChangeTracker.Clear();
    }
}
