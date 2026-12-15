using Timeblock.Domain.Common;

namespace Timeblock.Domain.Solicitudes;

/// <summary>
/// Solicitud de un estudiante para cambiar uno de sus horarios asignados
/// (SOLICITUD_CAMBIO, RF30, RF31, RI28, RI29). Conserva la fecha, el motivo,
/// el horario original y, si lo pide, el coordinador adicional de apoyo.
/// </summary>
/// <remarks>
/// Pendiente y en revisión son los estados activos: el estudiante no puede
/// tener dos solicitudes activas para el mismo horario original, y solo en
/// ellos puede cambiar el apoyo. La resolución y la cancelación (M6-20)
/// rellenan la fecha de resolución, el resultado, el resolutor y el horario
/// nuevo.
/// </remarks>
public sealed class SolicitudCambio
{
    public const int LongitudMaximaMotivo = 2000;

    private SolicitudCambio(
        Guid id,
        Guid estudianteId,
        Guid horarioOriginalId,
        DateTimeOffset fechaSolicitud,
        string motivo,
        Guid? coordinadorApoyoId)
    {
        Id = id;
        EstudianteId = estudianteId;
        HorarioOriginalId = horarioOriginalId;
        FechaSolicitud = fechaSolicitud;
        Motivo = motivo;
        CoordinadorApoyoId = coordinadorApoyoId;
        Estado = EstadoSolicitud.Pendiente;
    }

    public Guid Id { get; private set; }

    public Guid EstudianteId { get; private set; }

    public Guid HorarioOriginalId { get; private set; }

    public DateTimeOffset FechaSolicitud { get; private set; }

    public EstadoSolicitud Estado { get; private set; }

    public string Motivo { get; private set; }

    public Guid? CoordinadorApoyoId { get; private set; }

    public DateTimeOffset? FechaResolucion { get; private set; }

    public string? Resultado { get; private set; }

    public Guid? HorarioNuevoId { get; private set; }

    public Guid? CoordinadorResolutorId { get; private set; }

    public bool EstaActiva => EsActivo(Estado);

    /// <summary>Pendiente o en revisión: la solicitud todavía no ha concluido.</summary>
    public static bool EsActivo(EstadoSolicitud estado) =>
        estado is EstadoSolicitud.Pendiente or EstadoSolicitud.EnRevision;

    /// <summary>Crea la solicitud en estado pendiente.</summary>
    public static SolicitudCambio Crear(
        Guid id,
        Guid estudianteId,
        Guid horarioOriginalId,
        DateTimeOffset fechaSolicitud,
        string? motivo,
        Guid? coordinadorApoyoId)
    {
        Guard.IdValido(id, "solicitudId");
        Guard.IdValido(estudianteId, "estudianteId");
        Guard.IdValido(horarioOriginalId, "horarioOriginalId");
        if (coordinadorApoyoId is { } apoyo)
        {
            Guard.IdValido(apoyo, "coordinadorApoyoId");
        }

        string texto = Guard.Requerido(motivo, "motivo");
        if (texto.Length > LongitudMaximaMotivo)
        {
            throw new DomainException($"El motivo no puede superar {LongitudMaximaMotivo} caracteres.");
        }

        return new SolicitudCambio(
            id,
            estudianteId,
            horarioOriginalId,
            PrecisionTemporal.EnMicrosegundosUtc(fechaSolicitud),
            texto,
            coordinadorApoyoId);
    }

    /// <summary>
    /// Elige, añade o cambia el coordinador de apoyo. Solo mientras la
    /// solicitud esté pendiente o en revisión.
    /// </summary>
    public void CambiarApoyo(Guid coordinadorApoyoId)
    {
        Guard.IdValido(coordinadorApoyoId, "coordinadorApoyoId");
        if (!EstaActiva)
        {
            throw new DomainException(
                "Solo puede cambiarse el apoyo de una solicitud pendiente o en revisión.",
                TipoErrorDominio.Conflicto);
        }

        CoordinadorApoyoId = coordinadorApoyoId;
    }
}
