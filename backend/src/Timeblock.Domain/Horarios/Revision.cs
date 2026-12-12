using Timeblock.Domain.Common;

namespace Timeblock.Domain.Horarios;

/// <summary>
/// Revisión de un horario por un jefe de departamento (RF18–RF20). Registra la
/// decisión, las observaciones y, si pide otra generación, los criterios en texto
/// libre que el coordinador interpretará: el sistema no los interpreta.
/// </summary>
public sealed class Revision
{
    public const int LongitudMaximaObservaciones = 2000;
    public const int LongitudMaximaCriterios = 4000;

    private Revision(
        Guid id, Guid horarioId, Guid jefeDepartamentoId, DateTimeOffset fecha,
        DecisionRevision decision, string? observaciones, string? criteriosNuevaGeneracion)
    {
        Id = id;
        HorarioId = horarioId;
        JefeDepartamentoId = jefeDepartamentoId;
        Fecha = fecha;
        Decision = decision;
        Observaciones = observaciones;
        CriteriosNuevaGeneracion = criteriosNuevaGeneracion;
    }

    public Guid Id { get; }

    public Guid HorarioId { get; }

    public Guid JefeDepartamentoId { get; }

    public DateTimeOffset Fecha { get; }

    public DecisionRevision Decision { get; }

    public string? Observaciones { get; }

    /// <summary>Obligatorios al solicitar una nueva generación; ausentes al aprobar.</summary>
    public string? CriteriosNuevaGeneracion { get; }

    public static Revision Crear(
        Guid id, Guid horarioId, Guid jefeDepartamentoId, DateTimeOffset fecha,
        DecisionRevision decision, string? observaciones, string? criteriosNuevaGeneracion)
    {
        Guard.IdValido(id, "revisionId");
        Guard.IdValido(horarioId, "horarioId");
        Guard.IdValido(jefeDepartamentoId, "jefeDepartamentoId");
        Guard.EnumValido(decision, "decision");

        string? obs = Normalizar(observaciones);
        string? criterios = Normalizar(criteriosNuevaGeneracion);
        if (obs is { Length: > LongitudMaximaObservaciones })
            throw new DomainException($"Las observaciones no pueden superar {LongitudMaximaObservaciones} caracteres.");
        if (criterios is { Length: > LongitudMaximaCriterios })
            throw new DomainException($"Los criterios no pueden superar {LongitudMaximaCriterios} caracteres.");

        if (decision == DecisionRevision.SolicitarNuevaGeneracion && criterios is null)
            throw new DomainException("Al solicitar una nueva generación deben indicarse los criterios.");
        if (decision == DecisionRevision.Aprobado && criterios is not null)
            throw new DomainException("Una revisión aprobada no lleva criterios de nueva generación.");

        return new Revision(id, horarioId, jefeDepartamentoId, PrecisionTemporal.EnMicrosegundosUtc(fecha), decision, obs, criterios);
    }

    private static string? Normalizar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
