using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Bloques;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// Un bloque incluido en un horario conserva asignatura, tipo de actividad y
/// complejidad, también ante cambios simultáneos; la descripción puede
/// corregirse. Los datos se confirman para que las dos conexiones los vean,
/// así que llevan nombres únicos, se borran al terminar y no corren en paralelo
/// con el resto.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class BloquesUtilizadosIntegrationTests
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(10);

    private static string Conexion =>
        Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record Escenario(
        Guid Coordinador,
        Guid Asignatura,
        Guid OtraAsignatura,
        Guid Programa,
        Guid Bloque,
        DateOnly Fecha);

    public static TheoryData<string> CambiosDeClasificacion => new()
    {
        "tipo",
        "complejidad",
        "asignatura",
    };

    [PostgreSqlTheory]
    [MemberData(nameof(CambiosDeClasificacion))]
    public async Task CambiarClasificacion_DeUnBloqueEnHorario_EsConflictoYNoCambia(string cambio)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await GuardarHorarioAsync(e);

            Exception? error = await IntentarAsync(() => ActualizarAsync(Cambio(e, cambio)));

            Assert.IsType<ResourceConflictException>(error);
            await AssertClasificacionOriginalAsync(e);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task CambiarDescripcion_DeUnBloqueEnHorario_SeGuarda()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await GuardarHorarioAsync(e);

            await ActualizarAsync(e.Bloque, new ActualizarBloqueCommand(Descripcion: $"Corregida {e.Bloque:N}"));

            BloqueContenido bloque = await LeerBloqueAsync(e);
            Assert.Equal($"Corregida {e.Bloque:N}", bloque.Descripcion);
            await AssertClasificacionOriginalAsync(e);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task CambiarClasificacion_DeUnBloqueSinHorarios_SeGuarda()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await ActualizarAsync(e.Bloque, new ActualizarBloqueCommand(
                TipoActividad: TipoActividad.Laboratorio,
                NivelComplejidad: NivelComplejidad.Bajo,
                AsignaturaId: e.OtraAsignatura));

            BloqueContenido bloque = await LeerBloqueAsync(e);
            Assert.Equal(TipoActividad.Laboratorio, bloque.TipoActividad);
            Assert.Equal(NivelComplejidad.Bajo, bloque.NivelComplejidad);
            Assert.Equal(e.OtraAsignatura, bloque.AsignaturaId);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task UpdateDirectoEnSql_DeUnBloqueEnHorario_LoRechazaPostgreSql()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await GuardarHorarioAsync(e);
            await using var conexion = new NpgsqlConnection(Conexion);
            await conexion.OpenAsync();

            var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "BLOQUE_CONTENIDO" SET "nivelComplejidad" = 'BAJO' WHERE "idBloque" = '{e.Bloque}'"""));

            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.StartsWith("BLOQUE_UTILIZADO:", error.MessageText, StringComparison.Ordinal);
            await AssertClasificacionOriginalAsync(e);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// El horario se guarda sin confirmar; el cambio, que no lo ve al
    /// comprobarlo en la aplicación, queda esperando. Si el horario confirma,
    /// PostgreSQL rechaza el cambio; si se deshace, el cambio se guarda.
    /// </summary>
    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HorarioPrimeroYCambioSimultaneo_SoloCambiaSiElHorarioSeDeshace(bool confirmarHorario)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var dbHorario = new TimeblockDbContext(Opciones());
            Horario horario = await PrepararHorarioAsync(dbHorario, e);
            await using var transaccion = await dbHorario.Database.BeginTransactionAsync();
            await new HorarioRepository(dbHorario).AgregarAsync(horario, CancellationToken.None);

            await using var dbCambio = new TimeblockDbContext(Opciones());
            await dbCambio.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)dbCambio.Database.GetDbConnection()).ProcessID;
            Task<Exception?> cambio = IntentarAsync(() => new BloquesService(new BloqueRepository(dbCambio))
                .ActualizarAsync(
                    e.Bloque,
                    new ActualizarBloqueCommand(NivelComplejidad: NivelComplejidad.Bajo),
                    CancellationToken.None));
            await EsperarBloqueoAsync(pid, cambio);

            if (confirmarHorario)
            {
                await transaccion.CommitAsync();
            }
            else
            {
                await transaccion.RollbackAsync();
            }

            Exception? error = await cambio;
            BloqueContenido bloque = await LeerBloqueAsync(e);
            if (confirmarHorario)
            {
                Assert.IsType<ResourceConflictException>(error);
                Assert.Equal(NivelComplejidad.Medio, bloque.NivelComplejidad);
            }
            else
            {
                Assert.Null(error);
                Assert.Equal(NivelComplejidad.Bajo, bloque.NivelComplejidad);
            }
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// El cambio se guarda sin confirmar y el horario queda esperando: al
    /// confirmar el cambio, el horario se guarda con el bloque ya modificado,
    /// porque el cambio ocurrió antes de utilizarlo.
    /// </summary>
    [PostgreSqlFact]
    public async Task CambioPrimeroYHorarioSimultaneo_ElHorarioUsaElBloqueModificado()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var dbCambio = new TimeblockDbContext(Opciones());
            await using var transaccion = await dbCambio.Database.BeginTransactionAsync();
            await new BloquesService(new BloqueRepository(dbCambio)).ActualizarAsync(
                e.Bloque,
                new ActualizarBloqueCommand(NivelComplejidad: NivelComplejidad.Bajo),
                CancellationToken.None);

            await using var dbHorario = new TimeblockDbContext(Opciones());
            Horario horario = await PrepararHorarioAsync(dbHorario, e);
            await dbHorario.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)dbHorario.Database.GetDbConnection()).ProcessID;
            Task<Exception?> alta = IntentarAsync(
                () => new HorarioRepository(dbHorario).AgregarAsync(horario, CancellationToken.None));
            await EsperarBloqueoAsync(pid, alta);

            await transaccion.CommitAsync();

            Assert.Null(await alta);
            Assert.Equal(NivelComplejidad.Bajo, (await LeerBloqueAsync(e)).NivelComplejidad);

            Exception? error = await IntentarAsync(() => ActualizarAsync(e.Bloque,
                new ActualizarBloqueCommand(NivelComplejidad: NivelComplejidad.Alto)));
            Assert.IsType<ResourceConflictException>(error);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    private static (Guid Bloque, ActualizarBloqueCommand Comando) Cambio(Escenario e, string cambio) =>
        cambio switch
        {
            "tipo" => (e.Bloque, new ActualizarBloqueCommand(TipoActividad: TipoActividad.Laboratorio)),
            "complejidad" => (e.Bloque, new ActualizarBloqueCommand(NivelComplejidad: NivelComplejidad.Bajo)),
            "asignatura" => (e.Bloque, new ActualizarBloqueCommand(AsignaturaId: e.OtraAsignatura)),
            _ => throw new ArgumentOutOfRangeException(nameof(cambio)),
        };

    private static Task ActualizarAsync((Guid Bloque, ActualizarBloqueCommand Comando) cambio) =>
        ActualizarAsync(cambio.Bloque, cambio.Comando);

    private static async Task ActualizarAsync(Guid bloqueId, ActualizarBloqueCommand comando)
    {
        await using var db = new TimeblockDbContext(Opciones());
        await new BloquesService(new BloqueRepository(db)).ActualizarAsync(bloqueId, comando, CancellationToken.None);
    }

    private static async Task GuardarHorarioAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Horario horario = await PrepararHorarioAsync(db, e);
        await new HorarioRepository(db).AgregarAsync(horario, CancellationToken.None);
    }

    private static async Task<Horario> PrepararHorarioAsync(TimeblockDbContext db, Escenario e)
    {
        var repositorio = new HorarioRepository(db);
        AutorizacionCoordinador autorizacion = Assert.Single(
            await repositorio.ObtenerAutorizacionesAsync(e.Coordinador, e.Programa, CancellationToken.None));
        BloqueContenido bloque = Assert.Single(
            await repositorio.ObtenerBloquesAsync([e.Bloque], CancellationToken.None));

        Horario horario = Horario.Crear(
            Guid.NewGuid(), DateTimeOffset.UtcNow, "2026-2027", e.Programa, e.Coordinador, autorizacion);
        horario.AgregarBloque(bloque, e.Fecha);
        return horario;
    }

    private static async Task<BloqueContenido> LeerBloqueAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        return await db.Bloques.AsNoTracking().SingleAsync(bloque => bloque.Id == e.Bloque);
    }

    private static async Task AssertClasificacionOriginalAsync(Escenario e)
    {
        BloqueContenido bloque = await LeerBloqueAsync(e);
        Assert.Equal(TipoActividad.Practica, bloque.TipoActividad);
        Assert.Equal(NivelComplejidad.Medio, bloque.NivelComplejidad);
        Assert.Equal(e.Asignatura, bloque.AsignaturaId);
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

    private static async Task EjecutarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        await comando.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Espera a que la operación quede bloqueada por la otra transacción. Si
    /// termina antes, la prueba falla: la carrera no se habría producido.
    /// </summary>
    private static async Task EsperarBloqueoAsync(int pid, Task operacion)
    {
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

    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Conexion)
            .Options;

    /// <summary>
    /// Programa con dos asignaturas, un bloque práctico de complejidad media
    /// asociado a él, un coordinador autorizado a generar y una fecha lejana y
    /// aleatoria.
    /// </summary>
    private static async Task<Escenario> CrearEscenarioAsync()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();

        string sufijo = Guid.NewGuid().ToString("N");
        Guid coordinador = Guid.NewGuid();
        PersonaPersistenceRows filas = PersonaPersistenceMapper.ToRows(
            Persona.Crear(coordinador, $"Coordinador bloques {sufijo}", new PerfilCoordinador("Bloques")));
        db.Personas.Add(filas.Persona);
        db.Coordinadores.Add(filas.Coordinador!);

        Asignatura asignatura = Asignatura.Crear(Guid.NewGuid(), $"Usados A {sufijo}");
        Asignatura otra = Asignatura.Crear(Guid.NewGuid(), $"Usados B {sufijo}");
        ProgramaAcademico programa = ProgramaAcademico.Crear(Guid.NewGuid(), $"Usados P {sufijo}", "Plan 2026");
        programa.AsociarAsignatura(asignatura.Id);
        programa.AsociarAsignatura(otra.Id);
        db.Asignaturas.AddRange(asignatura, otra);
        db.Programas.Add(programa);
        db.Autorizaciones.Add(new AutorizacionCoordinador(
            coordinador, programa.Id, Hoy.AddDays(-30), null, puedeGenerar: true, puedeValidar: false));

        // RII03 debe ver la pertenencia antes de insertar BLOQUE_PROGRAMA.
        await db.SaveChangesAsync();

        BloqueContenido bloque = BloqueContenido.Crear(
            Guid.NewGuid(), $"Usado {sufijo}", TipoActividad.Practica,
            NivelComplejidad.Medio, asignatura.Id, coordinador);
        bloque.AsociarPrograma(programa);
        db.Bloques.Add(bloque);
        await db.SaveChangesAsync();

        DateOnly fecha = new DateOnly(3000, 1, 1).AddDays(Random.Shared.Next(0, 1_000_000));
        return new Escenario(coordinador, asignatura.Id, otra.Id, programa.Id, bloque.Id, fecha);
    }

    private static async Task LimpiarAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Guid[] horarios = await db.Horarios
            .Where(horario => horario.CoordinadorId == e.Coordinador)
            .Select(horario => horario.Id)
            .ToArrayAsync();
        Guid[] asignaturas = [e.Asignatura, e.OtraAsignatura];

        await db.BloquesEnHorario.Where(b => horarios.Contains(b.HorarioId)).ExecuteDeleteAsync();
        await db.Horarios.Where(horario => horarios.Contains(horario.Id)).ExecuteDeleteAsync();
        await db.BloquesProgramas.Where(relacion => relacion.BloqueId == e.Bloque).ExecuteDeleteAsync();
        await db.Bloques.Where(bloque => bloque.Id == e.Bloque).ExecuteDeleteAsync();
        await db.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador).ExecuteDeleteAsync();
        await db.ProgramasAsignaturas.Where(relacion => relacion.ProgramaId == e.Programa).ExecuteDeleteAsync();
        await db.Programas.Where(programa => programa.Id == e.Programa).ExecuteDeleteAsync();
        await db.Asignaturas.Where(asignatura => asignaturas.Contains(asignatura.Id)).ExecuteDeleteAsync();
        await db.Coordinadores.Where(c => c.IdCoordinador == e.Coordinador).ExecuteDeleteAsync();
        await db.Personas.Where(persona => persona.IdPersona == e.Coordinador).ExecuteDeleteAsync();
        await db.Fechas.Where(f => f.Fecha == e.Fecha).ExecuteDeleteAsync();
    }
}
