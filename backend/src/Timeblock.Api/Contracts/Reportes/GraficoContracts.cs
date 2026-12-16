using Timeblock.Application.Reportes;

namespace Timeblock.Api.Contracts.Reportes;

/// <summary>Datos de gráficos de un reporte (M6-24, RF43), calculados sobre todo el conjunto filtrado.</summary>
public sealed record GraficosResponse(IReadOnlyList<GraficoResponse> Graficos)
{
    public static GraficosResponse From(IReadOnlyList<GraficoReporte> graficos)
    {
        ArgumentNullException.ThrowIfNull(graficos);
        return new GraficosResponse(graficos.Select(GraficoResponse.From).ToArray());
    }
}

public sealed record GraficoResponse(
    string Id,
    string Titulo,
    TipoGrafico Tipo,
    string EjeX,
    string EjeY,
    IReadOnlyList<SerieGraficoResponse> Series)
{
    public static GraficoResponse From(GraficoReporte grafico) => new(
        grafico.Id,
        grafico.Titulo,
        grafico.Tipo,
        grafico.EjeX,
        grafico.EjeY,
        grafico.Series.Select(serie => new SerieGraficoResponse(
            serie.Nombre,
            serie.Puntos.Select(punto => new PuntoGraficoResponse(punto.Clave, punto.Etiqueta, punto.Valor)).ToArray()))
            .ToArray());
}

public sealed record SerieGraficoResponse(string Nombre, IReadOnlyList<PuntoGraficoResponse> Puntos);

/// <summary><c>valor</c> es <c>null</c> cuando no hay dato (no equivale a cero).</summary>
public sealed record PuntoGraficoResponse(string Clave, string Etiqueta, decimal? Valor);
