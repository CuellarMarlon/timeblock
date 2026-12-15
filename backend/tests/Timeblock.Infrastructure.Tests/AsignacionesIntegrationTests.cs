using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Matriculas;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// HORARIO_ESTUDIANTE en PostgreSQL: RII08, matrícula, estado del horario y
/// desmatriculación con asignaciones activas, también ante transacciones
/// simultáneas. Los datos se confirman para que las dos conexiones los vean,
/// así que llevan nombres únicos, se borran al terminar y no corren en
/// paralelo con el resto.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class AsignacionesIntegrationTests
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(10);

    private static string Conexion =>
        Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;

    private static DateTimeOffset Ahora => DateTimeOffset.UtcNow;

    private sealed record Escenario(
        Guid Coordinador,
        Guid Programa,
        Guid Estudiante,
        Guid OtroEstudiante,
        Guid Horario,
        Guid OtroHorario,
        Guid HorarioOtroPeriodo,
        Guid HorarioGenerado,
        Guid Jefe);

    [PostgreSqlFact]
    public async Task AsignarCerrarYListar_SeGuardaConElHistorial()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            IReadOnlyList<ResultadoAsignacion> resultados =
                await AsignarAsync(e, e.Horario, Ahora, e.Estudiante, e.OtroEstudiante);
            Assert.All(resultados, r => Assert.True(r.Asignada, r.Motivo));

            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await Servicio(db, Ahora).CerrarAsync(
                    e.Horario, e.OtroEstudiante, new CerrarAsignacionCommand(e.Coordinador), CancellationToken.None);
            }

            await using var lectura = new TimeblockDbContext(Opciones());
            var vigentes = await Servicio(lectura, Ahora).ListarPorHorarioAsync(
                e.Horario, true, null, null, CancellationToken.None);
            var historial = await Servicio(lectura, Ahora).ListarPorEstudianteAsync(
                e.OtroEstudiante, null, null, null, CancellationToken.None);

            Assert.Equal(e.Estudiante, Assert.Single(vigentes.Items).Asignacion.EstudianteId);
            AsignacionDetalle cerrada = Assert.Single(historial.Items);
            Assert.NotNull(cerrada.Asignacion.FechaFinAsignacion);
            Assert.Equal(e.Programa, cerrada.ProgramaId);
            Assert.Equal("2026-2027", cerrada.PeriodoAcademico);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task ListarPorEstudiante_ConCoordinador_SoloIncluyeProgramasQueAtiendeEseDia()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Assert.True(Assert.Single(await AsignarAsync(e, e.Horario, Ahora, e.Estudiante)).Asignada);
            DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);

            await using var db = new TimeblockDbContext(Opciones());
            AsignacionesService servicio = Servicio(db, Ahora);
            Task<PagedResult<AsignacionDetalle>> Listar(Guid coordinador, DateOnly fecha) =>
                servicio.ListarPorEstudianteAsync(
                    e.Estudiante, null, null, null, CancellationToken.None, coordinador, fecha);

            Assert.Equal(e.Horario, Assert.Single((await Listar(e.Coordinador, hoy)).Items).Asignacion.HorarioId);
            Assert.Empty((await Listar(Guid.NewGuid(), hoy)).Items);
            Assert.Empty((await Listar(e.Coordinador, hoy.AddDays(-31))).Items);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Asignar_OtroHorarioDelMismoPeriodo_SoloTrasCerrarElAnterior()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            DateTimeOffset inicio = Ahora;
            await AsignarAsync(e, e.Horario, inicio, e.Estudiante);

            ResultadoAsignacion solapada = Assert.Single(
                await AsignarAsync(e, e.OtroHorario, inicio.AddSeconds(1), e.Estudiante));
            ResultadoAsignacion otroPeriodo = Assert.Single(
                await AsignarAsync(e, e.HorarioOtroPeriodo, inicio.AddSeconds(1), e.Estudiante));

            DateTimeOffset cambio = inicio.AddSeconds(2);
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await Servicio(db, cambio).CerrarAsync(
                    e.Horario, e.Estudiante, new CerrarAsignacionCommand(e.Coordinador), CancellationToken.None);
            }

            ResultadoAsignacion contigua = Assert.Single(
                await AsignarAsync(e, e.OtroHorario, cambio, e.Estudiante));

            Assert.Equal(AsignacionesService.MotivoOtroHorarioVigente, solapada.Motivo);
            Assert.True(otroPeriodo.Asignada, otroPeriodo.Motivo);
            Assert.True(contigua.Asignada, contigua.Motivo);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    public static TheoryData<string, string> InsercionesInvalidas => new()
    {
        { "rii08", "RII08: " },
        { "noAprobado", "ASIGNACION_HORARIO: Solo pueden asignarse horarios aprobados." },
        { "noMatriculado", "ASIGNACION_HORARIO: El estudiante no está matriculado" },
        { "mismoHorario", "ASIGNACION_HORARIO: El estudiante ya tiene asignado este horario." },
    };

    [PostgreSqlTheory]
    [MemberData(nameof(InsercionesInvalidas))]
    public async Task InsertDirectoEnSql_QueIncumpleLasReglas_LoRechazaPostgreSql(string caso, string mensaje)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var conexion = new NpgsqlConnection(Conexion);
            await conexion.OpenAsync();
            await InsertarAsync(conexion, e.Estudiante, e.Horario, "now() - interval '1 day'");
            if (caso == "noMatriculado")
            {
                await EjecutarAsync(conexion,
                    $"""DELETE FROM "MATRICULA" WHERE "idEstudiante" = '{e.OtroEstudiante}'""");
            }

            (Guid estudiante, Guid horario) = caso switch
            {
                "rii08" => (e.Estudiante, e.OtroHorario),
                "noAprobado" => (e.OtroEstudiante, e.HorarioGenerado),
                "noMatriculado" => (e.OtroEstudiante, e.Horario),
                _ => (e.Estudiante, e.Horario),
            };
            var error = await Assert.ThrowsAsync<PostgresException>(
                () => InsertarAsync(conexion, estudiante, horario, "now()"));

            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.StartsWith(mensaje, error.MessageText, StringComparison.Ordinal);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Desmatricular_ConAsignacionActiva_EsConflictoYTrasCerrarlaSePermite()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await AsignarAsync(e, e.Horario, Ahora, e.Estudiante);

            Exception? conActiva = await IntentarAsync(() => DesmatricularAsync(e));
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await Servicio(db, Ahora).CerrarAsync(
                    e.Horario, e.Estudiante, new CerrarAsignacionCommand(e.Coordinador), CancellationToken.None);
            }

            Exception? trasCerrar = await IntentarAsync(() => DesmatricularAsync(e));

            Assert.IsType<ResourceConflictException>(conActiva);
            Assert.Null(trasCerrar);
            Assert.Equal(1, await ContarAsignacionesAsync(e.Estudiante));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task AsignacionCerradaTrasDesmatricular_NoPuedeReabrirseConSql()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await AsignarAsync(e, e.Horario, Ahora, e.Estudiante);
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await Servicio(db, Ahora).CerrarAsync(
                    e.Horario, e.Estudiante, new CerrarAsignacionCommand(e.Coordinador), CancellationToken.None);
            }

            await DesmatricularAsync(e);

            await using var conexion = new NpgsqlConnection(Conexion);
            await conexion.OpenAsync();
            PostgresException error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, $"""
                UPDATE "HORARIO_ESTUDIANTE" SET "fechaFinAsignacion" = NULL
                WHERE "idEstudiante" = '{e.Estudiante}' AND "idHorario" = '{e.Horario}'
                """));

            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.StartsWith("ASIGNACION_HORARIO: La asignación ya está cerrada.", error.MessageText,
                StringComparison.Ordinal);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task CierresSimultaneos_SoloElPrimeroConservaLaFechaDeCierre()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            DateTimeOffset inicio = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);
            DateTimeOffset primerCierre = inicio.AddMinutes(1);
            await AsignarAsync(e, e.Horario, inicio, e.Estudiante);

            await using var db1 = new TimeblockDbContext(Opciones());
            await using var transaccion = await db1.Database.BeginTransactionAsync();
            await Servicio(db1, primerCierre).CerrarAsync(
                e.Horario, e.Estudiante, new CerrarAsignacionCommand(e.Coordinador), CancellationToken.None);

            await using var db2 = new TimeblockDbContext(Opciones());
            Task<Exception?> segundoCierre = EnConexionVigiladaAsync(db2, () => IntentarAsync(() =>
                Servicio(db2, inicio.AddMinutes(2)).CerrarAsync(
                    e.Horario, e.Estudiante, new CerrarAsignacionCommand(e.Coordinador), CancellationToken.None)));
            await EsperarBloqueoAsync(db2, segundoCierre);

            await transaccion.CommitAsync();

            Exception? error = await segundoCierre;
            Assert.IsType<ResourceConflictException>(error);
            await using var lectura = new TimeblockDbContext(Opciones());
            AsignacionHorario asignacion = Assert.Single(lectura.Asignaciones);
            Assert.Equal(primerCierre, asignacion.FechaFinAsignacion);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// Dos asignaciones del mismo estudiante a horarios distintos del mismo
    /// programa y período: la segunda espera a la primera. Si la primera
    /// confirma, la segunda se rechaza por RII08; si se deshace, se guarda.
    /// </summary>
    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AsignacionesSimultaneas_SoloUnaQuedaVigente(bool confirmarPrimera)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db1 = new TimeblockDbContext(Opciones());
            await using var transaccion = await db1.Database.BeginTransactionAsync();
            Assert.True(Assert.Single(await Servicio(db1, Ahora).AsignarAsync(
                e.Horario, new AsignarHorarioCommand(e.Coordinador, [e.Estudiante]), CancellationToken.None)).Asignada);

            await using var db2 = new TimeblockDbContext(Opciones());
            Task<IReadOnlyList<ResultadoAsignacion>> segunda = EnConexionVigiladaAsync(db2, () =>
                Servicio(db2, Ahora).AsignarAsync(
                    e.OtroHorario, new AsignarHorarioCommand(e.Coordinador, [e.Estudiante]), CancellationToken.None));
            await EsperarBloqueoAsync(db2, segunda);

            await TerminarAsync(transaccion, confirmarPrimera);

            ResultadoAsignacion resultado = Assert.Single(await segunda);
            if (confirmarPrimera)
            {
                Assert.False(resultado.Asignada);
                Assert.Equal(AsignacionesService.MotivoOtroHorarioVigente, resultado.Motivo);
            }
            else
            {
                Assert.True(resultado.Asignada, resultado.Motivo);
            }

            Assert.Equal(1, await ContarAsignacionesAsync(e.Estudiante));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// La asignación queda sin confirmar y la desmatriculación espera. Si la
    /// asignación confirma, la baja se rechaza; si se deshace, se realiza.
    /// </summary>
    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AsignacionPrimeroYDesmatriculacionSimultanea(bool confirmarAsignacion)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db1 = new TimeblockDbContext(Opciones());
            await using var transaccion = await db1.Database.BeginTransactionAsync();
            await Servicio(db1, Ahora).AsignarAsync(
                e.Horario, new AsignarHorarioCommand(e.Coordinador, [e.Estudiante]), CancellationToken.None);

            await using var db2 = new TimeblockDbContext(Opciones());
            Task<Exception?> baja = EnConexionVigiladaAsync(db2, () => IntentarAsync(() =>
                new MatriculasService(new MatriculaRepository(db2))
                    .DesmatricularAsync(e.Programa, e.Estudiante, CancellationToken.None)));
            await EsperarBloqueoAsync(db2, baja);

            await TerminarAsync(transaccion, confirmarAsignacion);

            Exception? error = await baja;
            if (confirmarAsignacion)
            {
                Assert.IsType<ResourceConflictException>(error);
            }
            else
            {
                Assert.Null(error);
            }
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// La desmatriculación queda sin confirmar y la asignación espera: al
    /// confirmarse la baja, PostgreSQL rechaza la asignación.
    /// </summary>
    [PostgreSqlFact]
    public async Task DesmatriculacionPrimeroYAsignacionSimultanea_LaAsignacionSeRechaza()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db1 = new TimeblockDbContext(Opciones());
            await using var transaccion = await db1.Database.BeginTransactionAsync();
            await new MatriculasService(new MatriculaRepository(db1))
                .DesmatricularAsync(e.Programa, e.Estudiante, CancellationToken.None);

            await using var db2 = new TimeblockDbContext(Opciones());
            Task<IReadOnlyList<ResultadoAsignacion>> asignacion = EnConexionVigiladaAsync(db2, () =>
                Servicio(db2, Ahora).AsignarAsync(
                    e.Horario, new AsignarHorarioCommand(e.Coordinador, [e.Estudiante]), CancellationToken.None));
            await EsperarBloqueoAsync(db2, asignacion);

            await transaccion.CommitAsync();

            ResultadoAsignacion resultado = Assert.Single(await asignacion);
            Assert.False(resultado.Asignada);
            Assert.Equal(AsignacionesService.MotivoNoMatriculado, resultado.Motivo);
            Assert.Equal(0, await ContarAsignacionesAsync(e.Estudiante));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    private static AsignacionesService Servicio(TimeblockDbContext db, DateTimeOffset ahora) =>
        new(new AsignacionRepository(db), new RelojFijoInfra(ahora));

    private static async Task<IReadOnlyList<ResultadoAsignacion>> AsignarAsync(
        Escenario e,
        Guid horario,
        DateTimeOffset ahora,
        params Guid[] estudiantes)
    {
        await using var db = new TimeblockDbContext(Opciones());
        return await Servicio(db, ahora).AsignarAsync(
            horario, new AsignarHorarioCommand(e.Coordinador, estudiantes), CancellationToken.None);
    }

    private static async Task DesmatricularAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        await new MatriculasService(new MatriculaRepository(db))
            .DesmatricularAsync(e.Programa, e.Estudiante, CancellationToken.None);
    }

    private static Task TerminarAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion, bool confirmar) =>
        confirmar ? transaccion.CommitAsync() : transaccion.RollbackAsync();

    /// <summary>Abre la conexión antes de lanzar la operación, para poder vigilarla.</summary>
    private static Task<T> EnConexionVigiladaAsync<T>(TimeblockDbContext db, Func<Task<T>> operacion)
    {
        db.Database.OpenConnection();
        return operacion();
    }

    /// <summary>
    /// Espera a que la operación quede bloqueada por la otra transacción. Si
    /// termina antes, la prueba falla: la carrera no se habría producido.
    /// </summary>
    private static async Task EsperarBloqueoAsync(TimeblockDbContext db, Task operacion)
    {
        int pid = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        await using var monitor = new NpgsqlConnection(Conexion);
        await monitor.OpenAsync();
        DateTime limite = DateTime.UtcNow + EsperaMaxima;

        while (true)
        {
            if (operacion.IsCompleted)
            {
                throw new InvalidOperationException(
                    "La operación terminó sin esperar a la otra transacción.", operacion.Exception);
            }

            await using var comando = new NpgsqlCommand(
                $"SELECT count(*) FROM pg_stat_activity WHERE pid = {pid} AND wait_event_type = 'Lock'",
                monitor);
            if (Convert.ToInt64(await comando.ExecuteScalarAsync()) > 0)
            {
                return;
            }

            if (DateTime.UtcNow > limite)
            {
                throw new TimeoutException("La operación no quedó bloqueada.");
            }

            await Task.Delay(20);
        }
    }

    private static async Task<Exception?> IntentarAsync(Func<Task> accion)
    {
        try
        {
            await accion();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    private static Task InsertarAsync(NpgsqlConnection conexion, Guid estudiante, Guid horario, string fecha) =>
        EjecutarAsync(conexion, $"""
            INSERT INTO "HORARIO_ESTUDIANTE" ("idEstudiante", "idHorario", "fechaAsignacion")
            VALUES ('{estudiante}', '{horario}', {fecha})
            """);

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    private static async Task<long> ContarAsignacionesAsync(Guid estudiante)
    {
        await using var db = new TimeblockDbContext(Opciones());
        return await db.Asignaciones.LongCountAsync(a => a.EstudianteId == estudiante);
    }

    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Conexion)
            .Options;

    /// <summary>
    /// Programa con un coordinador autorizado, dos estudiantes matriculados,
    /// dos horarios aprobados del mismo período, uno aprobado de otro período y
    /// uno generado.
    /// </summary>
    private static async Task<Escenario> CrearEscenarioAsync()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();

        string sufijo = Guid.NewGuid().ToString("N");
        Guid coordinador = Guid.NewGuid();
        PersonaPersistenceRows filasCoordinador = PersonaPersistenceMapper.ToRows(
            Persona.Crear(coordinador, $"Coordinador asignaciones {sufijo}", new PerfilCoordinador("Asignaciones")));
        db.Personas.Add(filasCoordinador.Persona);
        db.Coordinadores.Add(filasCoordinador.Coordinador!);
        Guid jefe = Guid.NewGuid();
        PersonaPersistenceRows filasJefe = PersonaPersistenceMapper.ToRows(
            Persona.Crear(jefe, $"Jefe asignaciones {sufijo}", new PerfilJefeDepartamento()));
        db.Personas.Add(filasJefe.Persona);
        db.JefesDepartamento.Add(filasJefe.JefeDepartamento!);

        var programa = Domain.Catalogo.ProgramaAcademico.Crear(Guid.NewGuid(), $"Asignaciones {sufijo}", "Plan 2026");
        db.Programas.Add(programa);
        var autorizacion = new AutorizacionCoordinador(
            coordinador, programa.Id, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30), null,
            puedeGenerar: true, puedeValidar: true);
        db.Autorizaciones.Add(autorizacion);
        await db.SaveChangesAsync();

        Guid[] estudiantes = [Guid.NewGuid(), Guid.NewGuid()];
        foreach (Guid estudiante in estudiantes)
        {
            PersonaPersistenceRows filas = PersonaPersistenceMapper.ToRows(Persona.Crear(
                estudiante, $"Estudiante {estudiante:N}", new PerfilEstudiante(20, "C311", coordinador)));
            db.Personas.Add(filas.Persona);
            db.Estudiantes.Add(filas.Estudiante!);
        }

        await db.SaveChangesAsync();
        db.Matriculas.AddRange(estudiantes.Select(estudiante =>
            new Domain.Matriculas.Matricula(estudiante, programa.Id)));

        Horario NuevoHorario(string periodo) => Horario.Crear(
            Guid.NewGuid(), DateTimeOffset.UtcNow, periodo, programa.Id, coordinador, autorizacion);
        Horario[] horarios = [NuevoHorario("2026-2027"), NuevoHorario("2026-2027"), NuevoHorario("2027-2028"), NuevoHorario("2026-2027")];
        db.Horarios.AddRange(horarios);
        await db.SaveChangesAsync();

        // Solo se llega a APROBADO con la revisión del jefe (M6-14). La llegada a
        // EN_REVISION se toma como atajo: la validación se prueba en M6-13.
        Guid[] aprobados = horarios.Take(3).Select(h => h.Id).ToArray();
        await db.Database.ExecuteSqlAsync(
            $"""UPDATE "HORARIO" SET "estadoHorario" = 'EN_REVISION' WHERE "idHorario" = ANY({aprobados})""");
        db.ChangeTracker.Clear();
        var revisiones = new RevisionRepository(db);
        foreach (Guid horario in aprobados)
        {
            await revisiones.RegistrarAsync(
                Revision.Crear(Guid.NewGuid(), horario, jefe, DateTimeOffset.UtcNow, DecisionRevision.Aprobado, null, null),
                CancellationToken.None);
        }

        return new Escenario(
            coordinador, programa.Id, estudiantes[0], estudiantes[1],
            horarios[0].Id, horarios[1].Id, horarios[2].Id, horarios[3].Id, jefe);
    }

    private static async Task LimpiarAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Guid[] estudiantes = [e.Estudiante, e.OtroEstudiante];
        Guid[] personas = [e.Estudiante, e.OtroEstudiante, e.Coordinador, e.Jefe];

        await db.Asignaciones.Where(a => estudiantes.Contains(a.EstudianteId)).ExecuteDeleteAsync();
        // Las revisiones son inmutables: la limpieza apaga su disparador un momento.
        await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "REVISION" DISABLE TRIGGER "TR_REVISION_Inmutable" """);
        try
        {
            await db.Database.ExecuteSqlAsync($"""DELETE FROM "REVISION" WHERE "idJefeDepto" = {e.Jefe}""");
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "REVISION" ENABLE TRIGGER "TR_REVISION_Inmutable" """);
        }
        await db.Horarios.Where(h => h.ProgramaId == e.Programa).ExecuteDeleteAsync();
        await db.Matriculas.Where(m => m.ProgramaId == e.Programa).ExecuteDeleteAsync();
        await db.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador).ExecuteDeleteAsync();
        await db.Estudiantes.Where(x => estudiantes.Contains(x.IdEstudiante)).ExecuteDeleteAsync();
        await db.Coordinadores.Where(c => c.IdCoordinador == e.Coordinador).ExecuteDeleteAsync();
        await db.JefesDepartamento.Where(j => j.IdJefeDepartamento == e.Jefe).ExecuteDeleteAsync();
        await db.Personas.Where(p => personas.Contains(p.IdPersona)).ExecuteDeleteAsync();
        await db.Programas.Where(p => p.Id == e.Programa).ExecuteDeleteAsync();
    }

    private sealed class RelojFijoInfra(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
