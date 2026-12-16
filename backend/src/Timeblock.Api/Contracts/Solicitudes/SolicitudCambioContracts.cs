using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Api.Contracts.Solicitudes;

/// <summary>
/// El estudiante es la persona de la sesión y el servidor fija la fecha.
/// <c>coordinadorApoyoId</c> es opcional: el apoyo puede elegirse después.
/// </summary>
public sealed record CrearSolicitudCambioRequest
{
    public required Guid HorarioOriginalId { get; init; }

    public string? Motivo { get; init; }

    public Guid? CoordinadorApoyoId { get; init; }
}

public sealed record CambiarApoyoRequest
{
    public required Guid CoordinadorApoyoId { get; init; }
}

/// <summary>
/// El coordinador es la persona de la sesión. <c>resultado</c> es opcional; sin
/// él se guarda un texto de aprobación por defecto.
/// </summary>
public sealed record AprobarSolicitudRequest
{
    public required Guid HorarioNuevoId { get; init; }

    public string? Resultado { get; init; }
}

/// <summary>El resultado explica el rechazo y es obligatorio.</summary>
public sealed record RechazarSolicitudRequest
{
    public string? Resultado { get; init; }
}

/// <summary>El motivo es obligatorio si cancela un coordinador y opcional para el estudiante.</summary>
public sealed record CancelarSolicitudRequest
{
    public string? Motivo { get; init; }
}

public sealed record CoordinadorApoyoResponse(Guid Id, string Nombre, string Especialidad)
{
    public static CoordinadorApoyoResponse From(CoordinadorApoyo coordinador) =>
        new(coordinador.Id, coordinador.Nombre, coordinador.Especialidad);
}

public sealed record ApoyoSolicitudResponse(Guid Id, string? Nombre);

public sealed record SolicitudCambioResponse(
    Guid Id,
    Guid EstudianteId,
    string NombreEstudiante,
    Guid HorarioOriginalId,
    Guid ProgramaId,
    string PeriodoAcademico,
    DateTimeOffset FechaSolicitud,
    EstadoSolicitud Estado,
    string Motivo,
    ApoyoSolicitudResponse? CoordinadorApoyo,
    DateTimeOffset? FechaResolucion,
    string? Resultado,
    Guid? HorarioNuevoId,
    Guid? CoordinadorResolutorId)
{
    public static SolicitudCambioResponse From(SolicitudCambioDetalle detalle)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        SolicitudCambio s = detalle.Solicitud;
        return new SolicitudCambioResponse(
            s.Id,
            s.EstudianteId,
            detalle.NombreEstudiante,
            s.HorarioOriginalId,
            detalle.ProgramaId,
            detalle.PeriodoAcademico,
            s.FechaSolicitud,
            s.Estado,
            s.Motivo,
            s.CoordinadorApoyoId is { } apoyo
                ? new ApoyoSolicitudResponse(apoyo, detalle.NombreCoordinadorApoyo)
                : null,
            s.FechaResolucion,
            s.Resultado,
            s.HorarioNuevoId,
            s.CoordinadorResolutorId);
    }
}
