using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asignaciones;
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

    /// <summary>
    /// Ejecuta la operación en una transacción, que se confirma si termina sin
    /// errores. Si ya hay una en curso, la operación forma parte de ella.
    /// </summary>
    Task<T> EnTransaccionAsync<T>(Func<Task<T>> operacion, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea la fila de la solicitud hasta el final de la transacción y la
    /// devuelve para modificarla. Serializa la resolución, la cancelación y el
    /// cambio de apoyo de una misma solicitud.
    /// </summary>
    Task<SolicitudCambio?> BloquearAsync(Guid solicitudId, CancellationToken cancellationToken);

    /// <summary>La asignación abierta del estudiante al horario, para cerrarla.</summary>
    Task<AsignacionHorario?> ObtenerAsignacionAbiertaAsync(
        Guid estudianteId,
        Guid horarioId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Guarda la asignación nueva. Si PostgreSQL la rechaza por RII08,
    /// matrícula o estado del horario, lanza
    /// <see cref="Common.Exceptions.ResourceConflictException"/>.
    /// </summary>
    Task AgregarAsignacionAsync(AsignacionHorario asignacion, CancellationToken cancellationToken);

    Task<SolicitudCambioDetalle?> ObtenerDetalleAsync(Guid solicitudId, CancellationToken cancellationToken);

    Task GuardarCambiosAsync(CancellationToken cancellationToken);

    Task<PagedResult<SolicitudCambioDetalle>> ListarAsync(
        SolicitudCambioFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);
}
