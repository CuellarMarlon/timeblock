using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Horarios;

public enum AccionHorario { Enviar, Devolver, Cancelar }

public interface IValidacionHorarioRepository
{
    Task<ValidacionHorario?> ObtenerAsync(Guid horarioId, CancellationToken ct);

    /// <summary>Comprueba estado, versión, creador y autorización dentro de la transacción.</summary>
    Task CambiarEstadoAsync(Horario esperado, Guid actorId, DateOnly hoy, AccionHorario accion, CancellationToken ct);

    /// <summary>Comprueba y bloquea la autorización; guarda validación y estado atómicamente.</summary>
    Task<ValidacionHorario> ValidarAsync(Guid horarioId, Guid actorId, DateTimeOffset ahora,
        string? observaciones, CancellationToken ct);
}
