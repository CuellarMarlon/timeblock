using Timeblock.Domain.Horarios;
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

/// <summary>Datos del horario original o nuevo que intervienen en la solicitud.</summary>
public sealed record HorarioSolicitable(Guid Id, Guid ProgramaId, string PeriodoAcademico, EstadoHorario Estado);

/// <summary>Aprobación del cambio al horario nuevo por un coordinador habilitado.</summary>
public sealed record AprobarSolicitudCommand(Guid CoordinadorId, Guid HorarioNuevoId, string? Resultado);

/// <summary>Rechazo por un coordinador habilitado; el resultado explica el motivo.</summary>
public sealed record RechazarSolicitudCommand(Guid CoordinadorId, string? Resultado);

/// <summary>
/// Cancelación por la persona de la sesión, que actúa como el estudiante dueño
/// o como un coordinador habilitado según sus perfiles.
/// </summary>
public sealed record CancelarSolicitudCommand(
    Guid PersonaId,
    bool ComoEstudiante,
    bool ComoCoordinador,
    string? Motivo);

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
    string? NombreCoordinadorApoyo,
    string NombreEstudiante);

/// <summary>
/// Solicitudes de un estudiante o las que puede gestionar un coordinador,
/// opcionalmente por estado y horario original. Con
/// <see cref="CoordinadorConAcceso"/> se incluyen las de los estudiantes que
/// tiene asignados y aquellas en las que es el apoyo, siempre que atienda el
/// programa del horario original en <see cref="AccesoEn"/>.
/// </summary>
public sealed record SolicitudCambioFilter(
    Guid? EstudianteId,
    EstadoSolicitud? Estado,
    Guid? HorarioOriginalId,
    Guid? CoordinadorConAcceso = null,
    DateOnly? AccesoEn = null);
