using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Matriculas;
using Timeblock.Domain.Matriculas;

namespace Timeblock.Infrastructure.Persistence;

public sealed class MatriculaRepository(TimeblockDbContext db) : IMatriculaRepository
{
    public Task<bool> ExistePersonaAsync(Guid id, CancellationToken ct) =>
        db.Personas.AnyAsync(x => x.IdPersona == id, ct);

    public Task<bool> ExisteEstudianteAsync(Guid id, CancellationToken ct) =>
        db.Estudiantes.AnyAsync(x => x.IdEstudiante == id, ct);

    public Task<bool> ExisteProgramaAsync(Guid id, CancellationToken ct) =>
        db.Programas.AnyAsync(x => x.Id == id, ct);

    public Task<bool> ExisteAsync(Guid estudianteId, Guid programaId, CancellationToken ct) =>
        db.Matriculas.AnyAsync(x => x.EstudianteId == estudianteId && x.ProgramaId == programaId, ct);

    public async Task AgregarAsync(Matricula matricula, CancellationToken ct)
    {
        db.Matriculas.Add(matricula);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Otra solicitud guardó la misma pareja entre la comprobación y el guardado.
            db.Entry(matricula).State = EntityState.Detached;
            throw new ResourceConflictException("El estudiante ya está matriculado en ese programa.", ex);
        }
    }

    /// <summary>
    /// PostgreSQL rechaza la baja si el estudiante tiene asignaciones activas
    /// en el programa, también si se crean a la vez que se intenta la baja.
    /// </summary>
    public async Task<bool> EliminarAsync(Guid estudianteId, Guid programaId, CancellationToken ct)
    {
        try
        {
            int eliminadas = await db.Matriculas
                .Where(matricula =>
                    matricula.EstudianteId == estudianteId &&
                    matricula.ProgramaId == programaId)
                .ExecuteDeleteAsync(ct);

            return eliminadas > 0;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.CheckViolation &&
                                           ex.MessageText.StartsWith(PrefijoAsignacionActiva, StringComparison.Ordinal))
        {
            throw new ResourceConflictException(ex.MessageText[PrefijoAsignacionActiva.Length..], ex);
        }
    }

    private const string PrefijoAsignacionActiva = "ASIGNACION_ACTIVA: ";

    public Task<PagedResult<Matricula>> ListarPorProgramaAsync(Guid programaId, PageRequest page, CancellationToken ct) =>
        db.Matriculas.AsNoTracking()
            .Where(x => x.ProgramaId == programaId)
            .OrderBy(x => x.EstudianteId)
            .ToPagedResultAsync(page, ct);

    public Task<PagedResult<Matricula>> ListarPorEstudianteAsync(Guid estudianteId, PageRequest page, CancellationToken ct) =>
        db.Matriculas.AsNoTracking()
            .Where(x => x.EstudianteId == estudianteId)
            .OrderBy(x => x.ProgramaId)
            .ToPagedResultAsync(page, ct);
    
    public Task<PagedResult<Matricula>> ListarAsync(Guid? estudianteId, Guid? programaId, PageRequest page,
        CancellationToken ct, Guid? coordinadorConAcceso = null, DateOnly? vigenteEn = null)
    {
        var consulta = db.Matriculas.AsNoTracking().AsQueryable();

        if (coordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = vigenteEn ?? throw new InvalidOperationException("La fecha de autorización es obligatoria.");
            consulta = consulta.Where(m => db.Autorizaciones.Any(a =>
                a.CoordinadorId == coordinador && a.ProgramaId == m.ProgramaId &&
                a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha)));
        }

        if (estudianteId.HasValue)
        {
            consulta = consulta.Where(matricula => matricula.EstudianteId == estudianteId.Value);
        }

        if (programaId.HasValue)
        {
            consulta = consulta.Where(matricula => matricula.ProgramaId == programaId.Value);
        }

        return consulta
            .OrderBy(matricula => matricula.EstudianteId)
            .ThenBy(matricula => matricula.ProgramaId)
            .ToPagedResultAsync(page, ct);
    }
}
