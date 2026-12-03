using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

public sealed class MigracionAutorizacionesTests
{
    [PostgreSqlFact]
    public async Task ConPeriodosSuperpuestos_LaMigracionSeDetieneSinCambiarLosDatos()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        string esquema = $"autorizaciones_{Guid.NewGuid():N}";
        await using var conexionBase = new NpgsqlConnection(conexion);
        await conexionBase.OpenAsync();
        await using (var crear = new NpgsqlCommand($"CREATE SCHEMA \"{esquema}\"", conexionBase))
            await crear.ExecuteNonQueryAsync();

        try
        {
            var cadena = new NpgsqlConnectionStringBuilder(conexion) { SearchPath = esquema };
            var opciones = new DbContextOptionsBuilder<TimeblockDbContext>().UseNpgsql(cadena.ConnectionString).Options;
            await using var db = new TimeblockDbContext(opciones);
            IMigrator migrador = db.GetService<IMigrator>();
            await migrador.MigrateAsync("20261129020432_ProtegerCuentaPersonaActiva");

            Guid coordinador = Guid.NewGuid(), programa = Guid.NewGuid();
            db.Personas.Add(new PersonaRecord { IdPersona = coordinador, NombrePersona = "Coordinador" });
            db.Coordinadores.Add(new CoordinadorPerfilRecord { IdCoordinador = coordinador, Especialidad = "Sistemas" });
            db.Programas.Add(ProgramaAcademico.Crear(programa, "Programa", "Plan"));
            await db.SaveChangesAsync();
            db.Autorizaciones.AddRange(
                new AutorizacionCoordinador(coordinador, programa, new DateOnly(2026, 1, 1), null, true, false),
                new AutorizacionCoordinador(coordinador, programa, new DateOnly(2026, 2, 1), null, false, true));
            await db.SaveChangesAsync();

            PostgresException error = await Assert.ThrowsAsync<PostgresException>(() => migrador.MigrateAsync());
            Assert.Contains("autorizaciones superpuestas", error.MessageText);
            Assert.Equal(2, await db.Autorizaciones.AsNoTracking().CountAsync());
            Assert.DoesNotContain("20261130000000_AutorizacionesSinSolapes", await db.Database.GetAppliedMigrationsAsync());
        }
        finally
        {
            await using var eliminar = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{esquema}\" CASCADE", conexionBase);
            await eliminar.ExecuteNonQueryAsync();
        }
    }
}
