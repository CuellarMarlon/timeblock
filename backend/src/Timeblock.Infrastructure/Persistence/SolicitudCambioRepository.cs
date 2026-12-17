using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Solicitudes;
using Timeblock.Infrastructure.Persistence.Configurations;

namespace Timeblock.Infrastructure.Persistence;

public sealed class SolicitudCambioRepository(TimeblockDbContext db) : ISolicitudCambioRepository
{
    /// <summary>
    /// Prefijos de los mensajes de los triggers de SOLICITUD_CAMBIO y de
    /// HORARIO_ESTUDIANTE, que intervienen al aprobar. El texto que sigue al
    /// prefijo es el motivo que se muestra.
    /// </summary>
    private static readonly string[] PrefijosSolicitud =
        ["SOLICITUD_CAMBIO: ", "RII06: ", "RII07: ", "ASIGNACION_HORARIO: ", "RII08: "];

    public Task<HorarioSolicitable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        db.Horarios
            .AsNoTracking()
            .Where(horario => horario.Id == horarioId)
            .Select(horario => new HorarioSolicitable(
                horario.Id, horario.ProgramaId, horario.PeriodoAcademico, horario.Estado))
            .SingleOrDefaultAsync(ct);

    public async Task<Guid?> ObtenerCoordinadorAsignadoAsync(Guid estudianteId, CancellationToken ct) =>
        await db.Estudiantes
            .Where(estudiante => estudiante.IdEstudiante == estudianteId)
            .Select(estudiante => (Guid?)estudiante.CoordinadorAsignadoId)
            .SingleOrDefaultAsync(ct);

    public Task<bool> TieneAsignacionVigenteAsync(
        Guid estudianteId,
        Guid horarioId,
        DateTimeOffset instante,
        CancellationToken ct) =>
        db.Asignaciones.AnyAsync(
            asignacion => asignacion.EstudianteId == estudianteId
                && asignacion.HorarioId == horarioId
                && asignacion.FechaAsignacion <= instante
                && (asignacion.FechaFinAsignacion == null || asignacion.FechaFinAsignacion > instante),
            ct);

