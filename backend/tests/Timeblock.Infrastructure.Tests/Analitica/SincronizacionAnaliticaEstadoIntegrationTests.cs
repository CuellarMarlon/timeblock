using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Analitica;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests.Analitica;

[Collection("Horarios PostgreSQL")]
public sealed class SincronizacionAnaliticaEstadoIntegrationTests
{
    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!)
            .Options;

    [PostgreSqlFact]
    public async Task Estado_DocumentaExclusionDistribuidaUltimoExitoYEjecutaReintentosConVersionCreciente()
    {
        await using var dbPrimera = new TimeblockDbContext(Opciones());
        await dbPrimera.Database.MigrateAsync();
        EstadoAnterior anterior = await LeerEstadoAsync(dbPrimera);
        await using var dbSegunda = new TimeblockDbContext(Opciones());
        var primerEstado = new SincronizacionAnaliticaRepository(dbPrimera);
        var segundoEstado = new SincronizacionAnaliticaRepository(dbSegunda);
        long? primeraVersion = null;
        long? segundaVersion = null;

        try
        {
            primeraVersion = await primerEstado.IntentarIniciarAsync(CancellationToken.None);
            Assert.NotNull(primeraVersion);
            Assert.Null(await segundoEstado.IntentarIniciarAsync(CancellationToken.None));

            await primerEstado.FallarAsync(primeraVersion.Value, "Fallo de ClickHouse de prueba", CancellationToken.None);
            await primerEstado.LiberarAsync(CancellationToken.None);

            segundaVersion = await segundoEstado.IntentarIniciarAsync(CancellationToken.None);
            Assert.NotNull(segundaVersion);
            Assert.True(segundaVersion.Value > primeraVersion.Value);
            await segundoEstado.CompletarAsync(segundaVersion.Value, 17, CancellationToken.None);
            await segundoEstado.LiberarAsync(CancellationToken.None);

            EstadoAnterior final = await LeerEstadoAsync(dbPrimera);
            Assert.Equal("correcto", final.Estado);
            Assert.Equal(17, final.Filas);
            Assert.Null(final.Error);
            Assert.NotNull(final.UltimaActualizacion);
            if (anterior.UltimaActualizacion is { } ultimaAnterior)
                Assert.True(final.UltimaActualizacion.Value > ultimaAnterior);
        }
        finally
        {
            await primerEstado.LiberarAsync(CancellationToken.None);
            await segundoEstado.LiberarAsync(CancellationToken.None);
            await GuardarEstadoAsync(dbPrimera, anterior);
        }
    }

    private static async Task<EstadoAnterior> LeerEstadoAsync(TimeblockDbContext db)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
            command.CommandText = """
                SELECT "estado", "ultimoIntento", "ultimaActualizacion", "ultimaVersion", "filasUltimaCarga", "ultimoError"
                FROM "SINCRONIZACION_ANALITICA" WHERE "id" = 1
                """;
            await using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            return new EstadoAnterior(
                reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetFieldValue<DateTimeOffset>(1),
                reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2), reader.GetInt64(3),
                reader.GetInt64(4), reader.IsDBNull(5) ? null : reader.GetString(5));
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private static async Task GuardarEstadoAsync(TimeblockDbContext db, EstadoAnterior estado)
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
            command.CommandText = """
                UPDATE "SINCRONIZACION_ANALITICA"
                SET "estado"=@estado, "ultimoIntento"=@intento, "ultimaActualizacion"=@actualizacion,
                    "ultimaVersion"=@version, "filasUltimaCarga"=@filas, "ultimoError"=@error
                WHERE "id"=1
                """;
            command.Parameters.AddWithValue("estado", estado.Estado);
            command.Parameters.AddWithValue("intento", (object?)estado.UltimoIntento ?? DBNull.Value);
            command.Parameters.AddWithValue("actualizacion", (object?)estado.UltimaActualizacion ?? DBNull.Value);
            command.Parameters.AddWithValue("version", estado.Version);
            command.Parameters.AddWithValue("filas", estado.Filas);
            command.Parameters.AddWithValue("error", (object?)estado.Error ?? DBNull.Value);
            await command.ExecuteNonQueryAsync();
        }
        finally { await db.Database.CloseConnectionAsync(); }
    }

    private sealed record EstadoAnterior(string Estado, DateTimeOffset? UltimoIntento,
        DateTimeOffset? UltimaActualizacion, long Version, long Filas, string? Error);
}
