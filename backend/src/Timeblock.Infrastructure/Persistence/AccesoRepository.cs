using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Seguridad;

namespace Timeblock.Infrastructure.Persistence;

public sealed class AccesoRepository(TimeblockDbContext db) : IAccesoRepository
{
    public Task<bool> AtiendeProgramaAsync(Guid coordinadorId, Guid programaId, DateOnly fecha, CancellationToken ct) =>
        db.Autorizaciones.AnyAsync(a => a.CoordinadorId == coordinadorId && a.ProgramaId == programaId &&
            a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha), ct);

    public Task<bool> AtiendeEstudianteAsync(Guid coordinadorId, Guid estudianteId, DateOnly fecha, CancellationToken ct) =>
        db.Matriculas.AnyAsync(m => m.EstudianteId == estudianteId && db.Autorizaciones.Any(a =>
            a.CoordinadorId == coordinadorId && a.ProgramaId == m.ProgramaId &&
            a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha)), ct);

    public Task<bool> ComparteProgramaAsync(Guid coordinadorId, Guid otroCoordinadorId, DateOnly fecha, CancellationToken ct) =>
        db.Autorizaciones.AnyAsync(otra => otra.CoordinadorId == otroCoordinadorId &&
            otra.FechaInicio <= fecha && (otra.FechaFin == null || otra.FechaFin >= fecha) &&
            db.Autorizaciones.Any(propia => propia.CoordinadorId == coordinadorId && propia.ProgramaId == otra.ProgramaId &&
                propia.FechaInicio <= fecha && (propia.FechaFin == null || propia.FechaFin >= fecha)), ct);
}
