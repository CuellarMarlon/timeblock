using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Solicitudes;

/// <summary>
/// Solicitud de cambio de un horario asignado. El estudiante es la persona de
/// la sesión; el servidor fija la fecha.
/// </summary>
public sealed record CrearSolicitudCambioCommand(
    Guid EstudianteId,
    Guid HorarioOriginalId,
    string? Motivo,
    Guid? CoordinadorApoyoId);

/// <summary>Elección o cambio del coordinador de apoyo por el estudiante dueño.</summary>
public sealed record CambiarApoyoCommand(Guid EstudianteId, Guid CoordinadorApoyoId);

/// <summary>Datos del horario original que intervienen en la solicitud.</summary>
public sealed record HorarioSolicitable(Guid Id, Guid ProgramaId, string PeriodoAcademico);

/// <summary>
/// Datos para identificar a un coordinador que puede dar apoyo, sin acceso al
/// directorio de personas ni a su cuenta.
/// </summary>
public sealed record CoordinadorApoyo(Guid Id, string Nombre, string Especialidad);

/// <summary>Solicitud con el programa y el período de su horario original.</summary>
public sealed record SolicitudCambioDetalle(
    SolicitudCambio Solicitud,
    Guid ProgramaId,
    string PeriodoAcademico,
    string? NombreCoordinadorApoyo);

/// <summary>Solicitudes de un estudiante, opcionalmente por estado y horario original.</summary>
public sealed record SolicitudCambioFilter(
    Guid EstudianteId,
    EstadoSolicitud? Estado,
    Guid? HorarioOriginalId);
