using Timeblock.Application.Horarios;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Revisiones;

/// <summary>Decisión del jefe sobre un horario en <c>EN_REVISION</c>.</summary>
public sealed record RevisarHorarioCommand(
    Guid HorarioId,
    Guid JefeDepartamentoId,
    DecisionRevision Decision,
    string? Observaciones,
    string? CriteriosNuevaGeneracion);

/// <summary>
/// Genera el horario sustituto de una revisión que solicitó una nueva generación.
/// Los criterios son los parámetros que el coordinador interpretó del texto del jefe.
/// </summary>
public sealed record GenerarSustitutoCommand(Guid RevisionId, DatosGeneracionCommand Datos);

public sealed record RevisionFilter(
    Guid? HorarioId = null,
    Guid? ProgramaId = null,
    DecisionRevision? Decision = null,
    bool? PendienteRegeneracion = null,
    Guid? CoordinadorConAcceso = null,
    DateOnly? VigenteEn = null);

/// <param name="ProgramaId">Programa del horario revisado.</param>
/// <param name="EstadoHorario">Estado actual del horario revisado.</param>
/// <param name="HorarioSustitutoId">Horario generado a raíz de la revisión, si ya existe.</param>
public sealed record RevisionDetalle(
    Revision Revision,
    Guid ProgramaId,
    EstadoHorario EstadoHorario,
    Guid? HorarioSustitutoId);
