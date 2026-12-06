using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Personas;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;

namespace Timeblock.Infrastructure.Tests;

public sealed class CambioAutorizacionIntegrationTests
{
    [PostgreSqlFact]
    public async Task CambiarPermiso_ConservaElHorarioYAplicaNuevaVigenciaDesdeManana()
    {
        await using var db = CrearContexto();
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var escenario = await CrearEscenarioAsync(db, hoy, null);
        Horario horario = Horario.Crear(Guid.NewGuid(), HoraUtc(hoy), "2026", escenario.ProgramaId,
            escenario.CoordinadorId, escenario.Autorizacion);
        db.Horarios.Add(horario);
        await db.SaveChangesAsync();

        var servicio = Servicio(db, hoy);
        AutorizacionCoordinador nueva = await servicio.ActualizarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, escenario.Inicio, null, false, true, CancellationToken.None);
        db.ChangeTracker.Clear();

        var periodos = await db.Autorizaciones.AsNoTracking()
            .Where(a => a.CoordinadorId == escenario.CoordinadorId && a.ProgramaId == escenario.ProgramaId)
            .OrderBy(a => a.FechaInicio).ToListAsync();
        Assert.Equal(2, periodos.Count);
        Assert.Equal(hoy, periodos[0].FechaFin);
        Assert.True(periodos[0].PermiteGenerarEn(hoy));
        Assert.True(periodos[0].PermiteValidarEn(hoy));
        Assert.Equal(hoy.AddDays(1), nueva.FechaInicio);
        Assert.False(periodos[1].PermiteGenerarEn(hoy.AddDays(1)));
        Assert.True(periodos[1].PermiteValidarEn(hoy.AddDays(1)));
        Assert.Equal(escenario.Inicio, (await db.Horarios.AsNoTracking().SingleAsync(h => h.Id == horario.Id)).FechaInicioAutorizacion);

        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task PeriodosConsecutivos_SePermitenPeroLosSuperpuestosSeRechazan()
    {
        await using var db = CrearContexto();
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var escenario = await CrearEscenarioAsync(db, hoy, hoy);
        var servicio = Servicio(db, hoy);

        await servicio.CrearAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
            hoy.AddDays(1), hoy.AddDays(10), false, false, CancellationToken.None);
        var acceso = new AccesoRepository(db);
        Assert.True(await acceso.AtiendeProgramaAsync(escenario.CoordinadorId, escenario.ProgramaId, hoy.AddDays(1), CancellationToken.None));

