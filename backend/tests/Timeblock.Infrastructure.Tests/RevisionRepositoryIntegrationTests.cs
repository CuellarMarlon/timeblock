using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Personas;
using Timeblock.Application.Revisiones;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;
// Application.Personas define su propio PagedResult<T>; este alias evita la ambigüedad.
using PaginaDeRevisiones = Timeblock.Application.Common.Pagination.PagedResult<Timeblock.Application.Revisiones.RevisionDetalle>;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// Revisión del jefe y regeneración vinculada (M6-14) contra PostgreSQL: integridad,
/// clave foránea de la revisión de origen, atomicidad y solicitudes concurrentes.
/// Las pruebas guardan datos reales (la concurrencia exige transacciones independientes)
/// y los retiran al terminar; las revisiones son inmutables, así que la limpieza
/// desactiva un instante su disparador de inmutabilidad.
/// Los horarios se llevan a <c>EN_REVISION</c> con SQL directo (atajo): el flujo real exige
/// una autorización con <c>puedeValidar</c> y se prueba en las pruebas de validación de M6-13.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class RevisionRepositoryIntegrationTests
{
    private static readonly DateOnly Fecha = new(2031, 3, 10);
    private static readonly TimeOnly Desde = new(8, 0);
    private static readonly TimeOnly Hasta = new(9, 30);
    private static readonly PeriodoAcademico Periodo = new(new DateOnly(2031, 3, 1), new DateOnly(2031, 3, 31));

    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!)
            .Options;

    private sealed record Escenario(Guid ProgramaId, Guid Coordinador, Guid Jefe, Guid OtroJefe, BloqueContenido Bloque, Guid Aula);

    private sealed class Limpieza
    {
        public List<Guid> Horarios { get; } = [];
    }

    private static async Task<Escenario> CrearEscenarioAsync(TimeblockDbContext db)
    {
        var personas = new PersonasService(new PersonaRepository(db));
        Guid coordinador = (await personas.CrearAsync(
            new CrearPersonaCommand("Coordinadora revisión", new PerfilCoordinadorCrearCommand("Bases de datos")), CancellationToken.None)).Id;
        Guid jefe = (await personas.CrearAsync(
            new CrearPersonaCommand("Jefe revisión uno", new PerfilJefeDepartamentoCrearCommand()), CancellationToken.None)).Id;
        Guid otroJefe = (await personas.CrearAsync(
            new CrearPersonaCommand("Jefe revisión dos", new PerfilJefeDepartamentoCrearCommand()), CancellationToken.None)).Id;

        Asignatura asignatura = Asignatura.Crear(Guid.NewGuid(), "Bases de datos");
        ProgramaAcademico programa = ProgramaAcademico.Crear(Guid.NewGuid(), "Informática", "Plan 2026");
        programa.AsociarAsignatura(asignatura.Id);
        db.Asignaturas.Add(asignatura);
        db.Programas.Add(programa);
        BloqueContenido bloque = BloqueContenido.Crear(
            "Introducción", TipoActividad.Teoria, NivelComplejidad.Medio, asignatura.Id, coordinador);
        bloque.AsociarPrograma(programa);
        db.Bloques.Add(bloque);
        Guid aula = Guid.NewGuid();
        db.Aulas.Add(new AulaRecord { IdAula = aula, Edificio = $"Revisión {aula:N}", Capacidad = 30 });
        await db.SaveChangesAsync();

        DateOnly inicio = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30);
        await personas.CrearAutorizacionAsync(coordinador, programa.Id, inicio, null, true, false, CancellationToken.None);
        db.ChangeTracker.Clear();
        return new Escenario(programa.Id, coordinador, jefe, otroJefe, bloque, aula);
    }

    private static async Task<Guid> SembrarHorarioAsync(
        TimeblockDbContext db, Escenario e, Limpieza limpieza, string estado, Guid? revisionOrigen = null, Guid? aula = null)
    {
        AutorizacionCoordinador autorizacion = await db.Autorizaciones
            .SingleAsync(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.ProgramaId);
        Horario horario = Horario.CrearGenerado(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Periodo, e.ProgramaId, e.Coordinador, autorizacion,
            new ParametrosGeneracion(1, 1m, 0m, 0m, 0m, NivelComplejidad.Medio), revisionOrigen);
        horario.AgregarBloque(e.Bloque, Fecha, aula is { } a ? new ProgramacionImparticion(Desde, Hasta, a) : null);
        await new HorarioRepository(db).AgregarAsync(horario, CancellationToken.None);
        limpieza.Horarios.Add(horario.Id);
        if (estado != "GENERADO")
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = {estado} WHERE \"idHorario\" = {horario.Id}");
        }
        db.ChangeTracker.Clear();
        return horario.Id;
    }

    private static Revision Nueva(Guid horarioId, Guid jefe, DecisionRevision decision) =>
        Revision.Crear(
            Guid.NewGuid(), horarioId, jefe, DateTimeOffset.UtcNow, decision, "Observación",
            decision == DecisionRevision.SolicitarNuevaGeneracion ? "Más práctica" : null);

    private static async Task<EstadoHorario> EstadoAsync(Guid horarioId)
    {
        await using var db = new TimeblockDbContext(Opciones());
        return await db.Horarios.AsNoTracking().Where(h => h.Id == horarioId).Select(h => h.Estado).SingleAsync();
    }

    private static async Task LimpiarAsync(Limpieza limpieza)
    {
        if (limpieza.Horarios.Count == 0) return;
        await using var db = new TimeblockDbContext(Opciones());
        Guid[] ids = limpieza.Horarios.ToArray();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"REVISION\" DISABLE TRIGGER \"TR_REVISION_Inmutable\"");
        // La limpieza borra bloques de horarios ya revisados; el congelado solo permite
        // tocar la programación en GENERADO, así que se desactiva mientras dura el borrado.
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"BLOQUE_EN_HORARIO\" DISABLE TRIGGER \"TR_BH_CongelarHorario\"");
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM "BLOQUE_EN_HORARIO" WHERE "idHorario" = ANY({ids});
                """);
            // Primero los sustitutos (apuntan a la revisión), luego las revisiones y al final los originales.
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"HORARIO\" WHERE \"idHorario\" = ANY({ids}) AND \"idRevisionOrigen\" IS NOT NULL");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"REVISION\" WHERE \"idHorario\" = ANY({ids})");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM \"HORARIO\" WHERE \"idHorario\" = ANY({ids})");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"REVISION\" ENABLE TRIGGER \"TR_REVISION_Inmutable\"");
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"BLOQUE_EN_HORARIO\" ENABLE TRIGGER \"TR_BH_CongelarHorario\"");
        }
    }

    private static async Task<Exception?> IntentarAsync(Func<Task> accion)
    {
        try { await accion(); return null; }
        catch (Exception ex) { return ex; }
    }

    [PostgreSqlFact]
    public async Task Registrar_Aprobada_GuardaLaRevisionYAprueba_Y_SolicitarDejaRequiereRegeneracion()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(db);
            Guid aprobado = await SembrarHorarioAsync(db, e, limpieza, "EN_REVISION");
            Guid regenerar = await SembrarHorarioAsync(db, e, limpieza, "EN_REVISION");
            var repositorio = new RevisionRepository(db);
            Revision r1 = Nueva(aprobado, e.Jefe, DecisionRevision.Aprobado);
            Revision r2 = Nueva(regenerar, e.OtroJefe, DecisionRevision.SolicitarNuevaGeneracion);

            await repositorio.RegistrarAsync(r1, CancellationToken.None);
            await repositorio.RegistrarAsync(r2, CancellationToken.None);
            db.ChangeTracker.Clear();

            Assert.Equal(EstadoHorario.Aprobado, await EstadoAsync(aprobado));
            Assert.Equal(EstadoHorario.RequiereRegeneracion, await EstadoAsync(regenerar));
            RevisionDetalle leido = (await repositorio.ObtenerAsync(r2.Id, CancellationToken.None))!;
            Assert.Equal("Más práctica", leido.Revision.CriteriosNuevaGeneracion);
            Assert.Equal(e.OtroJefe, leido.Revision.JefeDepartamentoId);
            Assert.Equal(e.ProgramaId, leido.ProgramaId);
            Assert.Equal(EstadoHorario.RequiereRegeneracion, leido.EstadoHorario);
            Assert.Null(leido.HorarioSustitutoId);
            PaginaDeRevisiones pendientes = await repositorio.ListarAsync(
                new RevisionFilter(ProgramaId: e.ProgramaId, PendienteRegeneracion: true), PageRequest.Default, CancellationToken.None);
            Assert.Equal(r2.Id, Assert.Single(pendientes.Items.Where(i => i.Revision.HorarioId == regenerar)).Revision.Id);
        }
        finally { await LimpiarAsync(limpieza); }
    }

    [PostgreSqlFact]
    public async Task Registrar_SiElHorarioNoEstaEnRevision_NoGuardaNada()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(db);
            Guid generado = await SembrarHorarioAsync(db, e, limpieza, "GENERADO");
            var repositorio = new RevisionRepository(db);

            var error = await Assert.ThrowsAsync<ProblemaRevisionException>(
                () => repositorio.RegistrarAsync(Nueva(generado, e.Jefe, DecisionRevision.Aprobado), CancellationToken.None));

            Assert.Equal(TipoProblemaRevision.EstadoInvalido, error.Tipo);
            db.ChangeTracker.Clear();
            Assert.Equal(EstadoHorario.Generado, await EstadoAsync(generado));
            Assert.Equal(0, await db.Revisiones.CountAsync(r => r.HorarioId == generado));
        }
        finally { await LimpiarAsync(limpieza); }
    }

    [PostgreSqlFact]
    public async Task DosJefesRevisandoElMismoHorarioALaVez_SoloUnoLoLogra()
    {
        await using var preparacion = new TimeblockDbContext(Opciones());
        await preparacion.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(preparacion);
            Guid horario = await SembrarHorarioAsync(preparacion, e, limpieza, "EN_REVISION");
            await using var db1 = new TimeblockDbContext(Opciones());
            await using var db2 = new TimeblockDbContext(Opciones());

            Exception?[] resultados = await Task.WhenAll(
                IntentarAsync(() => new RevisionRepository(db1).RegistrarAsync(Nueva(horario, e.Jefe, DecisionRevision.Aprobado), CancellationToken.None)),
                IntentarAsync(() => new RevisionRepository(db2).RegistrarAsync(
                    Nueva(horario, e.OtroJefe, DecisionRevision.SolicitarNuevaGeneracion), CancellationToken.None)));

            Assert.Equal(1, resultados.Count(r => r is null));
            Assert.Equal(1, resultados.Count(r => r is ProblemaRevisionException));
            await using var lectura = new TimeblockDbContext(Opciones());
            Revision unica = await lectura.Revisiones.AsNoTracking().SingleAsync(r => r.HorarioId == horario);
            EstadoHorario estado = await EstadoAsync(horario);
            Assert.Equal(unica.Decision == DecisionRevision.Aprobado ? EstadoHorario.Aprobado : EstadoHorario.RequiereRegeneracion, estado);
        }
        finally { await LimpiarAsync(limpieza); }
    }

    [PostgreSqlFact]
    public async Task AgregarSustituto_GuardaElVinculoYSoloEntoncesRechazaAlOriginal()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(db);
            Guid original = await SembrarHorarioAsync(db, e, limpieza, "EN_REVISION");
            var repositorio = new RevisionRepository(db);
            Revision revision = Nueva(original, e.Jefe, DecisionRevision.SolicitarNuevaGeneracion);
            await repositorio.RegistrarAsync(revision, CancellationToken.None);
            db.ChangeTracker.Clear();

            Horario sustituto = await ConstruirSustitutoAsync(db, e, revision.Id, aula: null);
            limpieza.Horarios.Add(sustituto.Id);
            await repositorio.AgregarSustitutoAsync(sustituto, CancellationToken.None);
            db.ChangeTracker.Clear();

            Assert.Equal(EstadoHorario.Rechazado, await EstadoAsync(original));
            Horario guardado = await db.Horarios.AsNoTracking().SingleAsync(h => h.Id == sustituto.Id);
            Assert.Equal(revision.Id, guardado.RevisionOrigenId);
            Assert.Equal(EstadoHorario.Generado, guardado.Estado);
            Assert.Equal(sustituto.Id, (await repositorio.ObtenerAsync(revision.Id, CancellationToken.None))!.HorarioSustitutoId);
        }
        finally { await LimpiarAsync(limpieza); }
    }

    [PostgreSqlFact]
    public async Task AgregarSustituto_LiberaLasAulasDelOriginalYPermiteReutilizarlas()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(db);
            // El original ocupa el aula en esa fecha y hora; el sustituto reutiliza la misma.
            Guid original = await SembrarHorarioAsync(db, e, limpieza, "EN_REVISION", aula: e.Aula);
            var repositorio = new RevisionRepository(db);
            Revision revision = Nueva(original, e.Jefe, DecisionRevision.SolicitarNuevaGeneracion);
            await repositorio.RegistrarAsync(revision, CancellationToken.None);
            db.ChangeTracker.Clear();
            Horario sustituto = await ConstruirSustitutoAsync(db, e, revision.Id, e.Aula);
            limpieza.Horarios.Add(sustituto.Id);

            await repositorio.AgregarSustitutoAsync(sustituto, CancellationToken.None);

            db.ChangeTracker.Clear();
            Assert.Equal(EstadoHorario.Rechazado, await EstadoAsync(original));
            Assert.Equal(1, await db.Horarios.CountAsync(h => h.RevisionOrigenId == revision.Id));
            Assert.Equal(0, await db.BloquesEnHorario.CountAsync(b => b.HorarioId == original));
            Assert.Equal(1, await db.BloquesEnHorario.CountAsync(b => b.HorarioId == sustituto.Id));
        }
        finally { await LimpiarAsync(limpieza); }
    }

    [PostgreSqlFact]
    public async Task DosSustitutosSimultaneosParaLaMismaRevision_SoloUnoSeGuarda()
    {
        await using var preparacion = new TimeblockDbContext(Opciones());
        await preparacion.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(preparacion);
            Guid original = await SembrarHorarioAsync(preparacion, e, limpieza, "EN_REVISION");
            Revision revision = Nueva(original, e.Jefe, DecisionRevision.SolicitarNuevaGeneracion);
            await new RevisionRepository(preparacion).RegistrarAsync(revision, CancellationToken.None);
            preparacion.ChangeTracker.Clear();
            Horario uno = await ConstruirSustitutoAsync(preparacion, e, revision.Id, aula: null);
            Horario dos = await ConstruirSustitutoAsync(preparacion, e, revision.Id, aula: null);
            limpieza.Horarios.AddRange([uno.Id, dos.Id]);
            await using var db1 = new TimeblockDbContext(Opciones());
            await using var db2 = new TimeblockDbContext(Opciones());

            Exception?[] resultados = await Task.WhenAll(
                IntentarAsync(() => new RevisionRepository(db1).AgregarSustitutoAsync(uno, CancellationToken.None)),
                IntentarAsync(() => new RevisionRepository(db2).AgregarSustitutoAsync(dos, CancellationToken.None)));

            Assert.Equal(1, resultados.Count(r => r is null));
            Assert.Equal(1, resultados.Count(r => r is ProblemaRevisionException));
            await using var lectura = new TimeblockDbContext(Opciones());
            Assert.Equal(1, await lectura.Horarios.CountAsync(h => h.RevisionOrigenId == revision.Id));
            Assert.Equal(EstadoHorario.Rechazado, await EstadoAsync(original));
        }
        finally { await LimpiarAsync(limpieza); }
    }

    [PostgreSqlFact]
    public async Task LaBaseDeDatosProtegeLaIntegridadDeLaRevisionYSuHorarioSustituto()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();
        var limpieza = new Limpieza();
        try
        {
            Escenario e = await CrearEscenarioAsync(db);
            Guid original = await SembrarHorarioAsync(db, e, limpieza, "EN_REVISION");
            var repositorio = new RevisionRepository(db);
            Revision revision = Nueva(original, e.Jefe, DecisionRevision.SolicitarNuevaGeneracion);
            await repositorio.RegistrarAsync(revision, CancellationToken.None);

            // Una revisión registrada no se modifica ni se elimina.
            var modificar = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"REVISION\" SET \"observacionesRevision\" = 'otra' WHERE \"idRevision\" = {revision.Id}"));
            var eliminar = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"REVISION\" WHERE \"idRevision\" = {revision.Id}"));
            Assert.Equal("23514", modificar.SqlState);
            Assert.Equal("23514", eliminar.SqlState);

            // La revisión de origen debe existir y ser de una solicitud de nueva generación.
            Horario inexistente = await ConstruirSustitutoAsync(db, e, Guid.NewGuid(), aula: null);
            var sinOrigen = await Assert.ThrowsAsync<DbUpdateException>(
                () => new HorarioRepository(db).AgregarAsync(inexistente, CancellationToken.None));
            Assert.Equal("23514", Assert.IsType<PostgresException>(sinOrigen.InnerException).SqlState);
            db.ChangeTracker.Clear();

            // El original no puede pasar a RECHAZADO sin sustituto ni cambiar de estado a mano.
            var sinSustituto = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = 'RECHAZADO' WHERE \"idHorario\" = {original}"));
            Assert.Equal("23514", sinSustituto.SqlState);

            // Aprobar sin revisión aprobada tampoco se permite.
            Guid otro = await SembrarHorarioAsync(db, e, limpieza, "EN_REVISION");
            var sinRevision = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"HORARIO\" SET \"estadoHorario\" = 'APROBADO' WHERE \"idHorario\" = {otro}"));
            Assert.Equal("23514", sinRevision.SqlState);
        }
        finally { await LimpiarAsync(limpieza); }
    }

    private static async Task<Horario> ConstruirSustitutoAsync(TimeblockDbContext db, Escenario e, Guid revisionId, Guid? aula)
    {
        AutorizacionCoordinador autorizacion = await db.Autorizaciones.AsNoTracking()
            .SingleAsync(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.ProgramaId);
        Horario horario = Horario.CrearGenerado(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Periodo, e.ProgramaId, e.Coordinador, autorizacion,
            new ParametrosGeneracion(1, 1m, 0m, 0m, 0m, NivelComplejidad.Medio), revisionId);
        horario.AgregarBloque(e.Bloque, Fecha, aula is { } a ? new ProgramacionImparticion(Desde, Hasta, a) : null);
        return horario;
    }
}
