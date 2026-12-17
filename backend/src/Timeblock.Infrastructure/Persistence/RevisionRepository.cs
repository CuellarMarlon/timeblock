using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Revisiones;
using Timeblock.Domain.Horarios;

namespace Timeblock.Infrastructure.Persistence;

public sealed class RevisionRepository(TimeblockDbContext db) : IRevisionRepository
{
    public Task<bool> ExisteJefeAsync(Guid personaId, CancellationToken ct) =>
        db.Set<JefeDepartamentoPerfilRecord>().AnyAsync(jefe => jefe.IdJefeDepartamento == personaId, ct);

    /// <summary>
    /// Bloquea la fila del horario, comprueba que siga en <c>EN_REVISION</c>, guarda la
    /// revisión y cambia el estado, todo en una transacción. La revisión se guarda
    /// antes que el cambio de estado porque la base exige que exista para permitirlo.
    /// </summary>
    public async Task RegistrarAsync(Revision revision, CancellationToken ct)
    {
        await using var propia = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            await BloquearHorarioAsync(revision.HorarioId, ct);
            Horario horario = await db.Horarios.SingleOrDefaultAsync(h => h.Id == revision.HorarioId, ct)
                ?? throw new ResourceNotFoundException($"No existe el horario '{revision.HorarioId}'.");
            if (horario.Estado != EstadoHorario.EnRevision)
            {
                throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido,
                    $"Solo se puede revisar un horario en EN_REVISION y este está en {horario.Estado}.");
            }

            db.Revisiones.Add(revision);
            await db.SaveChangesAsync(ct);

            if (revision.Decision == DecisionRevision.Aprobado) horario.Aprobar();
            else horario.SolicitarRegeneracion();
            await db.SaveChangesAsync(ct);

