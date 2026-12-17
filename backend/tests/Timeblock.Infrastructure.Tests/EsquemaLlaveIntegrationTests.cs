using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Matriculas;
using Timeblock.Domain.Personas;
using Timeblock.Domain.Solicitudes;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// ESQUEMA_LLAVE (R16, §7.2.21) en PostgreSQL: clave de nueve columnas
/// obligatorias y una referencia por cada columna que identifica una relación
/// base. Las filas de referencia son reales (una validación, una revisión y una
/// solicitud de cambio creadas por sus reglas) y todo se deshace al terminar:
/// la prueba no deja combinaciones en la tabla.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class EsquemaLlaveIntegrationTests
{
    private const string Columnas =
        "\"idPersona\", \"idCoordinador\", \"fechaInicio\", \"fecha\", \"fechaAsignacion\", " +
        "\"idBloque\", \"idValidacion\", \"idRevision\", \"idSolicitud\"";

    private static readonly string[] NombresColumnas =
    [
        "idPersona", "idCoordinador", "fechaInicio", "fecha", "fechaAsignacion",
        "idBloque", "idValidacion", "idRevision", "idSolicitud",
    ];

    private static string Conexion => Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;

    [PostgreSqlFact]
    public async Task Clave_ExigeNueveColumnasYReferenciasALasRelacionesBase()
    {
        await using var db = new TimeblockDbContext(
            new DbContextOptionsBuilder<TimeblockDbContext>().UseNpgsql(Conexion).Options);
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();

        object[] valida = await CrearReferenciasAsync(db);

        // Una fila cuyas columnas existen en sus relaciones base se acepta.
        await InsertarAsync(db, valida);
        Assert.Equal(1, await db.EsquemaLlave.CountAsync(clave => clave.IdSolicitud == (Guid)valida[8]));

        // La misma combinación repetida viola la clave primaria.
        await FallaAsync(db, "23505", () => InsertarAsync(db, valida));

        // Todas las columnas de la clave son obligatorias.
        for (int i = 0; i < valida.Length; i++)
        {
            int columna = i;
            await FallaAsync(db, "23502", () => InsertarAsync(db, valida, nulo: columna));
        }

        // Cada columna que identifica una relación base debe existir en ella.
        var inexistentes = new Dictionary<string, object>
        {
            ["idPersona"] = Guid.NewGuid(),
            ["idCoordinador"] = Guid.NewGuid(),
            ["fechaInicio"] = new DateOnly(1900, 1, 1),
            ["fecha"] = new DateOnly(1900, 1, 2),
            ["idBloque"] = Guid.NewGuid(),
            ["idValidacion"] = Guid.NewGuid(),
            ["idRevision"] = Guid.NewGuid(),
            ["idSolicitud"] = Guid.NewGuid(),
        };
        foreach ((string columna, object valor) in inexistentes)
        {
            object[] fila = (object[])valida.Clone();
            fila[Array.IndexOf(NombresColumnas, columna)] = valor;
            PostgresException error = await FallaAsync(db, "23503", () => InsertarAsync(db, fila));
            Assert.Contains(columna, error.ConstraintName, StringComparison.Ordinal);
        }

        // fechaAsignacion no referencia HORARIO_ESTUDIANTE: un instante aislado
        // no identifica una asignación, cuya clave también incluye estudiante y
        // horario. Por eso la base no puede rechazar un instante sin asignación.
        object[] sinAsignacion = (object[])valida.Clone();
        sinAsignacion[4] = new DateTimeOffset(1999, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await InsertarAsync(db, sinAsignacion);

        // Las claves foráneas RESTRICT rechazan el borrado con SQLSTATE 23001.
        // (Las inserciones con una referencia inexistente devuelven 23503.)
        await FallaAsync(db, "23001", () => db.Database.ExecuteSqlAsync(
            $"""DELETE FROM "SOLICITUD_CAMBIO" WHERE "idSolicitud" = {(Guid)valida[8]}"""));
        await FallaAsync(db, "23001", () => db.Database.ExecuteSqlAsync(
            $"""DELETE FROM "VALIDACION" WHERE "idValidacion" = {(Guid)valida[6]}"""));

        await transaccion.RollbackAsync();
    }

    /// <summary>
    /// Crea, con sus reglas, una persona, una autorización, una impartición,
    /// una validación, una revisión, una asignación y una solicitud de cambio, y
    /// devuelve los valores de una fila de R16 que las referencia en el orden
    /// de <see cref="NombresColumnas"/>.
    /// </summary>
    private static async Task<object[]> CrearReferenciasAsync(TimeblockDbContext db)
    {
        DateTimeOffset ahora = DateTimeOffset.UtcNow;
        DateOnly hoy = DateOnly.FromDateTime(ahora.UtcDateTime);
        DateOnly inicio = hoy.AddDays(-30);
        DateOnly fechaBloque = hoy.AddDays(7);

        var programa = ProgramaAcademico.Crear(Guid.NewGuid(), $"Esquema llave {Guid.NewGuid():N}", "Plan 2026");
        var asignatura = Asignatura.Crear(Guid.NewGuid(), $"Asignatura {Guid.NewGuid():N}");
        programa.AsociarAsignatura(asignatura.Id);

        Guid coordinador = Guid.NewGuid();
        Guid estudiante = Guid.NewGuid();
        Guid jefe = Guid.NewGuid();
        PersonaPersistenceRows filasCoordinador = PersonaPersistenceMapper.ToRows(
            Persona.Crear(coordinador, "Coordinador R16", new PerfilCoordinador("Bases de datos")));
        PersonaPersistenceRows filasEstudiante = PersonaPersistenceMapper.ToRows(
            Persona.Crear(estudiante, "Estudiante R16", new PerfilEstudiante(20, "C311", coordinador)));
        PersonaPersistenceRows filasJefe = PersonaPersistenceMapper.ToRows(
            Persona.Crear(jefe, "Jefe R16", new PerfilJefeDepartamento()));
        db.Personas.AddRange(filasCoordinador.Persona, filasEstudiante.Persona, filasJefe.Persona);
        db.Coordinadores.Add(filasCoordinador.Coordinador!);
        db.Estudiantes.Add(filasEstudiante.Estudiante!);
        db.JefesDepartamento.Add(filasJefe.JefeDepartamento!);
        db.Programas.Add(programa);
        db.Asignaturas.Add(asignatura);
        var autorizacion = new AutorizacionCoordinador(
            coordinador, programa.Id, inicio, null, puedeGenerar: true, puedeValidar: true);
        db.Autorizaciones.Add(autorizacion);
        await db.SaveChangesAsync();

        var bloque = BloqueContenido.Crear(
            Guid.NewGuid(), "Bloque de R16", TipoActividad.Teoria, NivelComplejidad.Medio, asignatura.Id, coordinador);
        bloque.AsociarPrograma(programa);
        db.Bloques.Add(bloque);
        await db.SaveChangesAsync();

        var horario = Horario.Crear(Guid.NewGuid(), ahora, "2026-2027", programa.Id, coordinador, autorizacion);
        horario.AgregarBloque(bloque, fechaBloque);
        db.Horarios.Add(horario);
        await db.SaveChangesAsync();

        var validacion = ValidacionHorario.Crear(
            Guid.NewGuid(), horario.Id, programa.Id, coordinador, inicio, ahora, null);
        db.Validaciones.Add(validacion);
        await db.SaveChangesAsync();

        // Solo se llega a APROBADO con la revisión del jefe (M6-14).
        await db.Database.ExecuteSqlAsync(
            $"""UPDATE "HORARIO" SET "estadoHorario" = 'EN_REVISION' WHERE "idHorario" = {horario.Id}""");
        db.ChangeTracker.Clear();
        var revision = Revision.Crear(Guid.NewGuid(), horario.Id, jefe, ahora, DecisionRevision.Aprobado, null, null);
        await new RevisionRepository(db).RegistrarAsync(revision, CancellationToken.None);

        var asignacion = AsignacionHorario.Crear(estudiante, horario.Id, ahora.AddHours(-1));
        db.Matriculas.Add(new Matricula(estudiante, programa.Id));
        await db.SaveChangesAsync();
        db.Asignaciones.Add(asignacion);
        await db.SaveChangesAsync();

        var solicitud = SolicitudCambio.Crear(Guid.NewGuid(), estudiante, horario.Id, ahora, "Motivo", null);
        db.SolicitudesCambio.Add(solicitud);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        return
        [
            estudiante, coordinador, inicio, fechaBloque, asignacion.FechaAsignacion,
            bloque.Id, validacion.Id, revision.Id, solicitud.Id,
        ];
    }

    private static Task<int> InsertarAsync(TimeblockDbContext db, object[] valores, int? nulo = null)
    {
        string[] marcadores = Enumerable.Range(0, valores.Length)
            .Select(i => i == nulo ? "NULL" : $"{{{i}}}")
            .ToArray();
        return db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO \"ESQUEMA_LLAVE\" ({Columnas}) VALUES ({string.Join(", ", marcadores)})",
            valores);
    }

    /// <summary>Ejecuta la sentencia en un punto de guardado y comprueba que falla con ese código.</summary>
    private static async Task<PostgresException> FallaAsync(
        TimeblockDbContext db,
        string codigo,
        Func<Task> sentencia)
    {
        await db.Database.ExecuteSqlRawAsync("SAVEPOINT r16");
        PostgresException error = await Assert.ThrowsAsync<PostgresException>(sentencia);
        await db.Database.ExecuteSqlRawAsync("ROLLBACK TO SAVEPOINT r16");
        await db.Database.ExecuteSqlRawAsync("RELEASE SAVEPOINT r16");
        Assert.Equal(codigo, error.SqlState);
        return error;
    }
}
