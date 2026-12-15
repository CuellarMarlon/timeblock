using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Asistencias;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Matriculas;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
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
    [PostgreSqlFact]
    public async Task Asistencia_RespetaVigenciaPorDiaYConservaLaAusenciaDeRegistro()
    {
        Escenario e = await CrearEscenarioAsync();
        e = e with { Horario = e.HorarioGenerado };
        Guid asignatura = Guid.NewGuid(), bloqueId = Guid.NewGuid(), aulaId = Guid.NewGuid();
        DateOnly fecha = new(2031, 3, 10);
        try
        {
            await CrearImparticionesAsync(e, asignatura, bloqueId, aulaId, fecha);
            DateTimeOffset alta = new(fecha.ToDateTime(new TimeOnly(14, 0)), TimeSpan.Zero);
            Assert.All(await AsignarAsync(e, e.Horario, alta, e.Estudiante, e.OtroEstudiante), r => Assert.True(r.Asignada, r.Motivo));

            await using var db = new TimeblockDbContext(Opciones());
            var repo = new AsistenciaRepository(db);
            var antes = await repo.ObtenerAsync(e.Estudiante, e.Horario, bloqueId, fecha, CancellationToken.None);
            Assert.NotNull(antes);
            Assert.Null(antes.Estado);
            var pagina = await repo.ListarPorImparticionAsync(e.Horario, bloqueId, fecha, PageRequest.Create(1, 1), CancellationToken.None);
            Assert.Equal(2, pagina.TotalItems);
            Assert.Null(Assert.Single(pagina.Items).Estado);

            DateTimeOffset ahora = DateTimeOffset.UtcNow;
            var creada = await repo.RegistrarAsync(e.Coordinador, e.Estudiante, e.Horario, bloqueId, fecha,
                EstadoAsistencia.Presente, ahora, CancellationToken.None);
            Assert.True(creada.Creada);
            DateTimeOffset fechaRegistroOriginal = creada.Asistencia.FechaRegistro;
            var repetida = await repo.RegistrarAsync(e.Coordinador, e.Estudiante, e.Horario, bloqueId, fecha,
                EstadoAsistencia.Presente, ahora.AddMinutes(1), CancellationToken.None);
            Assert.False(repetida.Creada);
            Assert.Equal(fechaRegistroOriginal, repetida.Asistencia.FechaRegistro);
            var cambiada = await repo.RegistrarAsync(e.Coordinador, e.Estudiante, e.Horario, bloqueId, fecha,
                EstadoAsistencia.AusenciaJustificada, ahora.AddMinutes(2), CancellationToken.None);
            Assert.Equal(EstadoAsistencia.AusenciaJustificada, cambiada.Asistencia.Estado);
            await Assert.ThrowsAsync<PostgresException>(() => db.Asistencias.Where(a => a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.EstudianteId, e.OtroEstudiante)));
            PostgresException borrarAsignacion = await Assert.ThrowsAsync<PostgresException>(() =>
                db.Asignaciones.Where(a => a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario).ExecuteDeleteAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, borrarAsignacion.SqlState);
            Assert.Null((await repo.ObtenerAsync(e.OtroEstudiante, e.Horario, bloqueId, fecha, CancellationToken.None))!.Estado);

            // El fin es exclusivo: una asignación que termina a medianoche no cubre ese nuevo día.
            var otra = await db.Asignaciones.SingleAsync(a => a.EstudianteId == e.OtroEstudiante && a.HorarioId == e.Horario);
            otra.Cerrar(new DateTimeOffset(fecha.AddDays(7).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
            await new AsignacionRepository(db).GuardarCambiosAsync(CancellationToken.None);
            DateTimeOffset instanteVacio = new(fecha.AddDays(7).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
            var vacia = AsignacionHorario.Crear(e.OtroEstudiante, e.Horario, instanteVacio);
            vacia.Cerrar(instanteVacio);
            db.Asignaciones.Add(vacia);
            await db.SaveChangesAsync();
            Assert.Null(await repo.ObtenerAsync(e.OtroEstudiante, e.Horario, bloqueId, fecha.AddDays(7), CancellationToken.None));
            await Assert.ThrowsAsync<ResourceConflictException>(() => repo.RegistrarAsync(e.Coordinador, e.OtroEstudiante,
                e.Horario, bloqueId, fecha.AddDays(7), EstadoAsistencia.Ausente, ahora, CancellationToken.None));

            // Cerrar antes del día registrado no puede invalidar el historial.
            var asignacion = await db.Asignaciones.SingleAsync(a => a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario);
            asignacion.Cerrar(alta);
            await Assert.ThrowsAsync<ResourceConflictException>(() => new AsignacionRepository(db).GuardarCambiosAsync(CancellationToken.None));
        }
        finally
        {
            await LimpiarDatosAsistenciaAsync(e, asignatura, bloqueId, aulaId);
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AsistenciaYCierreSimultaneos_NoInvalidanRII05(bool cerrarPrimero)
    {
        Escenario e = await CrearEscenarioAsync();
        e = e with { Horario = e.HorarioGenerado };
        Guid asignatura = Guid.NewGuid(), bloqueId = Guid.NewGuid(), aulaId = Guid.NewGuid();
        DateOnly fecha = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        DateTimeOffset alta = DateTimeOffset.UtcNow.AddMinutes(-1);
        try
        {
            await CrearImparticionesAsync(e, asignatura, bloqueId, aulaId, fecha);
            Assert.True(Assert.Single(await AsignarAsync(e, e.Horario, alta, e.Estudiante)).Asignada);
            await using var primera = new TimeblockDbContext(Opciones());
            await using var segunda = new TimeblockDbContext(Opciones());
            await using var transaccion = await primera.Database.BeginTransactionAsync();

            if (cerrarPrimero)
            {
                AsignacionHorario asignacion = await primera.Asignaciones.SingleAsync(a => a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario);
                asignacion.Cerrar(alta.AddSeconds(1));
                await new AsignacionRepository(primera).GuardarCambiosAsync(CancellationToken.None);
                Task<ResultadoAsistencia> registrar = EnConexionVigiladaAsync(segunda, () =>
                    new AsistenciaRepository(segunda).RegistrarAsync(e.Coordinador, e.Estudiante, e.Horario, bloqueId,
                        fecha, EstadoAsistencia.Presente, DateTimeOffset.UtcNow, CancellationToken.None));
                await EsperarBloqueoAsync(segunda, registrar);
                await transaccion.CommitAsync();
                await Assert.ThrowsAsync<ResourceConflictException>(() => registrar);
                Assert.Empty(await segunda.Asistencias.AsNoTracking().Where(a => a.HorarioId == e.Horario).ToListAsync());
            }
            else
            {
                await primera.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO "ASISTENCIA" ("idEstudiante", "idHorario", "idBloque", fecha, "estadoAsistencia", "fechaRegistro")
                    VALUES ({e.Estudiante}, {e.Horario}, {bloqueId}, {fecha}, 'PRESENTE', {DateTimeOffset.UtcNow})
                    """);
                AsignacionHorario asignacion = await segunda.Asignaciones.SingleAsync(a => a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario);
                asignacion.Cerrar(alta.AddSeconds(1));
                Task cerrar = EnConexionVigiladaAsync(segunda, async () =>
                {
                    await new AsignacionRepository(segunda).GuardarCambiosAsync(CancellationToken.None);
                    return true;
                });
                await EsperarBloqueoAsync(segunda, cerrar);
                await transaccion.CommitAsync();
                await Assert.ThrowsAsync<ResourceConflictException>(() => cerrar);
                await using var lectura = new TimeblockDbContext(Opciones());
                Assert.Single(await lectura.Asistencias.Where(a => a.HorarioId == e.Horario).ToListAsync());
                Assert.Null((await lectura.Asignaciones.SingleAsync(a => a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario)).FechaFinAsignacion);
            }
        }
        finally
        {
            await LimpiarDatosAsistenciaAsync(e, asignatura, bloqueId, aulaId);
            await LimpiarAsync(e);
        }
    }

    private static async Task LimpiarDatosAsistenciaAsync(Escenario e, Guid asignatura, Guid bloqueId, Guid aulaId)
    {
        await using var limpieza = new TimeblockDbContext(Opciones());
        await limpieza.Asistencias.Where(a => a.HorarioId == e.Horario).ExecuteDeleteAsync();
        await limpieza.Asignaciones.Where(a => a.HorarioId == e.Horario).ExecuteDeleteAsync();
        await limpieza.Database.ExecuteSqlRawAsync("ALTER TABLE \"REVISION\" DISABLE TRIGGER \"TR_REVISION_Inmutable\"");
        try
        {
            await limpieza.Revisiones.Where(r => r.HorarioId == e.Horario).ExecuteDeleteAsync();
        }
        finally
        {
            await limpieza.Database.ExecuteSqlRawAsync("ALTER TABLE \"REVISION\" ENABLE TRIGGER \"TR_REVISION_Inmutable\"");
        }
        await limpieza.Database.ExecuteSqlRawAsync("ALTER TABLE \"BLOQUE_EN_HORARIO\" DISABLE TRIGGER \"TR_BH_CongelarHorario\"");
        try
        {
            await limpieza.BloquesEnHorario.Where(b => b.HorarioId == e.Horario).ExecuteDeleteAsync();
        }
        finally
        {
            await limpieza.Database.ExecuteSqlRawAsync("ALTER TABLE \"BLOQUE_EN_HORARIO\" ENABLE TRIGGER \"TR_BH_CongelarHorario\"");
        }
        // Los horarios aprobados son inmutables; la limpieza elimina el horario
        // para no falsear la invariante de revisión.
        await limpieza.Horarios.Where(h => h.Id == e.Horario).ExecuteDeleteAsync();
        await limpieza.BloquesProgramas.Where(b => b.BloqueId == bloqueId).ExecuteDeleteAsync();
        await limpieza.Bloques.Where(b => b.Id == bloqueId).ExecuteDeleteAsync();
        await limpieza.ProgramasAsignaturas.Where(a => a.ProgramaId == e.Programa && a.AsignaturaId == asignatura).ExecuteDeleteAsync();
        await limpieza.Asignaturas.Where(a => a.Id == asignatura).ExecuteDeleteAsync();
        await limpieza.Aulas.Where(a => a.IdAula == aulaId).ExecuteDeleteAsync();
    }

    private static async Task CrearImparticionesAsync(Escenario e, Guid asignaturaId, Guid bloqueId, Guid aulaId, DateOnly fecha)
    {
        await using var db = new TimeblockDbContext(Opciones());
        var programa = await db.Programas.Include(p => p.Asignaturas).SingleAsync(p => p.Id == e.Programa);
        db.Asignaturas.Add(Asignatura.Crear(asignaturaId, $"Asistencia-{asignaturaId:N}"));
        programa.AsociarAsignatura(asignaturaId);
        db.Aulas.Add(new AulaRecord { IdAula = aulaId, Edificio = "Asistencia", Capacidad = 30 });
        await db.SaveChangesAsync();
        var bloque = BloqueContenido.Crear(bloqueId, $"Asistencia-{bloqueId:N}", TipoActividad.Teoria,
            NivelComplejidad.Medio, asignaturaId, e.Coordinador);
        bloque.AsociarPrograma(programa);
        db.Bloques.Add(bloque);
        await db.SaveChangesAsync();
        await db.Horarios.Where(h => h.Id == e.Horario).ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.Generado));
        db.ChangeTracker.Clear();
        Horario horario = await db.Horarios.Include(h => h.Bloques).SingleAsync(h => h.Id == e.Horario);
        horario.AgregarBloque(bloque, fecha, new ProgramacionImparticion(new TimeOnly(8, 0), new TimeOnly(9, 0), aulaId));
        horario.AgregarBloque(bloque, fecha.AddDays(7), new ProgramacionImparticion(new TimeOnly(8, 0), new TimeOnly(9, 0), aulaId));
        await db.SaveChangesAsync();
        await db.Horarios.Where(h => h.Id == e.Horario).ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.EnRevision));
        db.ChangeTracker.Clear();
        await new RevisionRepository(db).RegistrarAsync(
            Revision.Crear(Guid.NewGuid(), e.Horario, e.Jefe, DateTimeOffset.UtcNow, DecisionRevision.Aprobado, null, null),
            CancellationToken.None);
    }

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
            DateTimeOffset inicio = DateTimeOffset.UtcNow.AddMinutes(-1);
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
            AsignacionHorario asignacion = await lectura.Asignaciones.SingleAsync(
                a => a.HorarioId == e.Horario && a.EstudianteId == e.Estudiante);
            Assert.Equal(primerCierre.Ticks - primerCierre.Ticks % 10, asignacion.FechaFinAsignacion!.Value.Ticks);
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
