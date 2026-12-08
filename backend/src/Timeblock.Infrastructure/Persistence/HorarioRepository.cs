using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Persistence.Configurations;

namespace Timeblock.Infrastructure.Persistence;

public sealed class HorarioRepository(TimeblockDbContext db) : IHorarioRepository
{
    public Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct) =>
        db.Programas.AnyAsync(programa => programa.Id == programaId, ct);

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct) =>
        db.Coordinadores.AnyAsync(coordinador => coordinador.IdCoordinador == coordinadorId, ct);

    public async Task<IReadOnlyList<AutorizacionCoordinador>> ObtenerAutorizacionesAsync(
        Guid coordinadorId,
        Guid programaId,
        CancellationToken ct) =>
        await db.Autorizaciones
            .AsNoTracking()
            .Where(autorizacion => autorizacion.CoordinadorId == coordinadorId
                && autorizacion.ProgramaId == programaId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<BloqueContenido>> ObtenerBloquesAsync(
        IReadOnlyCollection<Guid> bloquesIds,
        CancellationToken ct)
    {
        Guid[] ids = bloquesIds.ToArray();

        return await db.Bloques
            .AsNoTracking()
            .Include(bloque => bloque.Programas)
            .Where(bloque => ids.Contains(bloque.Id))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlySet<Guid>> ObtenerAulasExistentesAsync(
        IReadOnlyCollection<Guid> aulasIds,
        CancellationToken ct)
    {
        Guid[] ids = aulasIds.ToArray();

        return (await db.Aulas
                .AsNoTracking()
                .Where(aula => ids.Contains(aula.IdAula))
                .Select(aula => aula.IdAula)
                .ToListAsync(ct))
            .ToHashSet();
    }

    /// <summary>
    /// El horario y sus asociaciones se guardan con una sola llamada a
    /// <c>SaveChangesAsync</c>, que PostgreSQL ejecuta en una transacción: si
    /// algo falla no queda un horario parcial. El contexto agrega en esa misma
    /// operación las fechas que aún no existan.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> ObtenerAulasAsync(CancellationToken ct) =>
        await db.Aulas.AsNoTracking().OrderBy(aula => aula.IdAula).Select(aula => aula.IdAula).ToListAsync(ct);

    public async Task<IReadOnlyList<ImparticionOcupada>> ObtenerImparticionesOcupadasAsync(
        DateOnly desde, DateOnly hasta, Guid? excluirHorarioId, CancellationToken ct)
    {
        IQueryable<BloqueEnHorario> consulta = db.BloquesEnHorario
            .AsNoTracking()
            .Where(b => b.AulaId != null && b.HoraInicio != null && b.HoraFin != null &&
                        b.Fecha >= desde && b.Fecha <= hasta);
        if (excluirHorarioId is { } excluido)
        {
            consulta = consulta.Where(b => b.HorarioId != excluido);
        }

        var filas = await consulta
            .Select(b => new { AulaId = b.AulaId!.Value, b.Fecha, Inicio = b.HoraInicio!.Value, Fin = b.HoraFin!.Value })
            .ToListAsync(ct);
        return filas.Select(f => new ImparticionOcupada(f.AulaId, f.Fecha, f.Inicio, f.Fin)).ToList();
    }

    /// <summary>
    /// El horario y sus asociaciones se guardan con una sola llamada a
    /// <c>SaveChangesAsync</c>, que PostgreSQL ejecuta en una transacción: si
    /// algo falla no queda un horario parcial. El contexto agrega en esa misma
    /// operación las fechas que aún no existan.
    /// </summary>
    public async Task AgregarAsync(Horario horario, CancellationToken ct)
    {
        db.Horarios.Add(horario);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (Traducir(ex) is { } conflicto)
        {
            throw conflicto;
        }
    }

    /// <summary>
    /// Sustituye período, criterios e imparticiones en una transacción: bloquea
    /// la fila del horario, borra sus imparticiones, guarda las nuevas y
    /// confirma. Ante cualquier error la transacción se deshace y el horario
    /// conserva su programación anterior.
    /// </summary>
    public async Task ReemplazarProgramacionAsync(
        Horario versionEsperada,
        PeriodoAcademico periodo,
        ParametrosGeneracion parametros,
        IReadOnlyList<ClaseProgramada> clases,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionEsperada);
        Guid horarioId = versionEsperada.Id;
        // Si el llamador ya abrió una transacción (por ejemplo, otra operación del
        // mismo caso de uso), se participa en ella en lugar de abrir otra.
        await using var propia = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct)
            : null;
        try
        {
            // Serializa regeneraciones y correcciones simultáneas del mismo horario.
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM \"HORARIO\" WHERE \"idHorario\" = {horarioId} FOR UPDATE", ct);

            Horario actual = await db.Horarios.AsNoTracking().Include(h => h.Bloques)
                .SingleOrDefaultAsync(h => h.Id == horarioId, ct)
                ?? throw new ResourceNotFoundException($"No existe el horario '{horarioId}'.");
            if (!versionEsperada.TieneMismaProgramacion(actual))
                throw new ResourceConflictException("El horario cambió durante la operación. Vuelve a cargarlo e inténtalo de nuevo.");

            Horario horario = await db.Horarios.SingleOrDefaultAsync(h => h.Id == horarioId, ct)
                ?? throw new ResourceNotFoundException($"No existe el horario '{horarioId}'.");

            await db.BloquesEnHorario.Where(b => b.HorarioId == horarioId).ExecuteDeleteAsync(ct);
            horario.ReemplazarProgramacion(periodo, parametros, clases);

            await db.SaveChangesAsync(ct);
            if (propia is not null) await propia.CommitAsync(ct);
        }
        catch (DbUpdateException ex) when (Traducir(ex) is { } conflicto)
        {
            throw conflicto;
        }
    }

    private static ResourceConflictException? Traducir(DbUpdateException ex)
    {
        if (ex.InnerException is not PostgresException error) return null;

        if (OcupaAulaOcupada(error))
        {
            return new ResourceConflictException(
                "El aula ya tiene otra impartición que se solapa con ese intervalo.", ex);
        }
        if (error is { SqlState: PostgresErrorCodes.ExclusionViolation, ConstraintName: RestriccionesImparticion.HorarioSinSolapes })
        {
            return new ResourceConflictException(
                "La impartición se solapa con otra del mismo horario en esa fecha.", ex);
        }
        if (error.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return new ResourceConflictException("El horario entra en conflicto con datos ya existentes.", ex);
        }
        if (error.SqlState == PostgresErrorCodes.CheckViolation &&
            error.MessageText.StartsWith("AUTORIZACION_HORARIO:", StringComparison.Ordinal))
        {
            return new ResourceConflictException("La autorización cambió y ya no permite crear este horario.", ex);
        }
        if (error.SqlState == PostgresErrorCodes.ForeignKeyViolation)
        {
            return new ResourceConflictException(
                "El horario hace referencia a datos que cambiaron o ya no existen.", ex);
        }
        return null;
    }

    /// <summary>
    /// RII04: la restricción de exclusión rechaza intervalos solapados en la
    /// misma aula y fecha, y el índice único de la clave alternativa del
    /// diseño, dos imparticiones que empiezan a la vez en la misma aula.
    /// </summary>
    private static bool OcupaAulaOcupada(PostgresException error) =>
        (error.SqlState == PostgresErrorCodes.ExclusionViolation &&
         error.ConstraintName == RestriccionesImparticion.AulaSinSolapes) ||
        (error.SqlState == PostgresErrorCodes.UniqueViolation &&
         error.ConstraintName == RestriccionesImparticion.AulaFechaHoraInicio);

    public Task<Horario?> ObtenerAsync(Guid horarioId, CancellationToken ct) =>
        db.Horarios
            .AsNoTracking()
            .Include(horario => horario.Bloques)
            .SingleOrDefaultAsync(horario => horario.Id == horarioId, ct);

    public async Task<PagedResult<Horario>> ListarAsync(
        HorarioFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        IQueryable<Horario> consulta = db.Horarios
            .AsNoTracking()
            .Include(horario => horario.Bloques);

        if (filter.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = filter.VigenteEn ?? throw new InvalidOperationException("La fecha de autorización es obligatoria.");
            consulta = consulta.Where(horario => db.Autorizaciones.Any(a =>
                a.CoordinadorId == coordinador && a.ProgramaId == horario.ProgramaId &&
                a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha)));
        }

        if (filter.ProgramaId is { } programaId)
        {
            consulta = consulta.Where(horario => horario.ProgramaId == programaId);
        }

        if (filter.PeriodoAcademico is { } periodo)
        {
            consulta = consulta.Where(horario => horario.PeriodoAcademico == periodo);
        }

        if (filter.Estado is { } estado)
        {
            consulta = consulta.Where(horario => horario.Estado == estado);
        }

        return await consulta
            .OrderByDescending(horario => horario.FechaCreacion)
            .ThenBy(horario => horario.Id)
            .ToPagedResultAsync(page, ct);
    }
}
