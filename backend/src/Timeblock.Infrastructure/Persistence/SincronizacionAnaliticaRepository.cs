using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Analitica;

namespace Timeblock.Infrastructure.Persistence;

/// <summary>
/// Exclusión distribuida y estado durable del ETL. El registro vive en
/// PostgreSQL para conservar los errores aunque ClickHouse no esté disponible.
/// </summary>
public sealed class SincronizacionAnaliticaRepository(TimeblockDbContext db) : IEstadoSincronizacionAnalitica
{
    private const int AdvisoryLockClass = 111;
    private const int AdvisoryLockObject = 106;
    private bool _abrioConexion;
    private bool _tieneBloqueo;

    public async Task<long?> IntentarIniciarAsync(CancellationToken ct)
    {
        DbConnection connection = db.Database.GetDbConnection();
        _abrioConexion = connection.State != ConnectionState.Open;
        if (_abrioConexion) await db.Database.OpenConnectionAsync(ct);

        try
        {
            bool adquirido = await EjecutarEscalarAsync<bool>(
                "SELECT pg_try_advisory_lock(@clase, @objeto);", ct,
                new NpgsqlParameter("clase", AdvisoryLockClass),
                new NpgsqlParameter("objeto", AdvisoryLockObject));
            if (!adquirido)
            {
                await CerrarConexionPropiaAsync();
                return null;
            }

            _tieneBloqueo = true;
            long version = await EjecutarEscalarAsync<long>(
                """SELECT nextval('"SEQ_SINCRONIZACION_ANALITICA_VERSION"');""", ct);
            await EjecutarAsync("""
                UPDATE "SINCRONIZACION_ANALITICA"
                SET "estado" = 'ejecutando',
                    "ultimoIntento" = now(),
                    "ultimaVersion" = @version,
                    "ultimoError" = NULL
                WHERE "id" = 1;
                """, ct, new NpgsqlParameter("version", version));
            return version;
        }
        catch
        {
            await LiberarAsync(CancellationToken.None);
            throw;
        }
    }

    public Task CompletarAsync(long version, long filas, CancellationToken ct) =>
        EjecutarAsync("""
            UPDATE "SINCRONIZACION_ANALITICA"
            SET "estado" = 'correcto',
                "ultimaActualizacion" = now(),
                "filasUltimaCarga" = @filas,
                "ultimoError" = NULL
            WHERE "id" = 1 AND "ultimaVersion" = @version;
            """, ct,
            new NpgsqlParameter("filas", filas),
            new NpgsqlParameter("version", version));

    public Task FallarAsync(long version, string error, CancellationToken ct) =>
        EjecutarAsync("""
            UPDATE "SINCRONIZACION_ANALITICA"
            SET "estado" = 'error', "ultimoError" = @error
            WHERE "id" = 1 AND "ultimaVersion" = @version;
            """, ct,
            new NpgsqlParameter("error", error),
            new NpgsqlParameter("version", version));

    public async Task LiberarAsync(CancellationToken ct)
    {
        try
        {
            if (_tieneBloqueo)
            {
                await EjecutarEscalarAsync<bool>(
                    "SELECT pg_advisory_unlock(@clase, @objeto);", ct,
                    new NpgsqlParameter("clase", AdvisoryLockClass),
                    new NpgsqlParameter("objeto", AdvisoryLockObject));
                _tieneBloqueo = false;
            }
        }
        finally
        {
            await CerrarConexionPropiaAsync();
        }
    }

    private async Task<T> EjecutarEscalarAsync<T>(string sql, CancellationToken ct, params NpgsqlParameter[] parametros)
    {
        await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parametros);
        object? valor = await command.ExecuteScalarAsync(ct);
        return (T)Convert.ChangeType(valor!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    private async Task EjecutarAsync(string sql, CancellationToken ct, params NpgsqlParameter[] parametros)
    {
        await using var command = (NpgsqlCommand)db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddRange(parametros);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task CerrarConexionPropiaAsync()
    {
        if (!_abrioConexion) return;
        await db.Database.CloseConnectionAsync();
        _abrioConexion = false;
    }
}
