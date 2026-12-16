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
/// ellos puede cambiar el apoyo, resolverse o cancelarse. Al concluir se
/// registran la fecha de resolución, el resultado y, si actuó un coordinador,
/// el resolutor (RF32, RI30); una aprobada guarda además el horario nuevo
/// (RF33, RI31).
/// </remarks>
public sealed class SolicitudCambio
{
    public const int LongitudMaximaMotivo = 2000;

    public const int LongitudMaximaResultado = 2000;

    /// <summary>Resultado de una aprobación cuando el coordinador no escribe otro.</summary>
    public const string ResultadoAprobadaPorDefecto = "Cambio de horario aprobado.";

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

    /// <summary>Un coordinador habilitado empieza a gestionarla: pasa de pendiente a en revisión.</summary>
    public void PonerEnRevision()
    {
        if (Estado != EstadoSolicitud.Pendiente)
        {
            throw new DomainException(
                "Solo puede ponerse en revisión una solicitud pendiente.",
                TipoErrorDominio.Conflicto);
        }

        Estado = EstadoSolicitud.EnRevision;
    }

    /// <summary>
    /// Aprueba el cambio al horario nuevo. Las asignaciones se actualizan en la
    /// misma transacción (RII07).
    /// </summary>
    public void Aprobar(Guid coordinadorId, Guid horarioNuevoId, DateTimeOffset fecha, string? resultado)
    {
        Guard.IdValido(coordinadorId, "coordinadorId");
        Guard.IdValido(horarioNuevoId, "horarioNuevoId");
        if (horarioNuevoId == HorarioOriginalId)
        {
            throw new DomainException("El horario nuevo debe ser distinto del horario original.");
        }

        string texto = string.IsNullOrWhiteSpace(resultado)
            ? ResultadoAprobadaPorDefecto
            : ValidarResultado(resultado, "resultado");
        Concluir(EstadoSolicitud.Aprobada, fecha, texto, coordinadorId);
        HorarioNuevoId = horarioNuevoId;
    }

    /// <summary>Rechaza la solicitud explicando el motivo en el resultado.</summary>
    public void Rechazar(Guid coordinadorId, DateTimeOffset fecha, string? resultado)
    {
        Guard.IdValido(coordinadorId, "coordinadorId");
        Concluir(EstadoSolicitud.Rechazada, fecha, ValidarResultado(resultado, "resultado"), coordinadorId);
    }

    /// <summary>
    /// Cancela la solicitud sin tocar las asignaciones. Si cancela un
    /// coordinador, el motivo es obligatorio y queda registrado como resolutor;
    /// para el estudiante el motivo es opcional.
    /// </summary>
    public void Cancelar(Guid? coordinadorId, DateTimeOffset fecha, string? motivo)
    {
        string? texto;
        if (coordinadorId is { } coordinador)
        {
            Guard.IdValido(coordinador, "coordinadorId");
            texto = ValidarResultado(motivo, "motivo");
        }
        else
        {
            texto = string.IsNullOrWhiteSpace(motivo) ? null : ValidarResultado(motivo, "motivo");
        }

        Concluir(EstadoSolicitud.Cancelada, fecha, texto, coordinadorId);
    }

    private void Concluir(EstadoSolicitud estado, DateTimeOffset fecha, string? resultado, Guid? resolutorId)
    {
        if (!EstaActiva)
        {
            throw new DomainException(
                "La solicitud ya está concluida y no puede resolverse ni cancelarse.",
                TipoErrorDominio.Conflicto);
        }

        DateTimeOffset fechaResolucion = PrecisionTemporal.EnMicrosegundosUtc(fecha);
        if (fechaResolucion < FechaSolicitud)
        {
            throw new DomainException("La fecha de resolución no puede ser anterior a la de solicitud.");
        }

        Estado = estado;
        FechaResolucion = fechaResolucion;
        Resultado = resultado;
        CoordinadorResolutorId = resolutorId;
    }

    private static string ValidarResultado(string? texto, string nombre)
    {
        string valor = Guard.Requerido(texto, nombre);
        if (valor.Length > LongitudMaximaResultado)
        {
            throw new DomainException($"El {nombre} no puede superar {LongitudMaximaResultado} caracteres.");
        }

        return valor;
    }
}
