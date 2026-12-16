using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Domain.Solicitudes;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Persistence.Configurations;

namespace Timeblock.Infrastructure.Tests;

/// <summary>
/// SOLICITUD_CAMBIO en PostgreSQL: RII06, una sola solicitud activa por
/// horario original, condiciones del apoyo, ciclo de estados, resolutor y
/// RII07, también ante transacciones simultáneas. Los datos se confirman para que las dos
/// conexiones los vean, así que llevan nombres únicos, se borran al terminar y
/// no corren en paralelo con el resto.
/// </summary>
[Collection("Horarios PostgreSQL")]
public sealed class SolicitudesCambioIntegrationTests
{
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(10);

    private static string Conexion => Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;

    private sealed record Escenario(
        Guid Programa,
        Guid Asignado,
        Guid Apoyo,
        Guid Ajeno,
        Guid Jefe,
        Guid Estudiante,
        Guid OtroEstudiante,
        Guid Horario,
        Guid OtroHorario,
        DateTimeOffset Alta);

    // ---------------------------------------------------------------- Caso de uso completo

    [PostgreSqlFact]
    public async Task CrearConsultarYCambiarApoyo_ConElRepositorioReal()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db = new TimeblockDbContext(Opciones());
            SolicitudesCambioService servicio = Servicio(db, DateTimeOffset.UtcNow);

