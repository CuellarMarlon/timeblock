using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Solicitudes;

public interface ISolicitudCambioRepository
{
    Task<HorarioSolicitable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken cancellationToken);

    /// <summary>
    /// Coordinador asignado al estudiante (<c>idCoordinadorAsig</c>), o
    /// <c>null</c> si no existe el estudiante.
    /// </summary>
    Task<Guid?> ObtenerCoordinadorAsignadoAsync(Guid estudianteId, CancellationToken cancellationToken);

    /// <summary>Indica si el estudiante tiene el horario asignado en el instante dado (RII06).</summary>
    Task<bool> TieneAsignacionVigenteAsync(
        Guid estudianteId,
        Guid horarioId,
        DateTimeOffset instante,
        CancellationToken cancellationToken);

    /// <summary>Indica si el estudiante tiene una solicitud pendiente o en revisión para el horario.</summary>
    Task<bool> ExisteSolicitudActivaAsync(
        Guid estudianteId,
        Guid horarioOriginalId,
        CancellationToken cancellationToken);

    /// <summary>Indica si existe un coordinador con la persona activa.</summary>
    Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken cancellationToken);

    /// <summary>Indica si el coordinador tiene una autorización vigente para el programa en la fecha.</summary>
    Task<bool> AtiendeProgramaAsync(
        Guid coordinadorId,
        Guid programaId,
        DateOnly fecha,
        CancellationToken cancellationToken);

    /// <summary>Coordinadores activos que atienden el programa en la fecha, por nombre.</summary>
    Task<IReadOnlyList<CoordinadorApoyo>> ListarCoordinadoresDelProgramaAsync(
        Guid programaId,
        DateOnly fecha,
        CancellationToken cancellationToken);

    /// <summary>
    /// Guarda la solicitud. Si PostgreSQL la rechaza por RII06, por otra
    /// solicitud activa o por el apoyo, lanza
    /// <see cref="Common.Exceptions.ResourceConflictException"/>.
    /// </summary>
    Task AgregarAsync(SolicitudCambio solicitud, CancellationToken cancellationToken);

    /// <summary>La solicitud, para modificarla.</summary>
    Task<SolicitudCambio?> ObtenerAsync(Guid solicitudId, CancellationToken cancellationToken);

    Task<SolicitudCambioDetalle?> ObtenerDetalleAsync(Guid solicitudId, CancellationToken cancellationToken);

    Task GuardarCambiosAsync(CancellationToken cancellationToken);

    Task<PagedResult<SolicitudCambioDetalle>> ListarAsync(
        SolicitudCambioFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);
}