    public Task<bool> ExisteSolicitudActivaAsync(Guid estudianteId, Guid horarioOriginalId, CancellationToken ct) =>
        db.SolicitudesCambio.AnyAsync(
            solicitud => solicitud.EstudianteId == estudianteId
                && solicitud.HorarioOriginalId == horarioOriginalId
                && (solicitud.Estado == EstadoSolicitud.Pendiente || solicitud.Estado == EstadoSolicitud.EnRevision),
            ct);

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct) =>
        db.Coordinadores.AnyAsync(
            coordinador => coordinador.IdCoordinador == coordinadorId
                && db.Personas.Any(persona => persona.IdPersona == coordinadorId && persona.Activo),
            ct);

    public Task<bool> AtiendeProgramaAsync(Guid coordinadorId, Guid programaId, DateOnly fecha, CancellationToken ct) =>
        db.Autorizaciones.AnyAsync(
            autorizacion => autorizacion.CoordinadorId == coordinadorId
                && autorizacion.ProgramaId == programaId
                && autorizacion.FechaInicio <= fecha
                && (autorizacion.FechaFin == null || autorizacion.FechaFin >= fecha),
            ct);

    public async Task<IReadOnlyList<CoordinadorApoyo>> ListarCoordinadoresDelProgramaAsync(
        Guid programaId,
        DateOnly fecha,
        CancellationToken ct) =>
        await db.Coordinadores
            .AsNoTracking()
            .Where(coordinador => db.Autorizaciones.Any(autorizacion =>
                autorizacion.CoordinadorId == coordinador.IdCoordinador
                && autorizacion.ProgramaId == programaId
                && autorizacion.FechaInicio <= fecha
                && (autorizacion.FechaFin == null || autorizacion.FechaFin >= fecha)))
            .Join(
                db.Personas.Where(persona => persona.Activo),
                coordinador => coordinador.IdCoordinador,
                persona => persona.IdPersona,
                (coordinador, persona) => new
                {
                    coordinador.IdCoordinador,
                    persona.NombrePersona,
                    coordinador.Especialidad,
                })
            .OrderBy(fila => fila.NombrePersona)
            .ThenBy(fila => fila.IdCoordinador)
            .Select(fila => new CoordinadorApoyo(fila.IdCoordinador, fila.NombrePersona, fila.Especialidad))
            .ToListAsync(ct);

    public async Task AgregarAsync(SolicitudCambio solicitud, CancellationToken ct)
    {
        db.SolicitudesCambio.Add(solicitud);
        try
        {
            await GuardarCambiosAsync(ct);
        }
        catch
        {
            db.Entry(solicitud).State = EntityState.Detached;
            throw;
        }
    }

    public async Task<T> EnTransaccionAsync<T>(Func<Task<T>> operacion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(operacion);
        if (db.Database.CurrentTransaction is not null)
        {
            return await operacion();
        }

        await using var transaccion = await db.Database.BeginTransactionAsync(ct);
        try
        {
            T resultado = await operacion();
            await transaccion.CommitAsync(ct);
            return resultado;
        }
        catch
        {
            // Lo que quedó pendiente en el contexto no debe guardarse después.
            db.ChangeTracker.Clear();
            throw;
        }
    }

    public async Task<SolicitudCambio?> BloquearAsync(Guid solicitudId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM \"SOLICITUD_CAMBIO\" WHERE \"idSolicitud\" = {solicitudId} FOR UPDATE", ct);
        SolicitudCambio? solicitud = await db.SolicitudesCambio
            .SingleOrDefaultAsync(fila => fila.Id == solicitudId, ct);
        if (solicitud is not null)
        {
            // Si ya estaba en el contexto, se leen los valores confirmados
            // después de obtener el bloqueo.
            await db.Entry(solicitud).ReloadAsync(ct);
        }

        return solicitud;
    }

    public Task<AsignacionHorario?> ObtenerAsignacionAbiertaAsync(
        Guid estudianteId,
        Guid horarioId,
        CancellationToken ct) =>
        db.Asignaciones.SingleOrDefaultAsync(
            asignacion => asignacion.EstudianteId == estudianteId
                && asignacion.HorarioId == horarioId
                && asignacion.FechaFinAsignacion == null,
            ct);

    public async Task AgregarAsignacionAsync(AsignacionHorario asignacion, CancellationToken ct)
    {
        db.Asignaciones.Add(asignacion);
        await GuardarCambiosAsync(ct);
    }

    public Task<SolicitudCambioDetalle?> ObtenerDetalleAsync(Guid solicitudId, CancellationToken ct) =>
        Filas(db.SolicitudesCambio.AsNoTracking().Where(solicitud => solicitud.Id == solicitudId))
            .Select(fila => new SolicitudCambioDetalle(
                fila.Solicitud,
                fila.ProgramaId,
                fila.PeriodoAcademico,
                fila.NombreCoordinadorApoyo,
                fila.NombreEstudiante))
            .SingleOrDefaultAsync(ct);

    public async Task GuardarCambiosAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.CheckViolation,
        } error && MotivoDelTrigger(error.MessageText) is { } motivo)
        {
            throw new ResourceConflictException(motivo, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: SolicitudCambioConfiguration.IndiceSolicitudActiva,
        })
        {
            throw new ResourceConflictException(SolicitudesCambioService.MensajeSolicitudActiva, ex);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ResourceConflictException(
                "El estudiante ya tiene una asignación a ese horario con la misma fecha.", ex);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            throw new ResourceConflictException(
                "La solicitud hace referencia a datos que cambiaron o ya no existen.", ex);
        }
    }

    public async Task<PagedResult<SolicitudCambioDetalle>> ListarAsync(
        SolicitudCambioFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        IQueryable<SolicitudCambio> consulta = db.SolicitudesCambio.AsNoTracking();

        if (filter.EstudianteId is { } estudianteId)
        {
            consulta = consulta.Where(solicitud => solicitud.EstudianteId == estudianteId);
        }

        if (filter.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = filter.AccesoEn
                ?? throw new ArgumentException("Falta la fecha de acceso del coordinador.", nameof(filter));
            consulta = consulta.Where(solicitud =>
                (solicitud.CoordinadorApoyoId == coordinador
                    || db.Estudiantes.Any(estudiante => estudiante.IdEstudiante == solicitud.EstudianteId
                        && estudiante.CoordinadorAsignadoId == coordinador))
                && db.Horarios.Any(horario => horario.Id == solicitud.HorarioOriginalId
                    && db.Autorizaciones.Any(autorizacion => autorizacion.CoordinadorId == coordinador
                        && autorizacion.ProgramaId == horario.ProgramaId
                        && autorizacion.FechaInicio <= fecha
                        && (autorizacion.FechaFin == null || autorizacion.FechaFin >= fecha))));
        }

        if (filter.Estado is { } estado)
        {
            consulta = consulta.Where(solicitud => solicitud.Estado == estado);
        }

        if (filter.HorarioOriginalId is { } horarioId)
        {
            consulta = consulta.Where(solicitud => solicitud.HorarioOriginalId == horarioId);
        }

        return await Filas(consulta)
            .OrderByDescending(fila => fila.Solicitud.FechaSolicitud)
            .ThenBy(fila => fila.Solicitud.Id)
            .Select(fila => new SolicitudCambioDetalle(
                fila.Solicitud,
                fila.ProgramaId,
                fila.PeriodoAcademico,
                fila.NombreCoordinadorApoyo,
                fila.NombreEstudiante))
            .ToPagedResultAsync(page, ct);
    }

    private IQueryable<FilaSolicitud> Filas(IQueryable<SolicitudCambio> solicitudes) =>
        solicitudes.Join(
            db.Horarios,
            solicitud => solicitud.HorarioOriginalId,
            horario => horario.Id,
            (solicitud, horario) => new FilaSolicitud
            {
                Solicitud = solicitud,
                ProgramaId = horario.ProgramaId,
                PeriodoAcademico = horario.PeriodoAcademico,
                NombreCoordinadorApoyo = db.Personas
                    .Where(persona => persona.IdPersona == solicitud.CoordinadorApoyoId)
                    .Select(persona => persona.NombrePersona)
                    .FirstOrDefault(),
                NombreEstudiante = db.Personas
                    .Where(persona => persona.IdPersona == solicitud.EstudianteId)
                    .Select(persona => persona.NombrePersona)
                    .First(),
            });

    private static string? MotivoDelTrigger(string mensaje) =>
        PrefijosSolicitud
            .Where(prefijo => mensaje.StartsWith(prefijo, StringComparison.Ordinal))
            .Select(prefijo => mensaje[prefijo.Length..])
            .FirstOrDefault();

    private sealed class FilaSolicitud
    {
        public required SolicitudCambio Solicitud { get; init; }

        public required Guid ProgramaId { get; init; }

        public required string PeriodoAcademico { get; init; }

        public string? NombreCoordinadorApoyo { get; init; }

        public required string NombreEstudiante { get; init; }
    }
}
