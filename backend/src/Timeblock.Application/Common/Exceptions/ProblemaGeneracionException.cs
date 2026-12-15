namespace Timeblock.Application.Common.Exceptions;

public enum TipoProblemaGeneracion
{
    /// <summary>Se comprobó que no existe una programación que cumpla las condiciones.</summary>
    SinSolucion,
    BloqueNoAsociado,
    EstadoInvalido,
    /// <summary>La corrección no cumple las reglas de edición.</summary>
    CorreccionInvalida,
    /// <summary>Límite técnico o análisis incompleto: no se afirma que no exista solución.</summary>
    BusquedaInterrumpida,
}

/// <summary>
/// Datos válidos que no permiten generar o corregir. Se traduce a 409, o a 503 si
/// la búsqueda se interrumpió. <see cref="Errores"/> usa los nombres del cuerpo de la solicitud.
/// </summary>
public sealed class ProblemaGeneracionException(
    TipoProblemaGeneracion tipo, string message, IReadOnlyDictionary<string, string[]>? errores = null)
    : Exception(message)
{
    public TipoProblemaGeneracion Tipo { get; } = tipo;

    public IReadOnlyDictionary<string, string[]> Errores { get; } = errores ?? new Dictionary<string, string[]>();
}
