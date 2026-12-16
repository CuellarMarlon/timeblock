namespace Timeblock.Application.Reportes;

public enum TipoGrafico
{
    Barras,
    BarrasHorizontales,
    Lineas
}

/// <summary>
/// Punto de una serie. <c>Clave</c> es el valor técnico estable (por ejemplo
/// <c>aprobado</c> o <c>2026-09</c>); <c>Etiqueta</c>, el texto para mostrar.
/// <c>Valor</c> es <c>null</c> cuando no hay dato: no equivale a cero.
/// </summary>
public sealed record PuntoGrafico(string Clave, string Etiqueta, decimal? Valor);

public sealed record SerieGrafico(string Nombre, IReadOnlyList<PuntoGrafico> Puntos);

/// <summary>
/// Datos de un gráfico independientes de la biblioteca de dibujo. Los usan la
/// API (JSON) y el generador de PDF.
/// </summary>
public sealed record GraficoReporte(
    string Id,
    string Titulo,
    TipoGrafico Tipo,
    string EjeX,
    string EjeY,
    IReadOnlyList<SerieGrafico> Series);
