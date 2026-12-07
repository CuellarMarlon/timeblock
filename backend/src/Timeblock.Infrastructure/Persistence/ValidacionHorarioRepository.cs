using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Infrastructure.Persistence;

public sealed class ValidacionHorarioRepository(TimeblockDbContext db) : IValidacionHorarioRepository
{
    public Task<ValidacionHorario?> ObtenerAsync(Guid horarioId, CancellationToken ct) =>
        db.Validaciones.AsNoTracking().SingleOrDefaultAsync(v => v.HorarioId == horarioId, ct);

    public async Task CambiarEstadoAsync(Horario esperado, Guid actorId, DateOnly hoy, AccionHorario accion, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(esperado);
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct) : null;
        Horario actual = await BloquearHorarioAsync(esperado.Id, ct);
        if (!esperado.TieneMismaProgramacion(actual))
            throw new ResourceConflictException("El horario cambió durante la operación. Vuelve a cargarlo.");
        if (actual.CoordinadorId != actorId)
            throw new DomainException("Solo el creador puede modificar el estado del horario.", TipoErrorDominio.AutorizacionNegocio);

        if (accion == AccionHorario.Enviar)
        {
            _ = await BuscarAutorizacionAsync(actorId, actual.ProgramaId, hoy, requiereValidar: false, ct);
            actual.EnviarAValidacion();
        }
        else if (accion == AccionHorario.Devolver) actual.DevolverParaCorreccion();
        else if (accion == AccionHorario.Cancelar) actual.Cancelar();
        else throw new InvalidRequestException("La acción del horario no es válida.");

        await db.SaveChangesAsync(ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    public async Task<ValidacionHorario> ValidarAsync(Guid horarioId, Guid actorId, DateTimeOffset ahora,
        string? observaciones, CancellationToken ct)
    {
        await using var tx = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(ct) : null;
        Horario horario = await BloquearHorarioAsync(horarioId, ct);
        DateOnly hoy = DateOnly.FromDateTime(ahora.UtcDateTime);
        AutorizacionCoordinador autorizacion = await BuscarAutorizacionAsync(actorId, horario.ProgramaId, hoy, requiereValidar: true, ct);
        horario.ValidarYEnviarARevision();
        var registro = ValidacionHorario.Crear(Guid.NewGuid(), horario.Id, horario.ProgramaId, actorId,
            autorizacion.FechaInicio, ahora, observaciones);
        db.Validaciones.Add(registro);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { throw new ResourceConflictException("El horario ya tiene una validación.", ex); }
        if (tx is not null) await tx.CommitAsync(ct);
        return registro;
    }

    private async Task<Horario> BloquearHorarioAsync(Guid horarioId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM \"HORARIO\" WHERE \"idHorario\" = {horarioId} FOR UPDATE", ct);
        return await db.Horarios.Include(h => h.Bloques).SingleOrDefaultAsync(h => h.Id == horarioId, ct)
            ?? throw new ResourceNotFoundException("El horario indicado no existe.");
    }

    private async Task<AutorizacionCoordinador> BuscarAutorizacionAsync(
        Guid actor, Guid programa, DateOnly fecha, bool requiereValidar, CancellationToken ct)
    {
        var autorizaciones = await db.Autorizaciones.FromSqlInterpolated($"""
            SELECT * FROM "COORDINADOR_EN_PROGRAMA"
            WHERE "idCoordinador" = {actor} AND "idPrograma" = {programa}
              AND "fechaInicio" <= {fecha} AND ("fechaFin" IS NULL OR "fechaFin" >= {fecha})
            ORDER BY "fechaInicio" DESC FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        return autorizaciones.FirstOrDefault(a => !requiereValidar || a.PuedeValidar)
            ?? throw new DomainException("El coordinador no tiene una autorización vigente para esta operación.", TipoErrorDominio.AutorizacionNegocio);
    }
}
