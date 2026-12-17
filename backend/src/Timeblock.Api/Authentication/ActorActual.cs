using Timeblock.Application.Cuentas;
using Timeblock.Application.Seguridad;

namespace Timeblock.Api.Authentication;

/// <summary>Identidad comprobada por la autenticación de la petición.</summary>
public interface IActorActual
{
    Guid PersonaId { get; }
    DateOnly FechaUtc { get; }
    Task<bool> AtiendeProgramaAsync(Guid programaId, CancellationToken ct);
    Task<bool> AtiendeEstudianteAsync(Guid estudianteId, CancellationToken ct);
    Task<bool> ComparteProgramaAsync(Guid coordinadorId, CancellationToken ct);
}

public sealed class ActorActual(IHttpContextAccessor contexto, IAccesoRepository acceso, TimeProvider reloj) : IActorActual
{
    public Guid PersonaId =>
        (contexto.HttpContext?.Items[AutenticacionConfiguration.SesionValidada] as SesionActual)?.PersonaId
        ?? throw new InvalidOperationException("La sesión no tiene una persona académica validada.");

    public DateOnly FechaUtc => DateOnly.FromDateTime(reloj.GetUtcNow().UtcDateTime);

    public Task<bool> AtiendeProgramaAsync(Guid programaId, CancellationToken ct) =>
        acceso.AtiendeProgramaAsync(PersonaId, programaId, FechaUtc, ct);

    public Task<bool> AtiendeEstudianteAsync(Guid estudianteId, CancellationToken ct) =>
        acceso.AtiendeEstudianteAsync(PersonaId, estudianteId, FechaUtc, ct);

    public Task<bool> ComparteProgramaAsync(Guid coordinadorId, CancellationToken ct) =>
        acceso.ComparteProgramaAsync(PersonaId, coordinadorId, FechaUtc, ct);
}
