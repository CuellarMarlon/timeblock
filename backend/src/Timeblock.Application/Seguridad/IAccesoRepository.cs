namespace Timeblock.Application.Seguridad;

/// <summary>Consultas necesarias para comprobar el alcance de un coordinador.</summary>
public interface IAccesoRepository
{
    Task<bool> AtiendeProgramaAsync(Guid coordinadorId, Guid programaId, DateOnly fecha, CancellationToken ct);

    Task<bool> AtiendeEstudianteAsync(Guid coordinadorId, Guid estudianteId, DateOnly fecha, CancellationToken ct);

    Task<bool> ComparteProgramaAsync(Guid coordinadorId, Guid otroCoordinadorId, DateOnly fecha, CancellationToken ct);
}
