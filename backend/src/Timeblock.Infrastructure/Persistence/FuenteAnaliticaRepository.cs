using System.Data;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Analitica;
using Timeblock.Domain.Horarios;
using Npgsql;

namespace Timeblock.Infrastructure.Persistence;

/// <summary>
/// Aggregates the operational snapshot in PostgreSQL. One SQL statement gives
/// the whole read a consistent MVCC snapshot and streams rows in stable order.
/// </summary>
public sealed class FuenteAnaliticaRepository(TimeblockDbContext db) : IFuenteAnalitica
{
    private const string Consulta = """
        WITH sesiones AS
        (
            SELECT
                h."idPrograma" AS id_programa,
                b."idHorario" AS id_horario,
                b."idBloque" AS id_bloque,
                bc."idAsignatura" AS id_asignatura,
                bc."idCoordinadorCreador" AS id_coordinador_creador,
                b."fecha" AS fecha,
                b."periodoImp" AS periodo_imp,
                b."idAula" AS id_aula,
                aula."edificio" AS edificio,
                aula."capacidad" AS capacidad_aula,
                floor(extract(epoch FROM b."horaInicio") / 60)::integer AS hora_inicio_minuto,
                floor(extract(epoch FROM b."horaFin") / 60)::integer AS hora_fin_minuto,
                bc."tipoActividad" AS tipo_actividad,
                bc."nivelComplejidad" AS nivel_complejidad
            FROM "BLOQUE_EN_HORARIO" b
            JOIN "HORARIO" h ON h."idHorario" = b."idHorario"
            JOIN "BLOQUE_CONTENIDO" bc ON bc."idBloque" = b."idBloque"
            JOIN "AULA" aula ON aula."idAula" = b."idAula"
            WHERE h."estadoHorario" = 'APROBADO'
              AND b."horaInicio" IS NOT NULL
              AND b."horaFin" IS NOT NULL
              AND b."periodoImp" IS NOT NULL
              AND b."idAula" IS NOT NULL
        )
        SELECT
            s.id_programa,
            s.id_horario,
            s.id_bloque,
            s.id_asignatura,
            s.id_coordinador_creador,
            s.fecha,
            s.periodo_imp,
            s.id_aula,
            s.edificio,
            s.capacidad_aula,
            s.hora_inicio_minuto,
            s.hora_fin_minuto,
            s.tipo_actividad,
            s.nivel_complejidad,
            count(DISTINCT asignacion."idEstudiante")::integer AS estudiantes_asignados,
            count(DISTINCT asignacion."idEstudiante") FILTER
                (WHERE asistencia."estadoAsistencia" = 'PRESENTE')::integer AS presentes,
            count(DISTINCT asignacion."idEstudiante") FILTER
                (WHERE asistencia."estadoAsistencia" = 'AUSENTE')::integer AS ausentes,
            count(DISTINCT asignacion."idEstudiante") FILTER
                (WHERE asistencia."estadoAsistencia" = 'TARDANZA')::integer AS tardanzas,
            count(DISTINCT asignacion."idEstudiante") FILTER
                (WHERE asistencia."estadoAsistencia" = 'AUSENCIA_JUSTIFICADA')::integer AS ausencias_justificadas,
            (count(DISTINCT asignacion."idEstudiante")
                - count(DISTINCT asignacion."idEstudiante") FILTER
                    (WHERE asistencia."estadoAsistencia" IS NOT NULL))::integer AS sin_registro
        FROM sesiones s
        LEFT JOIN "HORARIO_ESTUDIANTE" asignacion
            ON asignacion."idHorario" = s.id_horario
           AND asignacion."fechaAsignacion" < ((s.fecha + 1)::timestamp AT TIME ZONE 'UTC')
           AND (asignacion."fechaFinAsignacion" IS NULL
                OR (asignacion."fechaFinAsignacion" > (s.fecha::timestamp AT TIME ZONE 'UTC')
                    AND asignacion."fechaFinAsignacion" > asignacion."fechaAsignacion"))
        LEFT JOIN "ASISTENCIA" asistencia
            ON asistencia."idEstudiante" = asignacion."idEstudiante"
           AND asistencia."idHorario" = s.id_horario
           AND asistencia."idBloque" = s.id_bloque
           AND asistencia."fecha" = s.fecha
        GROUP BY s.id_programa, s.id_horario, s.id_bloque, s.id_asignatura,
                 s.id_coordinador_creador, s.fecha, s.periodo_imp, s.id_aula,
                 s.edificio, s.capacidad_aula, s.hora_inicio_minuto,
                 s.hora_fin_minuto, s.tipo_actividad, s.nivel_complejidad
        ORDER BY s.id_programa, s.periodo_imp, s.fecha, s.hora_inicio_minuto,
                 s.id_bloque, s.id_horario;
        """;

    public async IAsyncEnumerable<RegistroAsistenciaOcupacion> LeerImparticionesAsync(
        [EnumeratorCancellation] CancellationToken ct)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        bool cerrarAlFinal = connection.State != ConnectionState.Open;
        if (cerrarAlFinal) await db.Database.OpenConnectionAsync(ct);

        try
        {
            await using var command = new NpgsqlCommand(Consulta, connection)
            {
                CommandTimeout = 0
            };
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                ct.ThrowIfCancellationRequested();
                PeriodoAcademico periodo = PeriodoAcademico.Parse(reader.GetString(6));
                yield return new RegistroAsistenciaOcupacion(
                    reader.GetGuid(0),
                    reader.GetGuid(1),
                    reader.GetGuid(2),
                    reader.GetGuid(3),
                    reader.GetGuid(4),
                    DateOnly.FromDateTime(reader.GetDateTime(5)),
                    periodo.Inicio,
                    periodo.Fin,
                    reader.GetGuid(7),
                    reader.GetString(8),
                    reader.GetInt32(9),
                    reader.GetInt32(10),
                    reader.GetInt32(11),
                    NombreActividad(reader.GetString(12)),
                    NombreComplejidad(reader.GetString(13)),
                    reader.GetInt32(14),
                    reader.GetInt32(15),
                    reader.GetInt32(16),
                    reader.GetInt32(17),
                    reader.GetInt32(18),
                    reader.GetInt32(19));
            }
        }
        finally
        {
            if (cerrarAlFinal) await db.Database.CloseConnectionAsync();
        }
    }

    private static string NombreActividad(string value) => value switch
    {
        "TEORICA" => "teoria",
        "PRACTICA" => "practica",
        "LABORATORIO" => "laboratorio",
        _ => throw new InvalidDataException($"Tipo de actividad desconocido en PostgreSQL: '{value}'.")
    };

    private static string NombreComplejidad(string value) => value switch
    {
        "BAJO" => "bajo",
        "MEDIO" => "medio",
        "ALTO" => "alto",
        _ => throw new InvalidDataException($"Nivel de complejidad desconocido en PostgreSQL: '{value}'.")
    };
}
