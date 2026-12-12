using Timeblock.Application.Revisiones;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Contracts.Revisiones;

/// <summary>
/// Decisión del jefe sobre un horario en <c>EN_REVISION</c>. El jefe lo determina la
/// sesión; el servidor fija la fecha. <c>criteriosNuevaGeneracion</c> es texto libre:
/// obligatorio con <c>solicitarNuevaGeneracion</c> y no admitido con <c>aprobado</c>.
/// </summary>
public sealed record RevisarHorarioRequest
{
    public required DecisionRevision Decision { get; init; }

    public string? Observaciones { get; init; }

    public string? CriteriosNuevaGeneracion { get; init; }
}

public sealed record RevisionResponse(
    Guid Id,
    Guid HorarioId,
    Guid ProgramaId,
    Guid JefeDepartamentoId,
    DateTimeOffset FechaRevision,
    DecisionRevision Decision,
    string? Observaciones,
    string? CriteriosNuevaGeneracion,
    EstadoHorario EstadoHorario,
    Guid? HorarioSustitutoId)
{
    public static RevisionResponse FromDetalle(RevisionDetalle detalle)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        Revision r = detalle.Revision;
        return new RevisionResponse(
            r.Id, r.HorarioId, detalle.ProgramaId, r.JefeDepartamentoId, r.Fecha, r.Decision,
            r.Observaciones, r.CriteriosNuevaGeneracion, detalle.EstadoHorario, detalle.HorarioSustitutoId);
    }
}
