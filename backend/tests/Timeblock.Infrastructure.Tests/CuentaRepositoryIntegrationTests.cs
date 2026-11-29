using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Domain.Cuentas;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

public sealed class CuentaRepositoryIntegrationTests
{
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
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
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