            if (propia is not null) await propia.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (Traducir(ex) is { } traducida)
        {
            throw traducida;
        }
    }

    /// <summary>
    /// Bloquea el horario original, comprueba que siga en <c>REQUIERE_REGENERACION</c> y
    /// que la revisión no tenga ya sustituto, guarda el sustituto y solo entonces pasa
    /// el original a <c>RECHAZADO</c>, todo en una transacción: si algo falla no queda
    /// ni el sustituto ni el cambio de estado.
    /// </summary>
    public async Task AgregarSustitutoAsync(Horario sustituto, CancellationToken ct)
    {
        Guid revisionId = sustituto.RevisionOrigenId
            ?? throw new InvalidOperationException("El sustituto debe indicar su revisión de origen.");

        await using var propia = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            Guid originalId = await db.Revisiones.AsNoTracking()
                .Where(r => r.Id == revisionId).Select(r => r.HorarioId).SingleOrDefaultAsync(ct);
            if (originalId == Guid.Empty)
                throw new ResourceNotFoundException($"No existe la revisión '{revisionId}'.");

            await BloquearHorarioAsync(originalId, ct);
            Horario original = await db.Horarios.SingleAsync(h => h.Id == originalId, ct);
            if (await db.Horarios.AnyAsync(h => h.RevisionOrigenId == revisionId, ct))
            {
                throw new ProblemaRevisionException(TipoProblemaRevision.SustitutoExistente,
                    "La revisión ya originó un horario sustituto.");
            }
            if (original.Estado != EstadoHorario.RequiereRegeneracion)
            {
                throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido,
                    $"El horario original debe estar en REQUIERE_REGENERACION y está en {original.Estado}.");
            }

            // Libera las aulas del original dentro de la misma transacción. Si el sustituto
            // falla, el rollback conserva las imparticiones originales.
            await db.Database.ExecuteSqlRawAsync(
                "SET LOCAL timeblock.reemplazar_horario = 'on'", ct);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM \"BLOQUE_EN_HORARIO\" WHERE \"idHorario\" = {originalId}", ct);
            db.Horarios.Add(sustituto);
            await db.SaveChangesAsync(ct);

            original.Rechazar();
            await db.SaveChangesAsync(ct);

            if (propia is not null) await propia.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (Traducir(ex) is { } traducida)
        {
            throw traducida;
        }
    }

    public async Task<RevisionDetalle?> ObtenerAsync(Guid revisionId, CancellationToken ct)
    {
        // El filtro va antes de proyectar: EF Core no traduce una condición sobre
        // las propiedades de la fila ya construida (incluye una subconsulta).
        var filas = await (from r in db.Revisiones.AsNoTracking()
                           join h in db.Horarios.AsNoTracking() on r.HorarioId equals h.Id
                           where r.Id == revisionId
                           select new Fila(
                               r, h.ProgramaId, h.Estado,
                               db.Horarios.Where(s => s.RevisionOrigenId == r.Id).Select(s => (Guid?)s.Id).FirstOrDefault()))
                          .ToListAsync(ct);
        return filas.Select(Mapear).SingleOrDefault();
    }

    public async Task<PagedResult<RevisionDetalle>> ListarAsync(
        RevisionFilter filter, PageRequest page, CancellationToken ct)
    {
        // Igual que en ObtenerAsync: los filtros se aplican sobre las entidades y
        // la fila (con su subconsulta del sustituto) se proyecta al final.
        var consulta = from r in db.Revisiones.AsNoTracking()
                       join h in db.Horarios.AsNoTracking() on r.HorarioId equals h.Id
                       select new { Revision = r, h.ProgramaId, h.Estado };

        if (filter.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = filter.VigenteEn ?? throw new InvalidOperationException("La fecha de autorización es obligatoria.");
            consulta = consulta.Where(f => db.Autorizaciones.Any(a =>
                a.CoordinadorId == coordinador && a.ProgramaId == f.ProgramaId &&
                a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha)));
        }
        if (filter.HorarioId is { } horarioId) consulta = consulta.Where(f => f.Revision.HorarioId == horarioId);
        if (filter.ProgramaId is { } programaId) consulta = consulta.Where(f => f.ProgramaId == programaId);
        if (filter.Decision is { } decision) consulta = consulta.Where(f => f.Revision.Decision == decision);
        if (filter.PendienteRegeneracion is true)
        {
            consulta = consulta.Where(f => f.Revision.Decision == DecisionRevision.SolicitarNuevaGeneracion &&
                                           f.Estado == EstadoHorario.RequiereRegeneracion);
        }

        int total = await consulta.CountAsync(ct);
        var filas = await consulta
            .OrderByDescending(f => f.Revision.Fecha).ThenBy(f => f.Revision.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .Select(f => new Fila(
                f.Revision, f.ProgramaId, f.Estado,
                db.Horarios.Where(s => s.RevisionOrigenId == f.Revision.Id).Select(s => (Guid?)s.Id).FirstOrDefault()))
            .ToListAsync(ct);
        return new PagedResult<RevisionDetalle>(filas.Select(Mapear).ToList(), page.Page, page.PageSize, total);
    }

    private sealed record Fila(Revision Revision, Guid ProgramaId, EstadoHorario Estado, Guid? Sustituto);

    private static RevisionDetalle Mapear(Fila fila) =>
        new(fila.Revision, fila.ProgramaId, fila.Estado, fila.Sustituto);

    /// <summary>Serializa las operaciones concurrentes sobre un mismo horario hasta el fin de la transacción.</summary>
    private Task<int> BloquearHorarioAsync(Guid horarioId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM \"HORARIO\" WHERE \"idHorario\" = {horarioId} FOR UPDATE", ct);

    private static Exception? Traducir(DbUpdateException ex)
    {
        if (ex.InnerException is not PostgresException error) return null;

        if (error is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UX_REVISION_Horario" })
        {
            return new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido,
                "El horario ya fue revisado por otra solicitud.");
        }
        if (error is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "UX_HORARIO_RevisionOrigen" })
        {
            return new ProblemaRevisionException(TipoProblemaRevision.SustitutoExistente,
                "La revisión ya originó un horario sustituto.");
        }
        if (error.SqlState == PostgresErrorCodes.CheckViolation &&
            error.MessageText.StartsWith("REVISION_", StringComparison.Ordinal))
        {
            return new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido, error.MessageText);
        }
        if (error.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return new ResourceConflictException("La operación hace referencia a datos que cambiaron o ya no existen.", ex);
        }
        // El sustituto también puede chocar con las restricciones de aulas del horario.
        if (error.SqlState == PostgresErrorCodes.ExclusionViolation)
        {
            return new ResourceConflictException("Un aula ya está ocupada por otra impartición en ese intervalo.", ex);
        }
        if (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return new ResourceConflictException("El horario sustituto entra en conflicto con datos ya existentes.", ex);
        }
        return null;
    }
}
