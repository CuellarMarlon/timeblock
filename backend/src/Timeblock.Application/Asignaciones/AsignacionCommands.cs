using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Asignaciones;

/// <summary>
/// Asignación de un horario a uno o varios estudiantes. El
/// <see cref="CoordinadorId"/> es la atribución funcional mientras no haya
/// autenticación (M6-04).
/// </summary>
public sealed record AsignarHorarioCommand(Guid CoordinadorId, IReadOnlyCollection<Guid>? EstudiantesIds);

public sealed record CerrarAsignacionCommand(Guid CoordinadorId);

/// <summary>
/// Resultado para un estudiante de una asignación múltiple: la asignación
/// creada o el motivo por el que no se realizó.
/// </summary>
public sealed record ResultadoAsignacion(Guid EstudianteId, AsignacionHorario? Asignacion, string? Motivo)
{
    public bool Asignada => Asignacion is not null;
}

/// <summary>Datos del horario que intervienen al asignarlo.</summary>
public sealed record HorarioAsignable(Guid Id, Guid ProgramaId, string PeriodoAcademico, EstadoHorario Estado);

/// <summary>Asignación con el programa y el período de su horario.</summary>
public sealed record AsignacionDetalle(
    AsignacionHorario Asignacion, Guid ProgramaId, string PeriodoAcademico, string? ProgramaNombre = null);

/// <summary>
/// Filtro de asignaciones. Con <see cref="Vigentes"/> se limitan a las
/// vigentes (<c>true</c>) o a las cerradas (<c>false</c>) en el instante
/// <see cref="Instante"/>. Con <see cref="CoordinadorConAcceso"/> solo se
/// incluyen horarios de programas que ese coordinador atiende en
/// <see cref="AccesoEn"/>.
/// </summary>
public sealed record AsignacionFilter(
    Guid? HorarioId,
    Guid? EstudianteId,
    bool? Vigentes,
    DateTimeOffset Instante,
    Guid? CoordinadorConAcceso = null,
    DateOnly? AccesoEn = null);