        await transaccion.CreateSavepointAsync("antes_solape");
        await Assert.ThrowsAsync<ResourceConflictException>(() => servicio.CrearAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, hoy.AddDays(10), hoy.AddDays(12), true, false, CancellationToken.None));
        await transaccion.RollbackToSavepointAsync("antes_solape");
        await servicio.CrearAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
            hoy.AddDays(11), hoy.AddDays(12), true, false, CancellationToken.None);
        Assert.Equal(3, await db.Autorizaciones.CountAsync(a => a.CoordinadorId == escenario.CoordinadorId));
        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task CambioQueSeCruzaConPeriodoFuturo_RevierteElCierreAnterior()
    {
        await using var db = CrearContexto();
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var escenario = await CrearEscenarioAsync(db, hoy, hoy.AddDays(2));
        var servicio = Servicio(db, hoy);
        await servicio.CrearAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
            hoy.AddDays(3), null, true, false, CancellationToken.None);

        await Assert.ThrowsAsync<ResourceConflictException>(() => servicio.ActualizarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, escenario.Inicio, null, false, true, CancellationToken.None));
        db.ChangeTracker.Clear();

        var periodos = await db.Autorizaciones.AsNoTracking()
            .Where(a => a.CoordinadorId == escenario.CoordinadorId && a.ProgramaId == escenario.ProgramaId)
            .OrderBy(a => a.FechaInicio).ToListAsync();
        Assert.Equal(2, periodos.Count);
        Assert.Equal(hoy.AddDays(2), periodos[0].FechaFin);
        Assert.True(periodos[0].PuedeGenerar);
        Assert.Equal(hoy.AddDays(3), periodos[1].FechaInicio);
        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task NoSePuedeEliminarVigente_PeroPuedeCerrarseHastaHoy()
    {
        await using var db = CrearContexto();
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var escenario = await CrearEscenarioAsync(db, hoy, null);
        var servicio = Servicio(db, hoy);

        await Assert.ThrowsAsync<ResourceConflictException>(() => servicio.EliminarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, escenario.Inicio, CancellationToken.None));
        await servicio.ActualizarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, escenario.Inicio, hoy, true, true, CancellationToken.None);

        var acceso = new AccesoRepository(db);
        Assert.True(await acceso.AtiendeProgramaAsync(escenario.CoordinadorId, escenario.ProgramaId, hoy, CancellationToken.None));
        Assert.False(await acceso.AtiendeProgramaAsync(escenario.CoordinadorId, escenario.ProgramaId, hoy.AddDays(1), CancellationToken.None));
        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task CambioRepetido_ExigeEditarElPeriodoFuturoSinAlterarElActual()
    {
        await using var db = CrearContexto();
        await db.Database.MigrateAsync();
        await using var transaccion = await db.Database.BeginTransactionAsync();
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var escenario = await CrearEscenarioAsync(db, hoy, null);
        var servicio = Servicio(db, hoy);

        AutorizacionCoordinador programada = await servicio.ActualizarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, escenario.Inicio, null, false, true, CancellationToken.None);
        await Assert.ThrowsAsync<ResourceConflictException>(() => servicio.ActualizarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, escenario.Inicio, null, false, false, CancellationToken.None));
        await servicio.ActualizarAutorizacionAsync(
            escenario.CoordinadorId, escenario.ProgramaId, programada.FechaInicio, null, false, false, CancellationToken.None);
        db.ChangeTracker.Clear();

        var periodos = await db.Autorizaciones.AsNoTracking().Where(a => a.CoordinadorId == escenario.CoordinadorId)
            .OrderBy(a => a.FechaInicio).ToListAsync();
        Assert.Equal(2, periodos.Count);
        Assert.True(periodos[0].PuedeGenerar);
        Assert.True(periodos[0].PuedeValidar);
        Assert.False(periodos[1].PuedeGenerar);
        Assert.False(periodos[1].PuedeValidar);
        await transaccion.RollbackAsync();
    }

    [PostgreSqlFact]
    public async Task AltasSuperpuestasSimultaneas_SoloUnaSeConfirma()
    {
        DateOnly fechaBase = new DateOnly(3000, 1, 1).AddDays(Random.Shared.Next(0, 900_000));
        DateOnly[] fechas = [fechaBase, fechaBase.AddDays(5), fechaBase.AddDays(10), fechaBase.AddDays(15)];
        Guid coordinadorId = Guid.NewGuid(), programaId = Guid.NewGuid();
        await using (var preparacion = CrearContexto())
        {
            await preparacion.Database.MigrateAsync();
            preparacion.Personas.Add(new PersonaRecord { IdPersona = coordinadorId, NombrePersona = "Coordinador concurrente" });
            preparacion.Coordinadores.Add(new CoordinadorPerfilRecord { IdCoordinador = coordinadorId, Especialidad = "Sistemas" });
            preparacion.Programas.Add(ProgramaAcademico.Crear(programaId, "Programa concurrente", "Plan"));
            await preparacion.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "FECHA" ("fecha")
                VALUES ({fechas[0]}), ({fechas[1]}), ({fechas[2]}), ({fechas[3]})
                ON CONFLICT ("fecha") DO NOTHING
                """);
            await preparacion.SaveChangesAsync();
        }

        try
        {
            await using var primero = CrearContexto();
            await using var segundo = CrearContexto();
            await using var transaccion = await primero.Database.BeginTransactionAsync();
            await new PersonaRepository(primero).AgregarAutorizacionAsync(
                new AutorizacionCoordinador(coordinadorId, programaId, fechas[0], fechas[2], true, false), CancellationToken.None);

            await segundo.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)segundo.Database.GetDbConnection()).ProcessID;
            Task guardar = new PersonaRepository(segundo).AgregarAutorizacionAsync(
                new AutorizacionCoordinador(coordinadorId, programaId, fechas[1], fechas[3], false, true), CancellationToken.None);

            await using var monitor = new NpgsqlConnection(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION"));
            await monitor.OpenAsync();
            DateTime limite = DateTime.UtcNow.AddSeconds(10);
            bool bloqueada = false;
            while (!guardar.IsCompleted && DateTime.UtcNow < limite)
            {
                await using var consulta = new NpgsqlCommand(
                    "SELECT wait_event_type = 'Lock' FROM pg_stat_activity WHERE pid = @pid", monitor);
                consulta.Parameters.AddWithValue("pid", pid);
                bloqueada = await consulta.ExecuteScalarAsync() is true;
                if (bloqueada) break;
                await Task.Delay(20);
            }

            Assert.True(bloqueada, "La segunda autorización debía esperar a la primera.");
            await transaccion.CommitAsync();
            await Assert.ThrowsAsync<ResourceConflictException>(() => guardar);
            Assert.Equal(1, await primero.Autorizaciones.AsNoTracking().CountAsync(a => a.CoordinadorId == coordinadorId));
        }
        finally
        {
            await using var limpieza = CrearContexto();
            await limpieza.Autorizaciones.Where(a => a.CoordinadorId == coordinadorId).ExecuteDeleteAsync();
            await limpieza.Coordinadores.Where(c => c.IdCoordinador == coordinadorId).ExecuteDeleteAsync();
            await limpieza.Personas.Where(p => p.IdPersona == coordinadorId).ExecuteDeleteAsync();
            await limpieza.Programas.Where(p => p.Id == programaId).ExecuteDeleteAsync();
            await limpieza.Fechas.Where(f => fechas.Contains(f.Fecha)).ExecuteDeleteAsync();
        }
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CambioYGeneracionSimultaneos_ConservanPermisoDeHoy(bool cambiarPrimero)
    {
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        Escenario escenario;
        await using (var preparacion = CrearContexto())
        {
            await preparacion.Database.MigrateAsync();
            escenario = await CrearEscenarioAsync(preparacion, hoy, null);
            await preparacion.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "FECHA" ("fecha") VALUES ({hoy}), ({hoy.AddDays(1)})
                ON CONFLICT ("fecha") DO NOTHING
                """);
        }

        try
        {
            await using var primero = CrearContexto();
            await using var segundo = CrearContexto();
            await using var transaccion = await primero.Database.BeginTransactionAsync();
            Guid horarioId = Guid.NewGuid();
            Horario horario = Horario.Crear(horarioId, HoraUtc(hoy), "2026", escenario.ProgramaId,
                escenario.CoordinadorId, escenario.Autorizacion);

            if (cambiarPrimero)
                await Servicio(primero, hoy).ActualizarAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
                    escenario.Inicio, null, false, true, CancellationToken.None);
            else
                await new HorarioRepository(primero).AgregarAsync(horario, CancellationToken.None);

            await segundo.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)segundo.Database.GetDbConnection()).ProcessID;
            Task segundaOperacion = cambiarPrimero
                ? new HorarioRepository(segundo).AgregarAsync(horario, CancellationToken.None)
                : Servicio(segundo, hoy).ActualizarAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
                    escenario.Inicio, null, false, true, CancellationToken.None);

            await using var monitor = new NpgsqlConnection(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION"));
            await monitor.OpenAsync();
            DateTime limite = DateTime.UtcNow.AddSeconds(10);
            bool bloqueada = false;
            while (!segundaOperacion.IsCompleted && DateTime.UtcNow < limite)
            {
                await using var consulta = new NpgsqlCommand(
                    "SELECT wait_event_type = 'Lock' FROM pg_stat_activity WHERE pid = @pid", monitor);
                consulta.Parameters.AddWithValue("pid", pid);
                bloqueada = await consulta.ExecuteScalarAsync() is true;
                if (bloqueada) break;
                await Task.Delay(20);
            }

            Assert.True(bloqueada, "La segunda operación debía esperar a la primera.");
            await transaccion.CommitAsync();
            await segundaOperacion.WaitAsync(TimeSpan.FromSeconds(10));

            var periodos = await primero.Autorizaciones.AsNoTracking()
                .Where(a => a.CoordinadorId == escenario.CoordinadorId && a.ProgramaId == escenario.ProgramaId)
                .OrderBy(a => a.FechaInicio).ToListAsync();
            Assert.Equal(2, periodos.Count);
            Assert.True(periodos[0].PermiteGenerarEn(hoy));
            Assert.False(periodos[1].PermiteGenerarEn(hoy.AddDays(1)));
            Assert.Equal(escenario.Inicio, (await primero.Horarios.AsNoTracking().SingleAsync(h => h.Id == horarioId)).FechaInicioAutorizacion);
        }
        finally
        {
            await using var limpieza = CrearContexto();
            await limpieza.Horarios.Where(h => h.CoordinadorId == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Autorizaciones.Where(a => a.CoordinadorId == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Coordinadores.Where(c => c.IdCoordinador == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Personas.Where(p => p.IdPersona == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Programas.Where(p => p.Id == escenario.ProgramaId).ExecuteDeleteAsync();
        }
    }

    [PostgreSqlFact]
    public async Task DosCambiosSimultaneos_NoSobrescribenElPeriodoProgramado()
    {
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        Escenario escenario;
        await using (var preparacion = CrearContexto())
        {
            await preparacion.Database.MigrateAsync();
            escenario = await CrearEscenarioAsync(preparacion, hoy, null);
            await preparacion.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "FECHA" ("fecha") VALUES ({hoy}), ({hoy.AddDays(1)})
                ON CONFLICT ("fecha") DO NOTHING
                """);
        }

        try
        {
            await using var primero = CrearContexto();
            await using var segundo = CrearContexto();
            await using var transaccion = await primero.Database.BeginTransactionAsync();
            await Servicio(primero, hoy).ActualizarAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
                escenario.Inicio, null, false, true, CancellationToken.None);

            await segundo.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)segundo.Database.GetDbConnection()).ProcessID;
            Task segundoCambio = Servicio(segundo, hoy).ActualizarAutorizacionAsync(escenario.CoordinadorId, escenario.ProgramaId,
                escenario.Inicio, null, false, false, CancellationToken.None);

            await using var monitor = new NpgsqlConnection(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION"));
            await monitor.OpenAsync();
            DateTime limite = DateTime.UtcNow.AddSeconds(10);
            bool bloqueada = false;
            while (!segundoCambio.IsCompleted && DateTime.UtcNow < limite)
            {
                await using var consulta = new NpgsqlCommand(
                    "SELECT wait_event_type = 'Lock' FROM pg_stat_activity WHERE pid = @pid", monitor);
                consulta.Parameters.AddWithValue("pid", pid);
                bloqueada = await consulta.ExecuteScalarAsync() is true;
                if (bloqueada) break;
                await Task.Delay(20);
            }

            Assert.True(bloqueada, "El segundo cambio debía esperar al primero.");
            await transaccion.CommitAsync();
            await Assert.ThrowsAsync<ResourceConflictException>(() => segundoCambio.WaitAsync(TimeSpan.FromSeconds(10)));

            var periodos = await primero.Autorizaciones.AsNoTracking()
                .Where(a => a.CoordinadorId == escenario.CoordinadorId && a.ProgramaId == escenario.ProgramaId)
                .OrderBy(a => a.FechaInicio).ToListAsync();
            Assert.Equal(2, periodos.Count);
            Assert.Equal(hoy, periodos[0].FechaFin);
            Assert.False(periodos[1].PuedeGenerar);
            Assert.True(periodos[1].PuedeValidar);
        }
        finally
        {
            await using var limpieza = CrearContexto();
            await limpieza.Autorizaciones.Where(a => a.CoordinadorId == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Coordinadores.Where(c => c.IdCoordinador == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Personas.Where(p => p.IdPersona == escenario.CoordinadorId).ExecuteDeleteAsync();
            await limpieza.Programas.Where(p => p.Id == escenario.ProgramaId).ExecuteDeleteAsync();
        }
    }

    private static TimeblockDbContext CrearContexto() => new(
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!)
            .Options);

    private static DateTimeOffset HoraUtc(DateOnly fecha) =>
        new(fecha.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);

    private static PersonasService Servicio(TimeblockDbContext db, DateOnly fecha) =>
        new(new PersonaRepository(db), new RelojFijo(HoraUtc(fecha)));

    private sealed class RelojFijo(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }

    private static async Task<Escenario> CrearEscenarioAsync(TimeblockDbContext db, DateOnly hoy, DateOnly? fin)
    {
        Guid coordinadorId = Guid.NewGuid();
        Guid programaId = Guid.NewGuid();
        DateOnly inicio = hoy.AddDays(-10);
        db.Personas.Add(new PersonaRecord { IdPersona = coordinadorId, NombrePersona = "Coordinador de prueba" });
        db.Coordinadores.Add(new CoordinadorPerfilRecord { IdCoordinador = coordinadorId, Especialidad = "Sistemas" });
        db.Programas.Add(ProgramaAcademico.Crear(programaId, "Programa de prueba", "Plan"));
        await db.SaveChangesAsync();
        var autorizacion = new AutorizacionCoordinador(coordinadorId, programaId, inicio, fin, true, true);
        db.Autorizaciones.Add(autorizacion);
        await db.SaveChangesAsync();
        return new Escenario(coordinadorId, programaId, inicio, autorizacion);
    }

    private sealed record Escenario(Guid CoordinadorId, Guid ProgramaId, DateOnly Inicio, AutorizacionCoordinador Autorizacion);
}