            SolicitudCambioDetalle creada = await servicio.CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "  Choque con el trabajo ", e.Apoyo),
                CancellationToken.None);

            Assert.Equal(EstadoSolicitud.Pendiente, creada.Solicitud.Estado);
            Assert.Equal("Choque con el trabajo", creada.Solicitud.Motivo);
            Assert.Equal(e.Programa, creada.ProgramaId);
            Assert.Equal("2026-2027", creada.PeriodoAcademico);
            Assert.Equal($"Apoyo {e.Programa:N}", creada.NombreCoordinadorApoyo);

            await using var lectura = new TimeblockDbContext(Opciones());
            SolicitudesCambioService consultas = Servicio(lectura, DateTimeOffset.UtcNow);
            SolicitudCambioDetalle leida = await Gestion(lectura, DateTimeOffset.UtcNow).ObtenerAsync(
                creada.Solicitud.Id, e.Estudiante, comoEstudiante: true, comoCoordinador: false, CancellationToken.None);
            Assert.Equal(creada.Solicitud.FechaSolicitud, leida.Solicitud.FechaSolicitud);
            Assert.Equal(e.Apoyo, leida.Solicitud.CoordinadorApoyoId);

            PagedResult<SolicitudCambioDetalle> propias = await consultas.ListarPorEstudianteAsync(
                e.Estudiante, EstadoSolicitud.Pendiente, null, 1, 10, CancellationToken.None);
            Assert.Equal(creada.Solicitud.Id, Assert.Single(propias.Items).Solicitud.Id);
            PagedResult<SolicitudCambioDetalle> ajenas = await consultas.ListarPorEstudianteAsync(
                e.OtroEstudiante, null, null, 1, 10, CancellationToken.None);
            Assert.Empty(ajenas.Items);

            IReadOnlyList<CoordinadorApoyo> coordinadores = await consultas.ListarCoordinadoresApoyoAsync(
                e.Horario, e.Estudiante, CancellationToken.None);
            CoordinadorApoyo apoyo = Assert.Single(coordinadores);
            Assert.Equal(e.Apoyo, apoyo.Id);
            Assert.Equal("Apoyo", apoyo.Especialidad);

            // Sin apoyo disponible, el estudiante elige al que atienda el programa.
            Guid otroApoyo = await AgregarCoordinadorAsync($"Otro apoyo {e.Programa:N}", e.Programa);
            try
            {
                SolicitudCambioDetalle cambiada = await consultas.CambiarApoyoAsync(
                    creada.Solicitud.Id, new CambiarApoyoCommand(e.Estudiante, otroApoyo), CancellationToken.None);
                Assert.Equal(otroApoyo, cambiada.Solicitud.CoordinadorApoyoId);
                Assert.Equal($"Otro apoyo {e.Programa:N}", cambiada.NombreCoordinadorApoyo);
            }
            finally
            {
                await using var limpieza = new TimeblockDbContext(Opciones());
                await limpieza.SolicitudesCambio.Where(s => s.EstudianteId == e.Estudiante).ExecuteDeleteAsync();
                await BorrarCoordinadorAsync(limpieza, otroApoyo);
            }
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Crear_SinAsignacionOConOtraActiva_EsConflicto()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db = new TimeblockDbContext(Opciones());
            SolicitudesCambioService servicio = Servicio(db, DateTimeOffset.UtcNow);

            var sinAsignacion = await Assert.ThrowsAsync<ResourceConflictException>(() => servicio.CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.OtroHorario, "m", null), CancellationToken.None));
            Assert.Equal(SolicitudesCambioService.MensajeSinAsignacion, sinAsignacion.Message);

            await servicio.CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "m", null), CancellationToken.None);
            await Assert.ThrowsAsync<ResourceConflictException>(() => servicio.CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "otra", null), CancellationToken.None));

            // Otro estudiante con el mismo horario sí puede tener la suya.
            await servicio.CrearAsync(
                new CrearSolicitudCambioCommand(e.OtroEstudiante, e.Horario, "m", null), CancellationToken.None);
            Assert.Equal(2, await db.SolicitudesCambio.CountAsync(s => s.HorarioOriginalId == e.Horario));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    // ---------------------------------------------------------------- Reglas en PostgreSQL

    [PostgreSqlFact]
    public async Task Insertar_SinPasarPorLaApi_AplicaRII06YElEstadoInicial()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var conexion = await AbrirAsync();

            PostgresException rii06 = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertarAsync(conexion, e.Estudiante, e.OtroHorario));
            Assert.Equal(PostgresErrorCodes.CheckViolation, rii06.SqlState);
            Assert.StartsWith("RII06: ", rii06.MessageText, StringComparison.Ordinal);

            // La asignación debe estar vigente en el instante de la solicitud.
            PostgresException anterior = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertarAsync(conexion, e.Estudiante, e.Horario, fecha: $"'{e.Alta.AddMinutes(-1):O}'"));
            Assert.StartsWith("RII06: ", anterior.MessageText, StringComparison.Ordinal);

            PostgresException estado = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertarAsync(conexion, e.Estudiante, e.Horario, estado: "EN_REVISION"));
            Assert.StartsWith("SOLICITUD_CAMBIO: ", estado.MessageText, StringComparison.Ordinal);

            await InsertarAsync(conexion, e.Estudiante, e.Horario);
            PostgresException duplicada = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertarAsync(conexion, e.Estudiante, e.Horario));
            Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicada.SqlState);
            Assert.Equal(SolicitudCambioConfiguration.IndiceSolicitudActiva, duplicada.ConstraintName);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Apoyo_DebeAtenderElProgramaYNoSerElAsignado()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var conexion = await AbrirAsync();

            PostgresException asignado = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertarAsync(conexion, e.Estudiante, e.Horario, apoyo: e.Asignado));
            Assert.Contains("distinto del coordinador", asignado.MessageText, StringComparison.Ordinal);
            PostgresException ajeno = await Assert.ThrowsAsync<PostgresException>(() =>
                InsertarAsync(conexion, e.Estudiante, e.Horario, apoyo: e.Ajeno));
            Assert.Contains("atender el programa", ajeno.MessageText, StringComparison.Ordinal);

            Guid id = await InsertarAsync(conexion, e.Estudiante, e.Horario, apoyo: e.Apoyo);
            PostgresException cambio = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "idCoordinadorApoyo" = '{e.Ajeno}' WHERE "idSolicitud" = '{id}'"""));
            Assert.StartsWith("SOLICITUD_CAMBIO: ", cambio.MessageText, StringComparison.Ordinal);

            // El repositorio traduce el rechazo del trigger a un conflicto.
            await using var db = new TimeblockDbContext(Opciones());
            SolicitudCambio solicitud = await db.SolicitudesCambio.SingleAsync(s => s.Id == id);
            solicitud.CambiarApoyo(e.Asignado);
            var error = await Assert.ThrowsAsync<ResourceConflictException>(() =>
                new SolicitudCambioRepository(db).GuardarCambiosAsync(CancellationToken.None));
            Assert.Equal(SolicitudesCambioService.MensajeApoyoAsignado, error.Message);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task CicloDeEstados_ConcluidaEsInmutableYPermiteUnaNueva()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var conexion = await AbrirAsync();
            Guid id = await InsertarAsync(conexion, e.Estudiante, e.Horario);
            string donde = $"""WHERE "idSolicitud" = '{id}'""";

            PostgresException motivo = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "motivo" = 'otro' {donde}"""));
            Assert.StartsWith("SOLICITUD_CAMBIO: ", motivo.MessageText, StringComparison.Ordinal);

            await EjecutarAsync(conexion, $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'EN_REVISION' {donde}""");
            PostgresException retroceso = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'PENDIENTE' {donde}"""));
            Assert.StartsWith("SOLICITUD_CAMBIO: ", retroceso.MessageText, StringComparison.Ordinal);

            // Una solicitud concluida necesita fecha de resolución; aprobada o
            // rechazada, también resultado y resolutor; aprobada, horario nuevo.
            PostgresException sinFecha = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'CANCELADA' {donde}"""));
            Assert.Equal("CK_SOLICITUD_CAMBIO_Resolucion", sinFecha.ConstraintName);
            PostgresException sinResolutor = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'RECHAZADA', "fechaResolucion" = now(), "resultado" = 'No' {donde}"""));
            Assert.Equal("CK_SOLICITUD_CAMBIO_Resuelta", sinResolutor.ConstraintName);
            // Sin horario nuevo, el trigger de resolución la rechaza antes que la restricción.
            PostgresException sinHorarioNuevo = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'APROBADA', "fechaResolucion" = now(), "resultado" = 'Sí', "idCoordinadorResolutor" = '{e.Asignado}' {donde}"""));
            Assert.StartsWith("RII07: ", sinHorarioNuevo.MessageText, StringComparison.Ordinal);

            await EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'CANCELADA', "fechaResolucion" = now() {donde}""");
            PostgresException concluida = await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion,
                $"""UPDATE "SOLICITUD_CAMBIO" SET "idCoordinadorApoyo" = '{e.Apoyo}' {donde}"""));
            Assert.Contains("concluida", concluida.MessageText, StringComparison.Ordinal);

            // Cancelada la anterior, el estudiante puede presentar otra.
            await InsertarAsync(conexion, e.Estudiante, e.Horario);
            await using var db = new TimeblockDbContext(Opciones());
            Assert.Equal(
                [EstadoSolicitud.Cancelada, EstadoSolicitud.Pendiente],
                (await db.SolicitudesCambio.Where(s => s.EstudianteId == e.Estudiante).ToListAsync())
                    .Select(s => s.Estado)
                    .OrderBy(estado => estado != EstadoSolicitud.Cancelada));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    // ---------------------------------------------------------------- Concurrencia

    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AltasSimultaneas_DejanUnaSolaSolicitudActiva(bool confirmarPrimera)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var primera = new TimeblockDbContext(Opciones());
            await using var segunda = new TimeblockDbContext(Opciones());
            await using IDbContextTransaction transaccion = await primera.Database.BeginTransactionAsync();
            await Servicio(primera, DateTimeOffset.UtcNow).CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "primera", null), CancellationToken.None);

            segunda.Database.OpenConnection();
            Task<SolicitudCambioDetalle> otra = Servicio(segunda, DateTimeOffset.UtcNow).CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "segunda", null), CancellationToken.None);
            await EsperarBloqueoAsync(segunda, otra);

            if (confirmarPrimera)
            {
                await transaccion.CommitAsync();
                var error = await Assert.ThrowsAsync<ResourceConflictException>(() => otra);
                Assert.Equal(SolicitudesCambioService.MensajeSolicitudActiva, error.Message);
            }
            else
            {
                await transaccion.RollbackAsync();
                await otra;
            }

            await using var lectura = new TimeblockDbContext(Opciones());
            SolicitudCambio unica = await lectura.SolicitudesCambio.SingleAsync(s => s.EstudianteId == e.Estudiante);
            Assert.Equal(confirmarPrimera ? "primera" : "segunda", unica.Motivo);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AltaYCierreDeLaAsignacionSimultaneos_RespetanRII06(bool cerrarPrimero)
    {
        Escenario e = await CrearEscenarioAsync();
        DateTimeOffset cierre = DateTimeOffset.UtcNow;
        DateTimeOffset solicitud = cierre.AddSeconds(1);
        try
        {
            await using var primera = new TimeblockDbContext(Opciones());
            await using var segunda = new TimeblockDbContext(Opciones());
            await using IDbContextTransaction transaccion = await primera.Database.BeginTransactionAsync();

            if (cerrarPrimero)
            {
                await CerrarAsignacionAsync(primera, e, cierre);
                segunda.Database.OpenConnection();
                Task<SolicitudCambioDetalle> crear = Servicio(segunda, solicitud).CrearAsync(
                    new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "m", null), CancellationToken.None);
                await EsperarBloqueoAsync(segunda, crear);
                await transaccion.CommitAsync();

                var error = await Assert.ThrowsAsync<ResourceConflictException>(() => crear);
                Assert.Equal(SolicitudesCambioService.MensajeSinAsignacion, error.Message);
                await using var lectura = new TimeblockDbContext(Opciones());
                Assert.False(await lectura.SolicitudesCambio.AnyAsync(s => s.EstudianteId == e.Estudiante));
            }
            else
            {
                await Servicio(primera, solicitud).CrearAsync(
                    new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "m", null), CancellationToken.None);
                segunda.Database.OpenConnection();
                Task cerrar = CerrarAsignacionAsync(segunda, e, solicitud.AddSeconds(1));
                await EsperarBloqueoAsync(segunda, cerrar);
                await transaccion.CommitAsync();
                await cerrar;

                // La solicitud se presentó con la asignación vigente; el cierre
                // posterior no la invalida.
                await using var lectura = new TimeblockDbContext(Opciones());
                Assert.True(await lectura.SolicitudesCambio.AnyAsync(s => s.EstudianteId == e.Estudiante));
                Assert.NotNull((await lectura.Asignaciones.SingleAsync(a =>
                    a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario)).FechaFinAsignacion);
            }
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    // ---------------------------------------------------------------- Gestión y resolución (M6-20)

    [PostgreSqlFact]
    public async Task GestionarYAprobar_CierraLaAnteriorYCreaLaNuevaEnElMismoInstante()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db = new TimeblockDbContext(Opciones());
            SolicitudCambioDetalle creada = await Servicio(db, DateTimeOffset.UtcNow).CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "Choque con el trabajo", e.Apoyo),
                CancellationToken.None);
            Guid id = creada.Solicitud.Id;

            await using var bandejas = new TimeblockDbContext(Opciones());
            GestionSolicitudesCambioService consultas = Gestion(bandejas, DateTimeOffset.UtcNow);
            foreach (Guid coordinador in new[] { e.Asignado, e.Apoyo })
            {
                PagedResult<SolicitudCambioDetalle> bandeja = await consultas.ListarBandejaAsync(
                    coordinador, null, null, 1, 10, CancellationToken.None);
                SolicitudCambioDetalle fila = Assert.Single(bandeja.Items);
                Assert.Equal(id, fila.Solicitud.Id);
                Assert.Equal($"Estudiante {e.Estudiante:N}", fila.NombreEstudiante);
            }

            Assert.Empty((await consultas.ListarBandejaAsync(e.Ajeno, null, null, 1, 10, CancellationToken.None)).Items);
            DomainExceptionAssert(await Assert.ThrowsAsync<Domain.Common.DomainException>(() => consultas.ObtenerAsync(
                id, e.Ajeno, comoEstudiante: false, comoCoordinador: true, CancellationToken.None)));

            await using var revision = new TimeblockDbContext(Opciones());
            SolicitudCambioDetalle enRevision = await Gestion(revision, DateTimeOffset.UtcNow)
                .PonerEnRevisionAsync(id, e.Apoyo, CancellationToken.None);
            Assert.Equal(EstadoSolicitud.EnRevision, enRevision.Solicitud.Estado);

            DateTimeOffset instante = DateTimeOffset.UtcNow;
            await using var aprobacion = new TimeblockDbContext(Opciones());
            SolicitudCambioDetalle aprobada = await Gestion(aprobacion, instante).AprobarAsync(
                id, new AprobarSolicitudCommand(e.Asignado, e.OtroHorario, "Pasa al grupo de la tarde"),
                CancellationToken.None);
            Assert.Equal(EstadoSolicitud.Aprobada, aprobada.Solicitud.Estado);

            await using var lectura = new TimeblockDbContext(Opciones());
            SolicitudCambio guardada = await lectura.SolicitudesCambio.SingleAsync(s => s.Id == id);
            Assert.Equal(EstadoSolicitud.Aprobada, guardada.Estado);
            Assert.Equal(e.Asignado, guardada.CoordinadorResolutorId);
            Assert.Equal(e.OtroHorario, guardada.HorarioNuevoId);
            Assert.Equal("Pasa al grupo de la tarde", guardada.Resultado);
            DateTimeOffset resolucion = guardada.FechaResolucion!.Value;

            List<AsignacionHorario> asignaciones = await lectura.Asignaciones
                .Where(a => a.EstudianteId == e.Estudiante).ToListAsync();
            Assert.Equal(2, asignaciones.Count);
            Assert.Equal(resolucion, asignaciones.Single(a => a.HorarioId == e.Horario).FechaFinAsignacion);
            AsignacionHorario nueva = asignaciones.Single(a => a.HorarioId == e.OtroHorario);
            Assert.Equal(resolucion, nueva.FechaAsignacion);
            Assert.True(nueva.EstaAbierta);

            // Concluida, ya no se cancela ni se puede volver a aprobar.
            await using var despues = new TimeblockDbContext(Opciones());
            await Assert.ThrowsAsync<ResourceConflictException>(() => Gestion(despues, DateTimeOffset.UtcNow)
                .CancelarAsync(id, new CancelarSolicitudCommand(e.Estudiante, true, false, null), CancellationToken.None));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Aprobar_SiFallaLaNuevaAsignacion_NoCambiaNada()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db = new TimeblockDbContext(Opciones());
            Guid id = (await Servicio(db, DateTimeOffset.UtcNow).CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "m", null), CancellationToken.None))
                .Solicitud.Id;

            // Una asignación futura al horario nuevo, colada sin el trigger,
            // hace que falle la creación de la nueva después de cerrar la
            // anterior: es el fallo a mitad de la aprobación.
            await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "HORARIO_ESTUDIANTE" DISABLE TRIGGER "TR_HORARIO_ESTUDIANTE_Asignacion" """);
            try
            {
                await db.Database.ExecuteSqlAsync($"""
                    INSERT INTO "HORARIO_ESTUDIANTE" ("idEstudiante", "idHorario", "fechaAsignacion", "fechaFinAsignacion")
                    VALUES ({e.Estudiante}, {e.OtroHorario}, now() + interval '1 day', now() + interval '2 days')
                    """);
            }
            finally
            {
                await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "HORARIO_ESTUDIANTE" ENABLE TRIGGER "TR_HORARIO_ESTUDIANTE_Asignacion" """);
            }

            await using var aprobacion = new TimeblockDbContext(Opciones());
            var error = await Assert.ThrowsAsync<ResourceConflictException>(() =>
                Gestion(aprobacion, DateTimeOffset.UtcNow).AprobarAsync(
                    id, new AprobarSolicitudCommand(e.Asignado, e.OtroHorario, null), CancellationToken.None));
            Assert.Equal("El estudiante ya tiene asignado este horario.", error.Message);

            await using var lectura = new TimeblockDbContext(Opciones());
            Assert.Equal(EstadoSolicitud.Pendiente, (await lectura.SolicitudesCambio.SingleAsync(s => s.Id == id)).Estado);
            Assert.True((await lectura.Asignaciones.SingleAsync(a =>
                a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario)).EstaAbierta);
            Assert.Equal(1, await lectura.Asignaciones.CountAsync(a =>
                a.EstudianteId == e.Estudiante && a.HorarioId == e.OtroHorario));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancelacionYAprobacionSimultaneas_SoloSeAplicaLaPrimera(bool cancelarPrimero)
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var db = new TimeblockDbContext(Opciones());
            Guid id = (await Servicio(db, DateTimeOffset.UtcNow).CrearAsync(
                new CrearSolicitudCambioCommand(e.Estudiante, e.Horario, "m", null), CancellationToken.None))
                .Solicitud.Id;

            await using var primera = new TimeblockDbContext(Opciones());
            await using var segunda = new TimeblockDbContext(Opciones());
            await using IDbContextTransaction transaccion = await primera.Database.BeginTransactionAsync();
            var cancelar = new CancelarSolicitudCommand(e.Estudiante, true, false, "Ya no lo necesito");
            var aprobar = new AprobarSolicitudCommand(e.Asignado, e.OtroHorario, null);

            if (cancelarPrimero)
            {
                await Gestion(primera, DateTimeOffset.UtcNow).CancelarAsync(id, cancelar, CancellationToken.None);
            }
            else
            {
                await Gestion(primera, DateTimeOffset.UtcNow).AprobarAsync(id, aprobar, CancellationToken.None);
            }

            segunda.Database.OpenConnection();
            Task<SolicitudCambioDetalle> otra = cancelarPrimero
                ? Gestion(segunda, DateTimeOffset.UtcNow).AprobarAsync(id, aprobar, CancellationToken.None)
                : Gestion(segunda, DateTimeOffset.UtcNow).CancelarAsync(id, cancelar, CancellationToken.None);
            await EsperarBloqueoAsync(segunda, otra);
            await transaccion.CommitAsync();

            var error = await Assert.ThrowsAsync<ResourceConflictException>(() => otra);
            Assert.Equal(GestionSolicitudesCambioService.MensajeConcluida, error.Message);

            await using var lectura = new TimeblockDbContext(Opciones());
            Assert.Equal(
                cancelarPrimero ? EstadoSolicitud.Cancelada : EstadoSolicitud.Aprobada,
                (await lectura.SolicitudesCambio.SingleAsync(s => s.Id == id)).Estado);
            Assert.Equal(cancelarPrimero, (await lectura.Asignaciones.SingleAsync(a =>
                a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario)).EstaAbierta);
            Assert.Equal(!cancelarPrimero, await lectura.Asignaciones.AnyAsync(a =>
                a.EstudianteId == e.Estudiante && a.HorarioId == e.OtroHorario));
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    [PostgreSqlFact]
    public async Task Resolver_SinPasarPorLaApi_ExigeResolutorHabilitadoYRII07()
    {
        Escenario e = await CrearEscenarioAsync();
        try
        {
            await using var conexion = await AbrirAsync();
            Guid id = await InsertarAsync(conexion, e.Estudiante, e.Horario);
            string donde = $"""WHERE "idSolicitud" = '{id}'""";

            async Task<string> FallaAsync(string sql) =>
                (await Assert.ThrowsAsync<PostgresException>(() => EjecutarAsync(conexion, sql))).MessageText;

            // Ni un coordinador ajeno ni uno que no es el asignado ni el apoyo.
            Assert.StartsWith("SOLICITUD_CAMBIO: Solo el coordinador asignado", await FallaAsync(
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'RECHAZADA', "fechaResolucion" = now(), "resultado" = 'No', "idCoordinadorResolutor" = '{e.Ajeno}' {donde}"""),
                StringComparison.Ordinal);
            Assert.StartsWith("SOLICITUD_CAMBIO: Solo el coordinador asignado", await FallaAsync(
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'RECHAZADA', "fechaResolucion" = now(), "resultado" = 'No', "idCoordinadorResolutor" = '{e.Apoyo}' {donde}"""),
                StringComparison.Ordinal);

            // Elegido como apoyo pero con la autorización retirada, tampoco.
            await EjecutarAsync(conexion, $"""UPDATE "SOLICITUD_CAMBIO" SET "idCoordinadorApoyo" = '{e.Apoyo}' {donde}""");
            await EjecutarAsync(conexion, """INSERT INTO "FECHA" ("fecha") VALUES (current_date - 1) ON CONFLICT DO NOTHING""");
            await EjecutarAsync(conexion, $"""UPDATE "COORDINADOR_EN_PROGRAMA" SET "fechaFin" = current_date - 1 WHERE "idCoordinador" = '{e.Apoyo}'""");
            Assert.StartsWith("SOLICITUD_CAMBIO: El coordinador que resuelve", await FallaAsync(
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'RECHAZADA', "fechaResolucion" = now(), "resultado" = 'No', "idCoordinadorResolutor" = '{e.Apoyo}' {donde}"""),
                StringComparison.Ordinal);
            await EjecutarAsync(conexion, $"""UPDATE "COORDINADOR_EN_PROGRAMA" SET "fechaFin" = NULL WHERE "idCoordinador" = '{e.Apoyo}'""");

            Assert.StartsWith("SOLICITUD_CAMBIO: El coordinador debe indicar el motivo", await FallaAsync(
                $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'CANCELADA', "fechaResolucion" = now(), "idCoordinadorResolutor" = '{e.Asignado}' {donde}"""),
                StringComparison.Ordinal);

            // Aprobar sin actualizar las asignaciones incumple RII07.
            string aprobar = $"""UPDATE "SOLICITUD_CAMBIO" SET "estadoSolicitud" = 'APROBADA', "fechaResolucion" = '2030-01-01T00:00:00Z', "resultado" = 'Sí', "idCoordinadorResolutor" = '{e.Asignado}', "idHorarioNuevo" = '{e.OtroHorario}' {donde}""";
            Assert.StartsWith("RII07: Al aprobar, la asignación al horario original", await FallaAsync(aprobar),
                StringComparison.Ordinal);

            await EjecutarAsync(conexion, "BEGIN");
            await EjecutarAsync(conexion, $"""UPDATE "HORARIO_ESTUDIANTE" SET "fechaFinAsignacion" = '2030-01-01T00:00:00Z' WHERE "idEstudiante" = '{e.Estudiante}' AND "idHorario" = '{e.Horario}'""");
            Assert.StartsWith("RII07: Al aprobar, debe crearse", await FallaAsync(aprobar), StringComparison.Ordinal);
            await EjecutarAsync(conexion, "ROLLBACK");

            // Cerrar, crear y resolver en una transacción cumple RII07.
            await EjecutarAsync(conexion, "BEGIN");
            await EjecutarAsync(conexion, $"""UPDATE "HORARIO_ESTUDIANTE" SET "fechaFinAsignacion" = '2030-01-01T00:00:00Z' WHERE "idEstudiante" = '{e.Estudiante}' AND "idHorario" = '{e.Horario}'""");
            await EjecutarAsync(conexion, $"""INSERT INTO "HORARIO_ESTUDIANTE" ("idEstudiante", "idHorario", "fechaAsignacion") VALUES ('{e.Estudiante}', '{e.OtroHorario}', '2030-01-01T00:00:00Z')""");
            await EjecutarAsync(conexion, aprobar);
            await EjecutarAsync(conexion, "COMMIT");

            await using var db = new TimeblockDbContext(Opciones());
            Assert.Equal(EstadoSolicitud.Aprobada, (await db.SolicitudesCambio.SingleAsync(s => s.Id == id)).Estado);
        }
        finally
        {
            await LimpiarAsync(e);
        }
    }

    private static void DomainExceptionAssert(Domain.Common.DomainException error) =>
        Assert.Equal(Domain.Common.TipoErrorDominio.AutorizacionNegocio, error.Tipo);

    // ---------------------------------------------------------------- Apoyo

    private static SolicitudesCambioService Servicio(TimeblockDbContext db, DateTimeOffset ahora) =>
        new(new SolicitudCambioRepository(db), new RelojFijoInfra(ahora));

    private static GestionSolicitudesCambioService Gestion(TimeblockDbContext db, DateTimeOffset ahora) =>
        new(new SolicitudCambioRepository(db), new RelojFijoInfra(ahora));

    private static async Task CerrarAsignacionAsync(TimeblockDbContext db, Escenario e, DateTimeOffset instante)
    {
        AsignacionHorario asignacion = await db.Asignaciones.SingleAsync(a =>
            a.EstudianteId == e.Estudiante && a.HorarioId == e.Horario && a.FechaFinAsignacion == null);
        asignacion.Cerrar(instante);
        await new AsignacionRepository(db).GuardarCambiosAsync(CancellationToken.None);
    }

    private static async Task<NpgsqlConnection> AbrirAsync()
    {
        var conexion = new NpgsqlConnection(Conexion);
        await conexion.OpenAsync();
        return conexion;
    }

    private static async Task<Guid> InsertarAsync(
        NpgsqlConnection conexion,
        Guid estudiante,
        Guid horario,
        string estado = "PENDIENTE",
        Guid? apoyo = null,
        string fecha = "now()")
    {
        Guid id = Guid.NewGuid();
        string valorApoyo = apoyo is { } a ? $"'{a}'" : "NULL";
        await EjecutarAsync(conexion, $"""
            INSERT INTO "SOLICITUD_CAMBIO"
                ("idSolicitud", "idEstudiante", "idHorarioOriginal", "fechaSolicitud", "estadoSolicitud", "motivo", "idCoordinadorApoyo")
            VALUES ('{id}', '{estudiante}', '{horario}', {fecha}, '{estado}', 'Motivo', {valorApoyo})
            """);
        return id;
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

    private static DbContextOptions<TimeblockDbContext> Opciones() =>
        new DbContextOptionsBuilder<TimeblockDbContext>().UseNpgsql(Conexion).Options;

    private static async Task<Guid> AgregarCoordinadorAsync(string nombre, Guid? programa)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Guid id = Guid.NewGuid();
        PersonaPersistenceRows filas = PersonaPersistenceMapper.ToRows(
            Persona.Crear(id, nombre, new PerfilCoordinador(nombre.Split(' ')[0])));
        db.Personas.Add(filas.Persona);
        db.Coordinadores.Add(filas.Coordinador!);
        if (programa is { } p)
        {
            db.Autorizaciones.Add(new AutorizacionCoordinador(
                id, p, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-30), null, puedeGenerar: true, puedeValidar: true));
        }

        await db.SaveChangesAsync();
        return id;
    }

    private static async Task BorrarCoordinadorAsync(TimeblockDbContext db, Guid id)
    {
        await db.Autorizaciones.Where(a => a.CoordinadorId == id).ExecuteDeleteAsync();
        await db.Coordinadores.Where(c => c.IdCoordinador == id).ExecuteDeleteAsync();
        await db.Personas.Where(p => p.IdPersona == id).ExecuteDeleteAsync();
    }

    /// <summary>
    /// Programa con su coordinador asignado, un coordinador de apoyo que lo
    /// atiende y otro que no, dos estudiantes matriculados y asignados a un
    /// horario aprobado, y otro horario aprobado sin asignar.
    /// </summary>
    private static async Task<Escenario> CrearEscenarioAsync()
    {
        await using var db = new TimeblockDbContext(Opciones());
        await db.Database.MigrateAsync();

        var programa = Domain.Catalogo.ProgramaAcademico.Crear(
            Guid.NewGuid(), $"Solicitudes {Guid.NewGuid():N}", "Plan 2026");
        db.Programas.Add(programa);
        await db.SaveChangesAsync();

        Guid asignado = await AgregarCoordinadorAsync($"Asignado {programa.Id:N}", programa.Id);
        Guid apoyo = await AgregarCoordinadorAsync($"Apoyo {programa.Id:N}", programa.Id);
        Guid ajeno = await AgregarCoordinadorAsync($"Ajeno {programa.Id:N}", null);

        Guid jefe = Guid.NewGuid();
        PersonaPersistenceRows filasJefe = PersonaPersistenceMapper.ToRows(
            Persona.Crear(jefe, $"Jefe solicitudes {programa.Id:N}", new PerfilJefeDepartamento()));
        db.Personas.Add(filasJefe.Persona);
        db.JefesDepartamento.Add(filasJefe.JefeDepartamento!);

        Guid[] estudiantes = [Guid.NewGuid(), Guid.NewGuid()];
        foreach (Guid estudiante in estudiantes)
        {
            PersonaPersistenceRows filas = PersonaPersistenceMapper.ToRows(Persona.Crear(
                estudiante, $"Estudiante {estudiante:N}", new PerfilEstudiante(20, "C311", asignado)));
            db.Personas.Add(filas.Persona);
            db.Estudiantes.Add(filas.Estudiante!);
        }

        await db.SaveChangesAsync();
        db.Matriculas.AddRange(estudiantes.Select(estudiante =>
            new Domain.Matriculas.Matricula(estudiante, programa.Id)));

        AutorizacionCoordinador autorizacion =
            await db.Autorizaciones.AsNoTracking().SingleAsync(a => a.CoordinadorId == asignado);
        Horario[] horarios =
        [
            Horario.Crear(Guid.NewGuid(), DateTimeOffset.UtcNow, "2026-2027", programa.Id, asignado, autorizacion),
            Horario.Crear(Guid.NewGuid(), DateTimeOffset.UtcNow, "2026-2027", programa.Id, asignado, autorizacion),
        ];
        db.Horarios.AddRange(horarios);
        await db.SaveChangesAsync();

        // Solo se llega a APROBADO con la revisión del jefe (M6-14).
        Guid[] ids = horarios.Select(h => h.Id).ToArray();
        await db.Database.ExecuteSqlAsync(
            $"""UPDATE "HORARIO" SET "estadoHorario" = 'EN_REVISION' WHERE "idHorario" = ANY({ids})""");
        db.ChangeTracker.Clear();
        var revisiones = new RevisionRepository(db);
        foreach (Guid horario in ids)
        {
            await revisiones.RegistrarAsync(
                Revision.Crear(Guid.NewGuid(), horario, jefe, DateTimeOffset.UtcNow, DecisionRevision.Aprobado, null, null),
                CancellationToken.None);
        }

        DateTimeOffset alta = DateTimeOffset.UtcNow.AddHours(-1);
        db.Asignaciones.AddRange(estudiantes.Select(estudiante =>
            AsignacionHorario.Crear(estudiante, horarios[0].Id, alta)));
        await db.SaveChangesAsync();

        return new Escenario(
            programa.Id, asignado, apoyo, ajeno, jefe, estudiantes[0], estudiantes[1],
            horarios[0].Id, horarios[1].Id, alta);
    }

    private static async Task LimpiarAsync(Escenario e)
    {
        await using var db = new TimeblockDbContext(Opciones());
        Guid[] estudiantes = [e.Estudiante, e.OtroEstudiante];

        await db.SolicitudesCambio.Where(s => estudiantes.Contains(s.EstudianteId)).ExecuteDeleteAsync();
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
        await db.Estudiantes.Where(x => estudiantes.Contains(x.IdEstudiante)).ExecuteDeleteAsync();
        await db.Personas.Where(p => estudiantes.Contains(p.IdPersona)).ExecuteDeleteAsync();
        foreach (Guid coordinador in new[] { e.Asignado, e.Apoyo, e.Ajeno })
        {
            await BorrarCoordinadorAsync(db, coordinador);
        }

        await db.JefesDepartamento.Where(j => j.IdJefeDepartamento == e.Jefe).ExecuteDeleteAsync();
        await db.Personas.Where(p => p.IdPersona == e.Jefe).ExecuteDeleteAsync();
        await db.Programas.Where(p => p.Id == e.Programa).ExecuteDeleteAsync();
    }

    private sealed class RelojFijoInfra(DateTimeOffset ahora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => ahora;
    }
}
