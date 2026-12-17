using Timeblock.Domain.Common;

namespace Timeblock.Application.Reportes;

/// <summary>
/// Orden elegido por el usuario para una tabla de reportes (RF44). <c>Columna</c>
/// es la clave canónica de la columna (la ruta del campo en el JSON de respuesta)
/// o <c>null</c> para el orden por defecto del reporte; <c>Descendente</c> es
/// <c>null</c> cuando se usa la dirección por defecto.
/// </summary>
public sealed record ReporteOrden(string? Columna = null, bool? Descendente = null)
{
    public static ReporteOrden PorDefecto { get; } = new();

    public bool EsPorDefecto => Columna is null && Descendente is null;
}

/// <summary>
/// Columnas ordenables de cada reporte. Esta lista es la única fuente de verdad:
/// la validación de la petición, la ordenación en base de datos y los contratos
/// de la documentación salen de ella.
/// </summary>
public static class ReporteColumnas
{
    public static readonly IReadOnlyList<string> HorariosGenerados =
    [
        "programaNombre",
        "creadorNombre",
        "fechaCreacion",
        "periodoAcademico",
        "estado",
        "parametros.cantidadImparticiones",
        "parametros.proporciones.teoria",
        "parametros.proporciones.practica",
        "parametros.proporciones.laboratorio",
        "parametros.coberturaMinima",
        "parametros.nivelComplejidad"
    ];

    public static readonly IReadOnlyList<string> BloquesMasImpartidos =
    [
        "descripcion",
        "asignaturaNombre",
        "tipoActividad",
        "nivelComplejidad",
        "imparticiones"
    ];

    public static readonly IReadOnlyList<string> HorariosValidados =
    [
        "programaNombre",
        "fechaValidacion",
        "observaciones"
    ];

    public static readonly IReadOnlyList<string> ComparacionProgramas =
    [
        "programaNombre",
        "horariosConsiderados",
        "imparticiones",
        "proporciones.teoria",
        "proporciones.practica",
        "proporciones.laboratorio",
        "complejidadPromedio",
        "nivelComplejidad",
        "equilibrio.horariosEnEquilibrio",
        "equilibrio.equilibrado"
    ];

    /// <summary>
    /// Dirección que se usa cuando el usuario elige columna pero no dirección:
    /// descendente para las fechas de creación y validación y para las
    /// imparticiones (lo más reciente o más frecuente primero); ascendente en el resto.
    /// </summary>
    public static bool DescendentePorDefecto(string columna) =>
        columna is "fechaCreacion" or "fechaValidacion" or "imparticiones";
}

/// <summary>
/// Convierte <c>ordenarPor</c> y <c>direccion</c> en un <see cref="ReporteOrden"/>
/// validado. Los errores son de campo (<c>errors.ordenarPor</c> y
/// <c>errors.direccion</c>), como los demás errores de validación del contrato.
/// </summary>
public static class ReporteOrdenResolver
{
    public static ReporteOrden Resolver(
        string? ordenarPor, string? direccion, IReadOnlyCollection<string> columnasPermitidas)
    {
        ArgumentNullException.ThrowIfNull(columnasPermitidas);

        var errores = new Dictionary<string, string[]>();

        string? columna = null;
        if (!string.IsNullOrWhiteSpace(ordenarPor))
        {
            columna = columnasPermitidas.FirstOrDefault(
                permitida => string.Equals(permitida, ordenarPor.Trim(), StringComparison.OrdinalIgnoreCase));
            if (columna is null)
            {
                errores["ordenarPor"] =
                [
                    $"Columna no válida. Valores permitidos: {string.Join(", ", columnasPermitidas)}."
                ];
            }
        }

        bool? descendente = null;
        if (!string.IsNullOrWhiteSpace(direccion))
        {
            switch (direccion.Trim().ToLowerInvariant())
            {
                case "asc":
                    descendente = false;
                    break;
                case "desc":
                    descendente = true;
                    break;
                default:
                    errores["direccion"] = ["Dirección no válida. Valores permitidos: asc, desc."];
                    break;
            }
        }

        if (errores.Count > 0) throw new ValidacionCamposException(errores);

        if (columna is not null) descendente ??= ReporteColumnas.DescendentePorDefecto(columna);

        return new ReporteOrden(columna, descendente);
    }

    /// <summary>Defensa en el servicio: la columna debe pertenecer al reporte.</summary>
    public static void Comprobar(ReporteOrden? orden, IReadOnlyCollection<string> columnasPermitidas)
    {
        if (orden?.Columna is { } columna && !columnasPermitidas.Contains(columna))
        {
            throw new ValidacionCamposException(new Dictionary<string, string[]>
            {
                ["ordenarPor"] =
                [
                    $"Columna no válida. Valores permitidos: {string.Join(", ", columnasPermitidas)}."
                ]
            });
        }
    }
}
