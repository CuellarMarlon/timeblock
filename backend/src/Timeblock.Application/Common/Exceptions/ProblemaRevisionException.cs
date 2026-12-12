namespace Timeblock.Application.Common.Exceptions;

public enum TipoProblemaRevision
{
    /// <summary>El horario no está en el estado que exige la operación (o cambió mientras se procesaba).</summary>
    EstadoInvalido,

    /// <summary>La revisión ya originó su único horario sustituto.</summary>
    SustitutoExistente,
}

/// <summary>Datos válidos que la revisión no admite. Se traduce a 409 con un <c>type</c> propio.</summary>
public sealed class ProblemaRevisionException(TipoProblemaRevision tipo, string message)
    : Exception(message)
{
    public TipoProblemaRevision Tipo { get; } = tipo;
}
