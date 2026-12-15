using Timeblock.Application.Common.Exceptions;
using Timeblock.Domain.Common;

namespace Timeblock.Api.Errors;

/// <summary>
/// Traducción de los errores de la aplicación a los códigos y textos HTTP
/// acordados en el contrato de la API.
/// </summary>
public static class ErroresHttp
{
    public const string TipoProblema = "about:blank";

    public const string DetalleErrorInesperado =
        "No se pudo procesar la solicitud. Inténtalo de nuevo más tarde.";

    public const string DetalleValidacion = "Revisa los campos indicados.";

    public static int StatusDe(TipoErrorDominio tipo) => tipo switch
    {
        TipoErrorDominio.Validacion => StatusCodes.Status400BadRequest,
        TipoErrorDominio.AutorizacionNegocio => StatusCodes.Status403Forbidden,
        TipoErrorDominio.NoEncontrado => StatusCodes.Status404NotFound,
        TipoErrorDominio.Conflicto => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status500InternalServerError,
    };

    /// <summary>Valor del campo <c>type</c> de Problem Details para los fallos de generación.</summary>
    public static string TipoDe(TipoProblemaGeneracion tipo) => tipo switch
    {
        TipoProblemaGeneracion.SinSolucion => "generacion/sin-solucion",
        TipoProblemaGeneracion.BloqueNoAsociado => "generacion/bloque-no-asociado",
        TipoProblemaGeneracion.EstadoInvalido => "generacion/estado-invalido",
        TipoProblemaGeneracion.CorreccionInvalida => "generacion/correccion-invalida",
        _ => "generacion/busqueda-interrumpida",
    };

    /// <summary>Valor del campo <c>type</c> de Problem Details para los fallos de la revisión del jefe.</summary>
    public static string TipoDe(TipoProblemaRevision tipo) => tipo switch
    {
        TipoProblemaRevision.SustitutoExistente => "revision/sustituto-existente",
        _ => "revision/estado-invalido",
    };

    public static bool EsTipoDeNegocio(string? tipo) =>
        tipo is not null &&
        (tipo.StartsWith("generacion/", StringComparison.Ordinal) || tipo.StartsWith("revision/", StringComparison.Ordinal));

    public static string? TituloDe(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "La solicitud contiene datos inválidos",
        StatusCodes.Status403Forbidden => "La operación no está autorizada",
        StatusCodes.Status404NotFound => "El recurso solicitado no existe",
        StatusCodes.Status409Conflict =>
            "La operación entra en conflicto con una regla del sistema",
        StatusCodes.Status500InternalServerError => "Ocurrió un error inesperado",
        StatusCodes.Status503ServiceUnavailable => "La búsqueda no pudo completarse",
        _ => null,
    };
}
