using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Asistencias;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Common;

namespace Timeblock.Infrastructure.Persistence;

public sealed class AsistenciaRepository(TimeblockDbContext db) : IAsistenciaRepository
{
    public Task<Guid?> ObtenerProgramaAsync(Guid horarioId, CancellationToken ct) =>
        db.Horarios.AsNoTracking().Where(h => h.Id == horarioId).Select(h => (Guid?)h.ProgramaId).SingleOrDefaultAsync(ct);

    public async Task<ResultadoAsistencia> RegistrarAsync(Guid actorId, Guid estudianteId, Guid horarioId, Guid bloqueId,
        DateOnly fecha, EstadoAsistencia estado, DateTimeOffset ahora, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Guid programa = await ObtenerProgramaAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException("El horario indicado no existe.");
        DateOnly hoy = DateOnly.FromDateTime(ahora.UtcDateTime);
        var autorizacion = await db.Autorizaciones.FromSqlInterpolated($"""
            SELECT * FROM "COORDINADOR_EN_PROGRAMA"
            WHERE "idCoordinador" = {actorId} AND "idPrograma" = {programa}
              AND "fechaInicio" <= {hoy} AND ("fechaFin" IS NULL OR "fechaFin" >= {hoy})
            FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        if (autorizacion.Count == 0)
            throw new DomainException("El coordinador no atiende el programa del horario.", TipoErrorDominio.AutorizacionNegocio);

        // Comparte el orden de bloqueo por estudiante con las asignaciones de #96.
        var estudiante = await db.Estudiantes.FromSqlInterpolated(
            $"SELECT * FROM \"ESTUDIANTE\" WHERE \"idEstudiante\" = {estudianteId} FOR UPDATE")
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (estudiante is null) throw new ResourceNotFoundException("El estudiante indicado no existe.");
        bool imparticion = await db.BloquesEnHorario.AnyAsync(b => b.HorarioId == horarioId && b.BloqueId == bloqueId &&
            b.Fecha == fecha && b.HoraInicio != null && b.HoraFin != null && b.AulaId != null, ct);
        if (!imparticion) throw new ResourceNotFoundException("No existe una impartición completa para los datos indicados.");

        bool asignado = await Asignados(horarioId, fecha).AnyAsync(id => id == estudianteId, ct);
        if (!asignado) throw new ResourceConflictException("El estudiante no tenía una asignación vigente a ese horario en la fecha de impartición.");

        Asistencia? asistencia = await db.Asistencias.SingleOrDefaultAsync(a => a.EstudianteId == estudianteId &&
            a.HorarioId == horarioId && a.BloqueId == bloqueId && a.Fecha == fecha, ct);
        bool creada = asistencia is null;
        if (asistencia is null)
        {
            asistencia = Asistencia.Crear(estudianteId, horarioId, bloqueId, fecha, estado, ahora);
            db.Asistencias.Add(asistencia);
        }
        else if (asistencia.Estado != estado) asistencia.Actualizar(estado, ahora);

        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException error &&
            error.SqlState == PostgresErrorCodes.CheckViolation && error.MessageText.StartsWith("ASISTENCIA_RII05:", StringComparison.Ordinal))
        { throw new ResourceConflictException("La asignación o impartición cambió durante el registro de asistencia.", ex); }
        await tx.CommitAsync(ct);
        return new ResultadoAsistencia(asistencia, creada);
    }

    public async Task<AsistenciaConsulta?> ObtenerAsync(Guid estudianteId, Guid horarioId, Guid bloqueId, DateOnly fecha, CancellationToken ct)
    {
        if (!await ExisteImparticionAsync(horarioId, bloqueId, fecha, ct) ||
            !await Asignados(horarioId, fecha).AnyAsync(id => id == estudianteId, ct)) return null;
        EstadoAsistencia? estado = await db.Asistencias.AsNoTracking()
            .Where(a => a.EstudianteId == estudianteId && a.HorarioId == horarioId && a.BloqueId == bloqueId && a.Fecha == fecha)
            .Select(a => (EstadoAsistencia?)a.Estado).SingleOrDefaultAsync(ct);
        return new AsistenciaConsulta(horarioId, bloqueId, fecha, estudianteId, estado);
    }

    public async Task<PagedResult<AsistenciaEstudiante>> ListarPorImparticionAsync(
        Guid horarioId, Guid bloqueId, DateOnly fecha, PageRequest page, CancellationToken ct)
    {
        if (!await ExisteImparticionAsync(horarioId, bloqueId, fecha, ct))
            throw new ResourceNotFoundException("No existe una impartición completa para los datos indicados.");
        var asignados = Asignados(horarioId, fecha);
        var query = db.Personas.AsNoTracking().Where(p => asignados.Contains(p.IdPersona))
            .OrderBy(p => p.NombrePersona).ThenBy(p => p.IdPersona)
            .Select(p => new AsistenciaEstudiante(p.IdPersona, p.NombrePersona,
                db.Asistencias.Where(a => a.EstudianteId == p.IdPersona && a.HorarioId == horarioId &&
                    a.BloqueId == bloqueId && a.Fecha == fecha).Select(a => (EstadoAsistencia?)a.Estado).SingleOrDefault()));
        return await query.ToPagedResultAsync(page, ct);
    }

    private IQueryable<Guid> Asignados(Guid horarioId, DateOnly fecha)
    {
        DateTimeOffset inicio = new(fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        DateTimeOffset fin = fecha == DateOnly.MaxValue ? DateTimeOffset.MaxValue : inicio.AddDays(1);
        return db.Asignaciones.AsNoTracking().Where(a => a.HorarioId == horarioId && a.FechaAsignacion < fin &&
            (a.FechaFinAsignacion == null || (a.FechaFinAsignacion > inicio && a.FechaFinAsignacion > a.FechaAsignacion)))
            .Select(a => a.EstudianteId).Distinct();
    }

    private Task<bool> ExisteImparticionAsync(Guid horarioId, Guid bloqueId, DateOnly fecha, CancellationToken ct) =>
        db.BloquesEnHorario.AsNoTracking().AnyAsync(b => b.HorarioId == horarioId && b.BloqueId == bloqueId &&
            b.Fecha == fecha && b.HoraInicio != null && b.HoraFin != null && b.AulaId != null, ct);

    public async Task<PagedResult<Asistencia>> ListarAsync(AsistenciaFilter filtro, PageRequest page, CancellationToken ct)
    {
        IQueryable<Asistencia> query = db.Asistencias.AsNoTracking();
        if (filtro.EstudianteId is { } estudiante) query = query.Where(a => a.EstudianteId == estudiante);
        if (filtro.HorarioId is { } horario) query = query.Where(a => a.HorarioId == horario);
        if (filtro.BloqueId is { } bloque) query = query.Where(a => a.BloqueId == bloque);
        if (filtro.Fecha is { } fecha) query = query.Where(a => a.Fecha == fecha);
        if (filtro.Desde is { } desde) query = query.Where(a => a.Fecha >= desde);
        if (filtro.Hasta is { } hasta) query = query.Where(a => a.Fecha <= hasta);
        if (filtro.Estado is { } estado) query = query.Where(a => a.Estado == estado);
        if (filtro.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly hoy = filtro.FechaAutorizacion;
            query = query.Where(a => db.Horarios.Any(h => h.Id == a.HorarioId && db.Autorizaciones.Any(aut =>
                aut.CoordinadorId == coordinador && aut.ProgramaId == h.ProgramaId && aut.FechaInicio <= hoy &&
                (aut.FechaFin == null || aut.FechaFin >= hoy))));
        }
        return await query.OrderByDescending(a => a.Fecha).ThenBy(a => a.HorarioId)
            .ThenBy(a => a.BloqueId).ThenBy(a => a.EstudianteId).ToPagedResultAsync(page, ct);
    }
}
