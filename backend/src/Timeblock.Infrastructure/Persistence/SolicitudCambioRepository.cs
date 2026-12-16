using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Solicitudes;
using Timeblock.Infrastructure.Persistence.Configurations;

namespace Timeblock.Infrastructure.Persistence;

public sealed class SolicitudCambioRepository(TimeblockDbContext db) : ISolicitudCambioRepository
{
    /// <summary>
    /// Prefijos de los mensajes del trigger de SOLICITUD_CAMBIO. El texto que
    /// sigue al prefijo es el motivo que se muestra.
    /// </summary>
    private static readonly string[] PrefijosSolicitud = ["SOLICITUD_CAMBIO: ", "RII06: "];

    public Task<HorarioSolicitable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        db.Horarios
            .AsNoTracking()
            .Where(horario => horario.Id == horarioId)
            .Select(horario => new HorarioSolicitable(horario.Id, horario.ProgramaId, horario.PeriodoAcademico))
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

    public Task<SolicitudCambio?> ObtenerAsync(Guid solicitudId, CancellationToken ct) =>
        db.SolicitudesCambio.SingleOrDefaultAsync(solicitud => solicitud.Id == solicitudId, ct);

    public Task<SolicitudCambioDetalle?> ObtenerDetalleAsync(Guid solicitudId, CancellationToken ct) =>
        Filas(db.SolicitudesCambio.AsNoTracking().Where(solicitud => solicitud.Id == solicitudId))
            .Select(fila => new SolicitudCambioDetalle(
                fila.Solicitud, fila.ProgramaId, fila.PeriodoAcademico, fila.NombreCoordinadorApoyo))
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
        IQueryable<SolicitudCambio> consulta = db.SolicitudesCambio
            .AsNoTracking()
            .Where(solicitud => solicitud.EstudianteId == filter.EstudianteId);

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
                fila.Solicitud, fila.ProgramaId, fila.PeriodoAcademico, fila.NombreCoordinadorApoyo))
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
    }
}
