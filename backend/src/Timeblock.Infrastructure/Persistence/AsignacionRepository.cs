using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Personas;

namespace Timeblock.Infrastructure.Persistence;

public sealed class AsignacionRepository(TimeblockDbContext db) : IAsignacionRepository
{
    /// <summary>
    /// Prefijos de los mensajes de los triggers de HORARIO_ESTUDIANTE. El texto
    /// que sigue al prefijo es el motivo que se muestra.
    /// </summary>
    private static readonly string[] PrefijosAsignacion = ["ASIGNACION_HORARIO: ", "RII08: "];

    public Task<HorarioAsignable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        db.Horarios
            .AsNoTracking()
            .Where(horario => horario.Id == horarioId)
            .Select(horario => new HorarioAsignable(
                horario.Id, horario.ProgramaId, horario.PeriodoAcademico, horario.Estado))
            .SingleOrDefaultAsync(ct);

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct) =>
        db.Coordinadores.AnyAsync(coordinador => coordinador.IdCoordinador == coordinadorId, ct);

    public Task<bool> ExisteEstudianteAsync(Guid estudianteId, CancellationToken ct) =>
        db.Estudiantes.AnyAsync(estudiante => estudiante.IdEstudiante == estudianteId, ct);

    public async Task<IReadOnlyList<AutorizacionCoordinador>> ObtenerAutorizacionesAsync(
        Guid coordinadorId,
        Guid programaId,
        CancellationToken ct) =>
        await db.Autorizaciones
            .AsNoTracking()
            .Where(autorizacion => autorizacion.CoordinadorId == coordinadorId
                && autorizacion.ProgramaId == programaId)
            .ToListAsync(ct);

    public async Task<IReadOnlySet<Guid>> ObtenerEstudiantesExistentesAsync(
        IReadOnlyCollection<Guid> estudiantesIds,
        CancellationToken ct)
    {
        Guid[] ids = estudiantesIds.ToArray();
        return (await db.Estudiantes
                .Where(estudiante => ids.Contains(estudiante.IdEstudiante))
                .Select(estudiante => estudiante.IdEstudiante)
                .ToListAsync(ct))
            .ToHashSet();
    }

    public async Task<IReadOnlySet<Guid>> ObtenerMatriculadosAsync(
        Guid programaId,
        IReadOnlyCollection<Guid> estudiantesIds,
        CancellationToken ct)
    {
        Guid[] ids = estudiantesIds.ToArray();
        return (await db.Matriculas
                .Where(matricula => matricula.ProgramaId == programaId && ids.Contains(matricula.EstudianteId))
                .Select(matricula => matricula.EstudianteId)
                .ToListAsync(ct))
            .ToHashSet();
    }

    public async Task<IReadOnlyList<AsignacionHorario>> ObtenerAsignacionesAsync(
        IReadOnlyCollection<Guid> estudiantesIds,
        Guid programaId,
        string periodoAcademico,
        CancellationToken ct)
    {
        Guid[] ids = estudiantesIds.ToArray();
        return await db.Asignaciones
            .AsNoTracking()
            .Where(asignacion => ids.Contains(asignacion.EstudianteId)
                && db.Horarios.Any(horario => horario.Id == asignacion.HorarioId
                    && horario.ProgramaId == programaId
                    && horario.PeriodoAcademico == periodoAcademico))
            .ToListAsync(ct);
    }

    public async Task AgregarAsync(AsignacionHorario asignacion, CancellationToken ct)
    {
        db.Asignaciones.Add(asignacion);
        try
        {
            await GuardarCambiosAsync(ct);
        }
        catch
        {
            // Cada estudiante se guarda por separado: la asignación rechazada
            // no debe volver a intentarse con la siguiente.
            db.Entry(asignacion).State = EntityState.Detached;
            throw;
        }
    }

    public Task<AsignacionHorario?> ObtenerAbiertaAsync(
        Guid horarioId,
        Guid estudianteId,
        CancellationToken ct) =>
        db.Asignaciones.SingleOrDefaultAsync(
            asignacion => asignacion.HorarioId == horarioId
                && asignacion.EstudianteId == estudianteId
                && asignacion.FechaFinAsignacion == null,
            ct);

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
                "La asignación hace referencia a datos que cambiaron o ya no existen.", ex);
        }
    }

    public async Task<PagedResult<AsignacionDetalle>> ListarAsync(
        AsignacionFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        IQueryable<AsignacionHorario> consulta = db.Asignaciones.AsNoTracking();

        if (filter.HorarioId is { } horarioId)
        {
            consulta = consulta.Where(asignacion => asignacion.HorarioId == horarioId);
        }

        if (filter.EstudianteId is { } estudianteId)
        {
            consulta = consulta.Where(asignacion => asignacion.EstudianteId == estudianteId);
        }

        if (filter.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = filter.AccesoEn
                ?? throw new ArgumentException("Falta la fecha de acceso del coordinador.", nameof(filter));
            consulta = consulta.Where(asignacion => db.Horarios.Any(horario =>
                horario.Id == asignacion.HorarioId && db.Autorizaciones.Any(autorizacion =>
                    autorizacion.CoordinadorId == coordinador
                    && autorizacion.ProgramaId == horario.ProgramaId
                    && autorizacion.FechaInicio <= fecha
                    && (autorizacion.FechaFin == null || autorizacion.FechaFin >= fecha))));
        }

        DateTimeOffset instante = filter.Instante;
        if (filter.Vigentes is true)
        {
            consulta = consulta.Where(asignacion => asignacion.FechaAsignacion <= instante
                && (asignacion.FechaFinAsignacion == null || asignacion.FechaFinAsignacion > instante));
        }
        else if (filter.Vigentes is false)
        {
            consulta = consulta.Where(asignacion => asignacion.FechaAsignacion > instante
                || asignacion.FechaFinAsignacion <= instante);
        }

        return await consulta
            .Join(
                db.Horarios,
                asignacion => asignacion.HorarioId,
                horario => horario.Id,
                (asignacion, horario) => new
                {
                    Asignacion = asignacion,
                    horario.ProgramaId,
                    horario.PeriodoAcademico,
                })
            .Join(db.Programas.AsNoTracking(), fila => fila.ProgramaId, programa => programa.Id,
                (fila, programa) => new { fila.Asignacion, fila.ProgramaId, fila.PeriodoAcademico, ProgramaNombre = programa.Nombre })
            .OrderByDescending(fila => fila.Asignacion.FechaAsignacion)
            .ThenBy(fila => fila.Asignacion.EstudianteId)
            .ThenBy(fila => fila.Asignacion.HorarioId)
            .Select(fila => new AsignacionDetalle(fila.Asignacion, fila.ProgramaId, fila.PeriodoAcademico, fila.ProgramaNombre))
            .ToPagedResultAsync(page, ct);
    }

    private static string? MotivoDelTrigger(string mensaje) =>
        PrefijosAsignacion
            .Where(prefijo => mensaje.StartsWith(prefijo, StringComparison.Ordinal))
            .Select(prefijo => mensaje[prefijo.Length..])
            .FirstOrDefault();
}
