using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using System.Diagnostics;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Disponibilidad;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Persistence.Configurations;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// Imparticiones completas en PostgreSQL: RII04 (sin solapes en la misma aula
/// y fecha, contiguos permitidos) y clases sin solapar dentro de un horario,
/// también ante dos transacciones simultáneas. Los datos se confirman para que
/// las dos conexiones los vean, así que llevan nombres y fechas únicos y se
/// borran al terminar. No corren en paralelo con el resto, para que no los
/// vean las pruebas que listan bloques de toda la base.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class ImparticionesAulaIntegrationTests
{
    [PostgreSqlFact]
    public async Task Validacion_OtroCoordinador_ConservaAutorizacionYCongelaElHorario()
    {
        Escenario e = await CrearEscenarioAsync();
        Guid validador = Guid.NewGuid();
        Guid otroCoordinador = Guid.NewGuid();
        Guid otroPrograma = Guid.NewGuid();
        Guid horarioId = Guid.NewGuid();
        DateOnly hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        try
        {
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                var persona = PersonaPersistenceMapper.ToRows(Persona.Crear(validador, "Validador", new PerfilCoordinador("Sistemas")));
                db.Personas.Add(persona.Persona);
                db.Coordinadores.Add(persona.Coordinador!);
                db.Autorizaciones.Add(new AutorizacionCoordinador(validador, e.Programa, hoy, hoy, false, true));
                var otraPersona = PersonaPersistenceMapper.ToRows(Persona.Crear(otroCoordinador, "Otro validador", new PerfilCoordinador("Sistemas")));
                db.Personas.Add(otraPersona.Persona);
                db.Coordinadores.Add(otraPersona.Coordinador!);
                db.Programas.Add(ProgramaAcademico.Crear(otroPrograma, "Otro programa", "Plan"));
                db.Autorizaciones.Add(new AutorizacionCoordinador(otroCoordinador, otroPrograma, hoy, hoy, false, true));
                await db.SaveChangesAsync();
                var repo = new HorarioRepository(db);
                AutorizacionCoordinador autorizacion = Assert.Single(await repo.ObtenerAutorizacionesAsync(e.Coordinador, e.Programa, CancellationToken.None));
                BloqueContenido bloque = Assert.Single(await repo.ObtenerBloquesAsync([e.Teoria], CancellationToken.None));
                var periodo = new PeriodoAcademico(e.Fecha, e.Fecha);
                Horario horario = Horario.Crear(horarioId, DateTimeOffset.UtcNow, periodo.ToString(), e.Programa, e.Coordinador, autorizacion);
                horario.AgregarBloque(bloque, e.Fecha, De(8, 10, e.AulaA));
                await repo.AgregarAsync(horario, CancellationToken.None);
            }

            await using (var db = new TimeblockDbContext(Opciones()))
            {
                var servicio = new ValidacionHorarioService(new HorarioRepository(db), new ValidacionHorarioRepository(db), TimeProvider.System);
                await Assert.ThrowsAsync<DomainException>(() => servicio.CambiarEstadoAsync(horarioId, validador, AccionHorario.Enviar, CancellationToken.None));
                await servicio.CambiarEstadoAsync(horarioId, e.Coordinador, AccionHorario.Enviar, CancellationToken.None);
                DomainException sinPermiso = await Assert.ThrowsAsync<DomainException>(() =>
                    servicio.ValidarAsync(horarioId, e.Coordinador, null, CancellationToken.None));
                Assert.Equal(TipoErrorDominio.AutorizacionNegocio, sinPermiso.Tipo);
                DomainException otroProgramaError = await Assert.ThrowsAsync<DomainException>(() =>
                    servicio.ValidarAsync(horarioId, otroCoordinador, null, CancellationToken.None));
                Assert.Equal(TipoErrorDominio.AutorizacionNegocio, otroProgramaError.Tipo);
                var manana = new DateTimeOffset(hoy.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
                var servicioVencido = new ValidacionHorarioService(new HorarioRepository(db), new ValidacionHorarioRepository(db), new RelojValidacion(manana));
                DomainException vencida = await Assert.ThrowsAsync<DomainException>(() =>
                    servicioVencido.ValidarAsync(horarioId, validador, null, CancellationToken.None));
                Assert.Equal(TipoErrorDominio.AutorizacionNegocio, vencida.Tipo);
                Assert.Equal(EstadoHorario.PendienteValidacion, (await db.Horarios.AsNoTracking().SingleAsync(h => h.Id == horarioId)).Estado);
                Assert.Empty(await db.Validaciones.Where(v => v.HorarioId == horarioId).ToListAsync());
                ValidacionHorario validacion = await servicio.ValidarAsync(horarioId, validador, "  Revisado  ", CancellationToken.None);
                Assert.Equal(validador, validacion.CoordinadorId);
                Assert.Equal(hoy, validacion.FechaInicioAutorizacion);
                Assert.Equal("Revisado", validacion.Observaciones);
                Assert.Equal(EstadoHorario.EnRevision, (await db.Horarios.AsNoTracking().SingleAsync(h => h.Id == horarioId)).Estado);
                Assert.Equal(1, await db.Validaciones.CountAsync(v => v.HorarioId == horarioId));
                await Assert.ThrowsAsync<DomainException>(() => servicio.ValidarAsync(horarioId, validador, null, CancellationToken.None));
            }

            await using (var db = new TimeblockDbContext(Opciones()))
            {
                // Una validación histórica impide revocar retroactivamente el permiso.
                var error = await Assert.ThrowsAsync<PostgresException>(() => db.Autorizaciones
                    .Where(a => a.CoordinadorId == validador && a.ProgramaId == e.Programa)
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.PuedeValidar, false)));
                Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
                AutorizacionCoordinador futuro = await new PersonaRepository(db).CambiarAutorizacionPorDiaAsync(
                    validador, e.Programa, hoy, hoy, null, false, false, CancellationToken.None);
                Assert.Equal(hoy.AddDays(1), futuro.FechaInicio);
                AutorizacionCoordinador historica = await db.Autorizaciones.AsNoTracking().SingleAsync(a =>
                    a.CoordinadorId == validador && a.ProgramaId == e.Programa && a.FechaInicio == hoy);
                Assert.True(historica.PuedeValidar);
                Assert.Equal(hoy, historica.FechaFin);
                Assert.Equal(hoy, (await db.Validaciones.AsNoTracking().SingleAsync(v => v.HorarioId == horarioId)).FechaInicioAutorizacion);
                await Assert.ThrowsAsync<ResourceConflictException>(() => new PersonaRepository(db)
                    .EliminarAutorizacionAsync(validador, e.Programa, hoy, hoy.AddDays(1), CancellationToken.None));
                await Assert.ThrowsAsync<PostgresException>(() => db.BloquesEnHorario
                    .Where(b => b.HorarioId == horarioId).ExecuteDeleteAsync());
                await Assert.ThrowsAsync<PostgresException>(() => db.Horarios.Where(h => h.Id == horarioId)
                    .ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.Generado)));
            }
        }
        finally
        {
            await using var limpieza = new TimeblockDbContext(Opciones());
            await limpieza.Validaciones.Where(v => v.HorarioId == horarioId).ExecuteDeleteAsync();
            await limpieza.Horarios.Where(h => h.Id == horarioId).ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.Generado));
            await limpieza.Autorizaciones.Where(a => a.CoordinadorId == validador).ExecuteDeleteAsync();
            await limpieza.Autorizaciones.Where(a => a.CoordinadorId == otroCoordinador).ExecuteDeleteAsync();
            await limpieza.Coordinadores.Where(c => c.IdCoordinador == validador).ExecuteDeleteAsync();
            await limpieza.Coordinadores.Where(c => c.IdCoordinador == otroCoordinador).ExecuteDeleteAsync();
            await limpieza.Personas.Where(p => p.IdPersona == validador).ExecuteDeleteAsync();
            await limpieza.Personas.Where(p => p.IdPersona == otroCoordinador).ExecuteDeleteAsync();
            await limpieza.Programas.Where(p => p.Id == otroPrograma).ExecuteDeleteAsync();
            await LimpiarAsync(e);
        }
    }

    private sealed class RelojValidacion(DateTimeOffset instante) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => instante;
    }

    [PostgreSqlFact]
    public async Task ValidacionYRevocacionSimultaneas_RespetaElResultadoDeLaAutorizacion()
    {
        Escenario e = await CrearEscenarioAsync();
        Guid horarioId = Guid.NewGuid();
        try
        {
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await db.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.Programa)
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.PuedeValidar, true));
                var repo = new HorarioRepository(db);
                AutorizacionCoordinador autorizacion = Assert.Single(await repo.ObtenerAutorizacionesAsync(e.Coordinador, e.Programa, CancellationToken.None));
                BloqueContenido bloque = Assert.Single(await repo.ObtenerBloquesAsync([e.Teoria], CancellationToken.None));
                Horario horario = Horario.Crear(horarioId, DateTimeOffset.UtcNow,
                    new PeriodoAcademico(e.Fecha, e.Fecha).ToString(), e.Programa, e.Coordinador, autorizacion);
                horario.AgregarBloque(bloque, e.Fecha, De(8, 10, e.AulaA));
                await repo.AgregarAsync(horario, CancellationToken.None);
            }
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                var servicio = new ValidacionHorarioService(new HorarioRepository(db), new ValidacionHorarioRepository(db), TimeProvider.System);
                await servicio.CambiarEstadoAsync(horarioId, e.Coordinador, AccionHorario.Enviar, CancellationToken.None);
            }

            await using var cambio = new TimeblockDbContext(Opciones());
            await using var validacion = new TimeblockDbContext(Opciones());
            await using var transaccion = await cambio.Database.BeginTransactionAsync();
            await cambio.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.Programa)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.PuedeValidar, false));
            await validacion.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)validacion.Database.GetDbConnection()).ProcessID;
            var servicioValidacion = new ValidacionHorarioService(new HorarioRepository(validacion), new ValidacionHorarioRepository(validacion), TimeProvider.System);
            Task intento = servicioValidacion.ValidarAsync(horarioId, e.Coordinador, null, CancellationToken.None);
            await EsperarBloqueoOFinAsync(pid, intento);
            Assert.False(intento.IsCompleted, "La validación debe esperar el cambio de autorización.");
            await transaccion.CommitAsync();
            DomainException rechazo = await Assert.ThrowsAsync<DomainException>(() => intento);
            Assert.Equal(TipoErrorDominio.AutorizacionNegocio, rechazo.Tipo);
            await using var lectura = new TimeblockDbContext(Opciones());
            Assert.Empty(await lectura.Validaciones.Where(v => v.HorarioId == horarioId).ToListAsync());
            Assert.Equal(EstadoHorario.PendienteValidacion, (await lectura.Horarios.AsNoTracking().SingleAsync(h => h.Id == horarioId)).Estado);
        }
        finally
        {
            await using var limpieza = new TimeblockDbContext(Opciones());
            await limpieza.Horarios.Where(h => h.Id == horarioId).ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.Generado));
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task ValidacionPrimero_BloqueaUnaRevocacionQueInvalidariaElHistorial()
    {
        Escenario e = await CrearEscenarioAsync();
        Guid horarioId = Guid.NewGuid();
        try
        {
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await db.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.Programa)
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.PuedeValidar, true));
                var repo = new HorarioRepository(db);
                AutorizacionCoordinador autorizacion = Assert.Single(await repo.ObtenerAutorizacionesAsync(e.Coordinador, e.Programa, CancellationToken.None));
                BloqueContenido bloque = Assert.Single(await repo.ObtenerBloquesAsync([e.Teoria], CancellationToken.None));
                Horario horario = Horario.Crear(horarioId, DateTimeOffset.UtcNow,
                    new PeriodoAcademico(e.Fecha, e.Fecha).ToString(), e.Programa, e.Coordinador, autorizacion);
                horario.AgregarBloque(bloque, e.Fecha, De(8, 10, e.AulaA));
                await repo.AgregarAsync(horario, CancellationToken.None);
            }
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                var servicio = new ValidacionHorarioService(new HorarioRepository(db), new ValidacionHorarioRepository(db), TimeProvider.System);
                await servicio.CambiarEstadoAsync(horarioId, e.Coordinador, AccionHorario.Enviar, CancellationToken.None);
            }

            await using var validacion = new TimeblockDbContext(Opciones());
            await using var cambio = new TimeblockDbContext(Opciones());
            await using var transaccion = await validacion.Database.BeginTransactionAsync();
            var servicioValidacion = new ValidacionHorarioService(new HorarioRepository(validacion), new ValidacionHorarioRepository(validacion), TimeProvider.System);
            await servicioValidacion.ValidarAsync(horarioId, e.Coordinador, null, CancellationToken.None);
            await cambio.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)cambio.Database.GetDbConnection()).ProcessID;
            Task intento = cambio.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.Programa)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.PuedeValidar, false));
            await EsperarBloqueoOFinAsync(pid, intento);
            Assert.False(intento.IsCompleted, "La revocación debe esperar la validación.");
            await transaccion.CommitAsync();
            PostgresException rechazo = await Assert.ThrowsAsync<PostgresException>(() => intento);
            Assert.Equal(PostgresErrorCodes.CheckViolation, rechazo.SqlState);
            await using var lectura = new TimeblockDbContext(Opciones());
            Assert.Single(await lectura.Validaciones.Where(v => v.HorarioId == horarioId).ToListAsync());
            Assert.True((await lectura.Autorizaciones.AsNoTracking().SingleAsync(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.Programa)).PuedeValidar);
            Assert.Equal(EstadoHorario.EnRevision, (await lectura.Horarios.AsNoTracking().SingleAsync(h => h.Id == horarioId)).Estado);
        }
        finally
        {
            await using var limpieza = new TimeblockDbContext(Opciones());
            await limpieza.Validaciones.Where(v => v.HorarioId == horarioId).ExecuteDeleteAsync();
            await limpieza.Horarios.Where(h => h.Id == horarioId).ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.Generado));
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task CancelacionConcurrente_ImpideValidarElHorarioCancelado()
    {
        Escenario e = await CrearEscenarioAsync();
        Guid horarioId = Guid.NewGuid();
        try
        {
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                await db.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador && a.ProgramaId == e.Programa)
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.PuedeValidar, true));
                var repo = new HorarioRepository(db);
                AutorizacionCoordinador autorizacion = Assert.Single(await repo.ObtenerAutorizacionesAsync(e.Coordinador, e.Programa, CancellationToken.None));
                BloqueContenido bloque = Assert.Single(await repo.ObtenerBloquesAsync([e.Teoria], CancellationToken.None));
                Horario horario = Horario.Crear(horarioId, DateTimeOffset.UtcNow,
                    new PeriodoAcademico(e.Fecha, e.Fecha).ToString(), e.Programa, e.Coordinador, autorizacion);
                horario.AgregarBloque(bloque, e.Fecha, De(8, 10, e.AulaA));
                await repo.AgregarAsync(horario, CancellationToken.None);
            }
            await using (var db = new TimeblockDbContext(Opciones()))
                await new ValidacionHorarioService(new HorarioRepository(db), new ValidacionHorarioRepository(db), TimeProvider.System)
                    .CambiarEstadoAsync(horarioId, e.Coordinador, AccionHorario.Enviar, CancellationToken.None);

            await using var cancelacion = new TimeblockDbContext(Opciones());
            await using var validacion = new TimeblockDbContext(Opciones());
            await using var transaccion = await cancelacion.Database.BeginTransactionAsync();
            await new ValidacionHorarioService(new HorarioRepository(cancelacion), new ValidacionHorarioRepository(cancelacion), TimeProvider.System)
                .CambiarEstadoAsync(horarioId, e.Coordinador, AccionHorario.Cancelar, CancellationToken.None);
            await validacion.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)validacion.Database.GetDbConnection()).ProcessID;
            Task intento = new ValidacionHorarioService(new HorarioRepository(validacion), new ValidacionHorarioRepository(validacion), TimeProvider.System)
                .ValidarAsync(horarioId, e.Coordinador, null, CancellationToken.None);
            await EsperarBloqueoOFinAsync(pid, intento);
            Assert.False(intento.IsCompleted, "La validación debe esperar la cancelación.");
            await transaccion.CommitAsync();
            DomainException rechazo = await Assert.ThrowsAsync<DomainException>(() => intento);
            Assert.Equal(TipoErrorDominio.Conflicto, rechazo.Tipo);
            await using var lectura = new TimeblockDbContext(Opciones());
            Assert.Empty(await lectura.Validaciones.Where(v => v.HorarioId == horarioId).ToListAsync());
            Assert.Equal(EstadoHorario.Cancelado, (await lectura.Horarios.AsNoTracking().SingleAsync(h => h.Id == horarioId)).Estado);
        }
        finally
        {
            await using var limpieza = new TimeblockDbContext(Opciones());
            await limpieza.Horarios.Where(h => h.Id == horarioId).ExecuteUpdateAsync(u => u.SetProperty(h => h.Estado, EstadoHorario.Generado));
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task CorreccionesSimultaneas_LaSegundaVersionDesactualizadaNoSobrescribe()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Guid id = await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaA)));
            await using var db1 = new TimeblockDbContext(Opciones());
            await using var db2 = new TimeblockDbContext(Opciones());
            var repo1 = new HorarioRepository(db1);
            var repo2 = new HorarioRepository(db2);
            Horario version1 = (await repo1.ObtenerAsync(id, CancellationToken.None))!;
            Horario version2 = (await repo2.ObtenerAsync(id, CancellationToken.None))!;
            BloqueContenido bloque = Assert.Single(await repo1.ObtenerBloquesAsync([e.Teoria], CancellationToken.None));
            var periodo = new PeriodoAcademico(e.Fecha, e.Fecha.AddDays(14));
            var parametros = new ParametrosGeneracion(1, 1m, 0m, 0m, 0m, NivelComplejidad.Medio);
            var primera = new ClaseProgramada(bloque, e.Fecha, new TimeOnly(10, 0), new TimeOnly(11, 0), e.AulaA);
            var segunda = new ClaseProgramada(bloque, e.Fecha.AddDays(7), new TimeOnly(8, 0), new TimeOnly(9, 0), e.AulaA);

            await using var transaccion = await db1.Database.BeginTransactionAsync();
            await repo1.ReemplazarProgramacionAsync(version1, periodo, parametros, [primera], CancellationToken.None);
            await db2.Database.OpenConnectionAsync();
            int pid = ((NpgsqlConnection)db2.Database.GetDbConnection()).ProcessID;
            Task intento = repo2.ReemplazarProgramacionAsync(version2, periodo, parametros, [segunda], CancellationToken.None);
            await EsperarBloqueoOFinAsync(pid, intento);
            Assert.False(intento.IsCompleted, "La segunda escritura debe esperar el bloqueo del horario.");
            await transaccion.CommitAsync();
            await Assert.ThrowsAsync<ResourceConflictException>(() => intento);

            await using var lectura = new TimeblockDbContext(Opciones());
            Horario guardado = (await new HorarioRepository(lectura).ObtenerAsync(id, CancellationToken.None))!;
            Assert.Equal(new TimeOnly(10, 0), Assert.Single(guardado.Bloques).HoraInicio);
        }
        finally { await LimpiarAsync(e); }
    }

    [PostgreSqlFact]
    public async Task Disponibilidad_MideConsultasConcurrentesConYSinCache()
    {
        Escenario e = await CrearEscenarioAsync();
        Guid[] adicionales = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToArray();
        try
        {
            await using var preparacion = new TimeblockDbContext(Opciones());
            string edificio = (await preparacion.Aulas.SingleAsync(a => a.IdAula == e.AulaA)).Edificio;
            preparacion.Aulas.AddRange(adicionales.Select((id, i) => new AulaRecord
            {
                IdAula = id, Edificio = edificio, Capacidad = 100 + i
            }));
            await preparacion.SaveChangesAsync();
            await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaA)));
            var consulta = new ConsultaDisponibilidad(e.Fecha, new TimeOnly(8, 0), new TimeOnly(10, 0),
                edificio, null, null, PageRequest.Create(1, 20));

            async Task<double[]> MedirAsync(bool reutilizarCache)
            {
                using var compartida = new MemoryCache(new MemoryCacheOptions());
                async Task<double> Peticion()
                {
                    using var individual = reutilizarCache ? null : new MemoryCache(new MemoryCacheOptions());
                    await using var db = new TimeblockDbContext(Opciones());
                    var reloj = Stopwatch.StartNew();
                    var respuesta = await new DisponibilidadRepository(db, individual ?? compartida).AulasAsync(consulta, CancellationToken.None);
                    reloj.Stop();
                    Assert.Equal(202, respuesta.TotalItems);
                    return reloj.Elapsed.TotalMilliseconds;
                }
                await Peticion(); // Calienta JIT y conexiones; en la fase con caché guarda el resultado.
                var tiempos = new List<double>();
                for (int lote = 0; lote < 10; lote++)
                    tiempos.AddRange(await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Peticion())));
                return tiempos.Order().ToArray();
            }

            double[] fria = await MedirAsync(false);
            double[] caliente = await MedirAsync(true);
            Console.WriteLine($"DISPONIBILIDAD sin-cache: n=100 concurrencia=10 p50={fria[49]:F1}ms p95={fria[94]:F1}ms max={fria[^1]:F1}ms");
            Console.WriteLine($"DISPONIBILIDAD con-cache: n=100 concurrencia=10 p50={caliente[49]:F1}ms p95={caliente[94]:F1}ms max={caliente[^1]:F1}ms");
        }
        finally
        {
            await using var limpieza = new TimeblockDbContext(Opciones());
            await limpieza.Aulas.Where(a => adicionales.Contains(a.IdAula)).ExecuteDeleteAsync();
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Disponibilidad_RespetaIntervalosPaginacionYAnulaCacheTrasCambios()
    {
        Escenario e = await CrearEscenarioAsync();
        using var cache = new MemoryCache(new MemoryCacheOptions());
        try
        {
            await using var lectura = new TimeblockDbContext(Opciones());
            string edificio = (await lectura.Aulas.SingleAsync(a => a.IdAula == e.AulaA)).Edificio;
            var repo = new DisponibilidadRepository(lectura, cache);
            var consulta = new ConsultaDisponibilidad(e.Fecha, new TimeOnly(8, 0), new TimeOnly(10, 0),
                edificio, null, null, PageRequest.Create(1, 20));
            var inicial = await repo.AulasAsync(consulta, CancellationToken.None);
            Assert.Equal(2, inicial.TotalItems);
            Assert.All(inicial.Items, a => Assert.False(a.Ocupada));
            await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaA)));

            var despues = await repo.AulasAsync(consulta, CancellationToken.None);
            Assert.True(Assert.Single(despues.Items, a => a.AulaId == e.AulaA).Ocupada);
            Assert.Single(Assert.Single(despues.Items, a => a.AulaId == e.AulaA).Ocupaciones);
            Assert.False(Assert.Single(despues.Items, a => a.AulaId == e.AulaB).Ocupada);
            var libres = await repo.AulasAsync(consulta with { Estado = "libre", Pagina = PageRequest.Create(1, 1) }, CancellationToken.None);
            Assert.Equal(1, libres.TotalItems);
            Assert.Equal(e.AulaB, Assert.Single(libres.Items).AulaId);
            var contigua = await repo.AulasAsync(consulta with { HoraInicio = new TimeOnly(10, 0), HoraFin = new TimeOnly(11, 0) }, CancellationToken.None);
            Assert.All(contigua.Items, a => Assert.False(a.Ocupada));
            var horarios = await repo.HorariosAsync(consulta with { ProgramaId = e.Programa }, CancellationToken.None);
            Assert.Equal(1, horarios.TotalItems);
            Assert.Equal(e.AulaA, Assert.Single(Assert.Single(horarios.Items).Clases).AulaId);

            // Una modificación no confirmada no debe filtrarse a otra conexión.
            await using var escritura = new TimeblockDbContext(Opciones());
            await using (var transaccion = await escritura.Database.BeginTransactionAsync())
            {
                await escritura.Aulas.Where(a => a.IdAula == e.AulaA)
                    .ExecuteUpdateAsync(u => u.SetProperty(a => a.Capacidad, 88));
                var sinConfirmar = await repo.AulasAsync(consulta, CancellationToken.None);
                Assert.Equal(30, Assert.Single(sinConfirmar.Items, a => a.AulaId == e.AulaA).Capacidad);
                await transaccion.RollbackAsync();
            }
            // ExecuteUpdate evita SaveChanges: el trigger también invalida en este camino.
            await escritura.Aulas.Where(a => a.IdAula == e.AulaA)
                .ExecuteUpdateAsync(u => u.SetProperty(a => a.Capacidad, 99));
            var actualizada = await repo.AulasAsync(consulta, CancellationToken.None);
            Assert.Equal(99, Assert.Single(actualizada.Items, a => a.AulaId == e.AulaA).Capacidad);
            await escritura.Programas.Where(p => p.Id == e.Programa)
                .ExecuteUpdateAsync(u => u.SetProperty(p => p.Nombre, "Programa actualizado"));
            var conNombreNuevo = await repo.AulasAsync(consulta, CancellationToken.None);
            Assert.Equal("Programa actualizado", Assert.Single(Assert.Single(conNombreNuevo.Items, a => a.AulaId == e.AulaA).Ocupaciones).ProgramaNombre);
        }
        finally { await LimpiarAsync(e); }
    }

    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(10);

    private static string Conexion =>
        Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record Escenario(
        Guid Coordinador,
        Guid Asignatura,
        Guid Programa,
        Guid Teoria,
        Guid Practica,
        Guid AulaA,
        Guid AulaB,
        DateOnly Fecha);

    private static ProgramacionImparticion De(int inicio, int fin, Guid aula) =>
        new(new TimeOnly(inicio, 0), new TimeOnly(fin, 0), aula);

    [PostgreSqlFact]
    public async Task ImparticionCompleta_SeGuardaYSeConsulta()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Guid id;
            await using (var db = new TimeblockDbContext(Opciones()))
            {
                Horario horario = await PrepararHorarioAsync(db, e, (e.Teoria, De(8, 10, e.AulaA)));
                await new HorarioRepository(db).AgregarAsync(horario, CancellationToken.None);
                id = horario.Id;
            }

            await using var lectura = new TimeblockDbContext(Opciones());
            Horario guardado = (await new HorarioRepository(lectura).ObtenerAsync(id, CancellationToken.None))!;
            BloqueEnHorario imparticion = Assert.Single(guardado.Bloques);
            Assert.Equal(new TimeOnly(8, 0), imparticion.HoraInicio);
            Assert.Equal(new TimeOnly(10, 0), imparticion.HoraFin);
            Assert.Equal(e.AulaA, imparticion.AulaId);
            Assert.Equal("2026-2027", imparticion.PeriodoImp);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlTheory]
    [InlineData(9, 11)]
    [InlineData(7, 9)]
    [InlineData(8, 10)]
    [InlineData(8, 9)]
    [InlineData(7, 12)]
    public async Task OtroHorarioSolapadoEnLaMismaAula_EsConflicto(int inicio, int fin)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaA)));

            var error = await Assert.ThrowsAsync<ResourceConflictException>(
                () => GuardarHorarioAsync(e, (e.Teoria, De(inicio, fin, e.AulaA))));

            Assert.Contains("aula", error.Message);
            Assert.Equal(1, await ContarHorariosAsync(e));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task IntervalosContiguosUOtraAula_SePermiten()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaA)));
            await GuardarHorarioAsync(e, (e.Teoria, De(10, 12, e.AulaA)));
            await GuardarHorarioAsync(e, (e.Teoria, De(6, 8, e.AulaA)));
            await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaB)));

            Assert.Equal(4, await ContarHorariosAsync(e));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// El dominio ya impide clases solapadas en un horario; la base de datos
    /// lo garantiza también para escrituras que no pasen por él.
    /// </summary>
    [PostgreSqlFact]
    public async Task SolapeDentroDelMismoHorario_LoRechazaTambienLaBaseDeDatos()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Guid horario = await GuardarHorarioAsync(e, (e.Teoria, De(8, 10, e.AulaA)));

            await using var conexion = new NpgsqlConnection(Conexion);
            await conexion.OpenAsync();
            var error = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, null,
                $"""
                INSERT INTO "BLOQUE_EN_HORARIO" ("idHorario", "idBloque", "fecha", "horaInicio", "horaFin", "periodoImp", "idAula")
                VALUES ('{horario}', '{e.Practica}', '{e.Fecha:yyyy-MM-dd}', '09:00', '11:00', '2026-2027', '{e.AulaB}')
                """));

            Assert.Equal(PostgresErrorCodes.ExclusionViolation, error.SqlState);
            Assert.Equal(RestriccionesImparticion.HorarioSinSolapes, error.ConstraintName);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// Dos horarios piden a la vez la misma aula en intervalos que se cortan.
    /// El segundo espera al primero y, cuando este confirma, se rechaza.
    /// </summary>
    [PostgreSqlFact]
    public async Task AltasSimultaneasSolapadasEnLaMismaAula_SoloSeConfirmaUna()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Exception? errorSegunda = await CarreraAsync(e, De(8, 10, e.AulaA), De(9, 11, e.AulaA), confirmarPrimera: true);

            var conflicto = Assert.IsType<ResourceConflictException>(errorSegunda);
            Assert.Contains("aula", conflicto.Message);
            Assert.Equal(1, await ContarHorariosAsync(e));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task AltasSimultaneasConLaPrimeraDeshecha_LaSegundaSeGuarda()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Exception? errorSegunda = await CarreraAsync(e, De(8, 10, e.AulaA), De(9, 11, e.AulaA), confirmarPrimera: false);

            Assert.Null(errorSegunda);
            Assert.Equal(1, await ContarHorariosAsync(e));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task AltasSimultaneasContiguas_SeGuardanLasDos()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            Exception? errorSegunda = await CarreraAsync(e, De(8, 10, e.AulaA), De(10, 12, e.AulaA), confirmarPrimera: true);

            Assert.Null(errorSegunda);
            Assert.Equal(2, await ContarHorariosAsync(e));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    /// <summary>
    /// La primera alta queda sin confirmar mientras se lanza la segunda; se
    /// espera a que la segunda termine o quede bloqueada antes de confirmar o
    /// deshacer la primera. Devuelve el error de la segunda, si lo hubo.
    /// </summary>
    private static async Task<Exception?> CarreraAsync(
        Escenario e,
        ProgramacionImparticion primera,
        ProgramacionImparticion segunda,
        bool confirmarPrimera)
    {
        await using var db1 = new TimeblockDbContext(Opciones());
        await using var db2 = new TimeblockDbContext(Opciones());
        Horario horario1 = await PrepararHorarioAsync(db1, e, (e.Teoria, primera));
        Horario horario2 = await PrepararHorarioAsync(db2, e, (e.Teoria, segunda));

        await using var transaccion1 = await db1.Database.BeginTransactionAsync();
        await new HorarioRepository(db1).AgregarAsync(horario1, CancellationToken.None);

        await db2.Database.OpenConnectionAsync();
        int pid = ((NpgsqlConnection)db2.Database.GetDbConnection()).ProcessID;
        Task<Exception?> alta2 = IntentarAsync(
            () => new HorarioRepository(db2).AgregarAsync(horario2, CancellationToken.None));
        await EsperarBloqueoOFinAsync(pid, alta2);

        if (confirmarPrimera)
        {
            await transaccion1.CommitAsync();
        }
        else
        {
            await transaccion1.RollbackAsync();
        }

        return await alta2;
    }

    private static async Task<Guid> GuardarHorarioAsync(
        Escenario e,
        params (Guid Bloque, ProgramacionImparticion Programacion)[] imparticiones)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Horario horario = await PrepararHorarioAsync(db, e, imparticiones);
        await new HorarioRepository(db).AgregarAsync(horario, CancellationToken.None);
        return horario.Id;
    }

    /// <summary>
    /// Lee la autorización y los bloques como lo hace la aplicación y arma un
    /// horario con las imparticiones indicadas, sin guardarlo.
    /// </summary>
    private static async Task<Horario> PrepararHorarioAsync(
        TimeblockDbContext db,
        Escenario e,
        params (Guid Bloque, ProgramacionImparticion Programacion)[] imparticiones)
    {
        var repositorio = new HorarioRepository(db);
        AutorizacionCoordinador autorizacion = Assert.Single(
            await repositorio.ObtenerAutorizacionesAsync(e.Coordinador, e.Programa, CancellationToken.None));
        Dictionary<Guid, BloqueContenido> bloques = (await repositorio.ObtenerBloquesAsync(
                imparticiones.Select(i => i.Bloque).Distinct().ToArray(), CancellationToken.None))
            .ToDictionary(bloque => bloque.Id);

        Horario horario = Horario.Crear(
            Guid.NewGuid(), DateTimeOffset.UtcNow, "2026-2027", e.Programa, e.Coordinador, autorizacion);
        foreach ((Guid bloque, ProgramacionImparticion programacion) in imparticiones)
        {
            horario.AgregarBloque(bloques[bloque], e.Fecha, programacion);
        }

        return horario;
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

    private static async Task EjecutarAsync(
        NpgsqlConnection conexion,
        NpgsqlTransaction? transaccion,
        string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion, transaccion);
        await comando.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// Espera a que la operación termine o quede bloqueada esperando un
    /// bloqueo de la otra transacción, sin depender de pausas fijas.
    /// </summary>
    private static async Task EsperarBloqueoOFinAsync(int pid, Task operacion)
    {
        await using var monitor = new NpgsqlConnection(Conexion);
        await monitor.OpenAsync();
        DateTime limite = DateTime.UtcNow + EsperaMaxima;

        while (!operacion.IsCompleted)
        {
            long esperando = await ContarAsync(monitor,
                $"SELECT count(*) FROM pg_stat_activity WHERE pid = {pid} AND wait_event_type = 'Lock'");
            if (esperando > 0)
            {
                return;
            }

            if (DateTime.UtcNow > limite)
            {
                throw new TimeoutException("La operación no terminó ni quedó bloqueada.");
            }

            await Task.Delay(20);
        }
    }

    private static async Task<long> ContarHorariosAsync(Escenario e)
    {
        await using var conexion = new NpgsqlConnection(Conexion);
        await conexion.OpenAsync();
        return await ContarAsync(conexion,
            $"""SELECT count(*) FROM "HORARIO" WHERE "idCoordinadorGen" = '{e.Coordinador}'""");
    }

    private static async Task<long> ContarAsync(NpgsqlConnection conexion, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>()
            .UseNpgsql(Conexion)
            .Options;

    /// <summary>
    /// Programa con dos bloques, un coordinador autorizado a generar, dos aulas
    /// propias y una fecha lejana y aleatoria que ya existe en FECHA, para que
    /// las aulas no coincidan con las de otras pruebas en paralelo.
    /// </summary>
    private static async Task<Escenario> CrearEscenarioAsync()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();

        string sufijo = Guid.NewGuid().ToString("N");
        Guid coordinador = Guid.NewGuid();
        PersonaPersistenceRows filas = PersonaPersistenceMapper.ToRows(
            Persona.Crear(coordinador, $"Coordinador aulas {sufijo}", new PerfilCoordinador("Aulas")));
        db.Personas.Add(filas.Persona);
        db.Coordinadores.Add(filas.Coordinador!);

        Asignatura asignatura = Asignatura.Crear(Guid.NewGuid(), $"Aulas A {sufijo}");
        ProgramaAcademico programa = ProgramaAcademico.Crear(Guid.NewGuid(), $"Aulas P {sufijo}", "Plan 2026");
        programa.AsociarAsignatura(asignatura.Id);
        db.Asignaturas.Add(asignatura);
        db.Programas.Add(programa);
        db.Autorizaciones.Add(new AutorizacionCoordinador(
            coordinador, programa.Id, Hoy.AddDays(-30), null, puedeGenerar: true, puedeValidar: false));

        var aulaA = new AulaRecord { IdAula = Guid.NewGuid(), Edificio = $"Edificio {sufijo}", Capacidad = 30 };
        var aulaB = new AulaRecord { IdAula = Guid.NewGuid(), Edificio = $"Edificio {sufijo}", Capacidad = 40 };
        db.Aulas.AddRange(aulaA, aulaB);

        DateOnly fecha = new DateOnly(3000, 1, 1).AddDays(Random.Shared.Next(0, 1_000_000));
        db.Fechas.Add(new FechaRecord { Fecha = fecha });

        // RII03 debe ver la pertenencia antes de insertar BLOQUE_PROGRAMA.
        await db.SaveChangesAsync();

        BloqueContenido teoria = BloqueContenido.Crear(
            Guid.NewGuid(), $"Aulas teoría {sufijo}", TipoActividad.Teoria,
            NivelComplejidad.Medio, asignatura.Id, coordinador);
        BloqueContenido practica = BloqueContenido.Crear(
            Guid.NewGuid(), $"Aulas práctica {sufijo}", TipoActividad.Practica,
            NivelComplejidad.Alto, asignatura.Id, coordinador);
        teoria.AsociarPrograma(programa);
        practica.AsociarPrograma(programa);
        db.Bloques.AddRange(teoria, practica);
        await db.SaveChangesAsync();

        return new Escenario(
            coordinador, asignatura.Id, programa.Id, teoria.Id, practica.Id,
            aulaA.IdAula, aulaB.IdAula, fecha);
    }

    private static async Task LimpiarAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Guid[] bloques = [e.Teoria, e.Practica];
        Guid[] aulas = [e.AulaA, e.AulaB];

        Guid[] horarios = await db.Horarios
            .Where(horario => horario.CoordinadorId == e.Coordinador)
            .Select(horario => horario.Id)
            .ToArrayAsync();
        await db.BloquesEnHorario.Where(b => horarios.Contains(b.HorarioId)).ExecuteDeleteAsync();
        await db.Horarios.Where(horario => horarios.Contains(horario.Id)).ExecuteDeleteAsync();
        await db.BloquesProgramas.Where(relacion => bloques.Contains(relacion.BloqueId)).ExecuteDeleteAsync();
        await db.Bloques.Where(bloque => bloques.Contains(bloque.Id)).ExecuteDeleteAsync();
        await db.Autorizaciones.Where(a => a.CoordinadorId == e.Coordinador).ExecuteDeleteAsync();
        await db.ProgramasAsignaturas.Where(relacion => relacion.ProgramaId == e.Programa).ExecuteDeleteAsync();
        await db.Programas.Where(programa => programa.Id == e.Programa).ExecuteDeleteAsync();
        await db.Asignaturas.Where(asignatura => asignatura.Id == e.Asignatura).ExecuteDeleteAsync();
        await db.Coordinadores.Where(c => c.IdCoordinador == e.Coordinador).ExecuteDeleteAsync();
        await db.Personas.Where(persona => persona.IdPersona == e.Coordinador).ExecuteDeleteAsync();
        await db.Aulas.Where(aula => aulas.Contains(aula.IdAula)).ExecuteDeleteAsync();
        await db.Fechas.Where(f => f.Fecha == e.Fecha).ExecuteDeleteAsync();
    }
}
