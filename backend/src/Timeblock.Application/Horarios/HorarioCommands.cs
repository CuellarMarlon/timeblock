using Timeblock.Domain.Bloques;

namespace Timeblock.Application.Horarios;

/// <summary>Espacio semanal en el que el generador puede programar clases.</summary>
public sealed record FranjaCommand(DayOfWeek Dia, TimeOnly HoraInicio, TimeOnly HoraFin);

/// <summary>
/// Criterios de una generación semestral. <see cref="BloqueIds"/> es la lista de
/// candidatos en orden de prioridad; no se conserva después de generar.
/// Proporciones y cobertura son porcentajes enteros (0–100).
/// </summary>
public sealed record DatosGeneracionCommand(
    Guid CoordinadorId,
    DateOnly FechaInicio,
    DateOnly FechaFin,
    IReadOnlyList<FranjaCommand> Franjas,
    IReadOnlyList<Guid> BloqueIds,
    int CantidadImparticiones,
    int ProporcionTeoria,
    int ProporcionPractica,
    int ProporcionLaboratorio,
    int CoberturaMinima,
    NivelComplejidad NivelComplejidad);

public sealed record GenerarHorarioCommand(Guid ProgramaId, DatosGeneracionCommand Datos);

public sealed record RegenerarHorarioCommand(Guid HorarioId, DatosGeneracionCommand Datos);

/// <summary>Una impartición completa de la programación corregida.</summary>
public sealed record ImparticionCommand(
    Guid BloqueId, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin, Guid AulaId);

public sealed record CorregirProgramacionCommand(
    Guid HorarioId, Guid CoordinadorId, IReadOnlyList<ImparticionCommand> Imparticiones);
