using System.Text;
using System.Text.RegularExpressions;
using Timeblock.Application.Exportaciones;
using Timeblock.Application.Reportes;
using Timeblock.Infrastructure.Pdf;

namespace Timeblock.Infrastructure.Tests.Pdf;

public sealed class GeneradorPdfBasicoTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);
    private readonly GeneradorPdfBasico _generador = new();

    private static string Texto(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    private static int Paginas(byte[] pdf) => Regex.Matches(Texto(pdf), "/Type /Page /Parent").Count;

    private static DocumentoPdf Documento(params SeccionPdf[] secciones) =>
        new("Horarios generados", Ahora, [new MetadatoPdf("Usuario", "jefa")], secciones);

    private static TablaPdf Tabla(int filas) =>
        new(null,
            [new ColumnaPdf("Programa", 2), new ColumnaPdf("Imparticiones", 1, true)],
            Enumerable.Range(1, filas).Select(i => (IReadOnlyList<string>)[$"Programa {i}", i.ToString()]).ToList());

    [Fact]
    public void Genera_UnArchivoPdfConCabeceraFinalYTitulo()
    {
        byte[] pdf = _generador.Generar(Documento(Tabla(3)));
        string texto = Texto(pdf);

        Assert.StartsWith("%PDF-1.4", texto);
        Assert.Contains("%%EOF", texto);
        Assert.Contains("(Horarios generados)", texto);
        Assert.Contains("(Programa 3)", texto);
        Assert.Contains("D:20261214100000Z", texto);
    }

    [Fact]
    public void LasTablasLargasContinuanEnPaginasNuevasConLaCabeceraRepetidaYNumeroDePagina()
    {
        byte[] pdf = _generador.Generar(Documento(Tabla(120)));
        string texto = Texto(pdf);

        int paginas = Paginas(pdf);
        Assert.True(paginas > 2, $"se esperaban varias páginas y hay {paginas}");
        Assert.Contains($"P\u00E1gina 1 de {paginas}", texto);
        Assert.Contains($"P\u00E1gina {paginas} de {paginas}", texto);
        // La cabecera de la tabla se dibuja una vez por página.
        Assert.Equal(paginas, Regex.Matches(texto, @"\(Programa\) Tj").Count);
    }

    [Fact]
    public void EscapaParentesisYBarrasYSustituyeLoQueNoEsWinAnsi()
    {
        byte[] pdf = _generador.Generar(Documento(
            new TablaPdf(null, [new ColumnaPdf("Valor")], [["a (b) \\ c"], ["emoji \U0001F600 fin"], ["Ñandú – “ok” €"]])));
        string texto = Texto(pdf);

        Assert.Contains(@"(a \(b\) \\ c)", texto);
        Assert.Contains("emoji ?? fin", texto);
        // Ñ, ú, guion largo, comillas y euro se codifican con sus bytes WinAnsi.
        Assert.Contains("(\u00D1and\u00FA \u0096 \u0093ok\u0094 \u0080)", texto);
    }

    [Fact]
    public void UnaTablaSinFilasMuestraSinResultados()
    {
        string texto = Texto(_generador.Generar(Documento(Tabla(0))));

        Assert.Contains("(Sin resultados.)", texto);
    }

    [Fact]
    public void DibujaLosTresTiposDeGraficoIncluidosLosVaciosYLosValoresNulos()
    {
        GraficoReporte Grafico(TipoGrafico tipo, params SerieGrafico[] series) =>
            new("g", $"Grafico {tipo}", tipo, "X", "Y", series);

        var puntos = new List<PuntoGrafico> { new("a", "A", 2), new("b", "B", null), new("c", "C", 5) };
        byte[] pdf = _generador.Generar(Documento(
            new GraficoPdf(Grafico(TipoGrafico.Barras, new SerieGrafico("S1", puntos), new SerieGrafico("S2", puntos))),
            new GraficoPdf(Grafico(TipoGrafico.Lineas, new SerieGrafico("S", puntos))),
            new GraficoPdf(Grafico(TipoGrafico.BarrasHorizontales, new SerieGrafico("S", puntos))),
            new GraficoPdf(Grafico(TipoGrafico.Barras, new SerieGrafico("Vacia", []))),
            new GraficoPdf(Grafico(TipoGrafico.Barras, new SerieGrafico("Ceros", [new("a", "A", 0)])))));
        string texto = Texto(pdf);

        Assert.Contains("(Grafico Barras)", texto);
        Assert.Contains("(Grafico Lineas)", texto);
        Assert.Contains("(Grafico BarrasHorizontales)", texto);
        Assert.Contains("(Sin datos para graficar.)", texto);
        Assert.Contains("(S1)", texto);
    }

    [Fact]
    public void LosGraficosHorizontalesConMuchasCategoriasContinuanEnOtraPagina()
    {
        var puntos = Enumerable.Range(0, 80).Select(i => new PuntoGrafico($"{i}", $"Bloque {i}", 80 - i)).ToList();
        byte[] pdf = _generador.Generar(Documento(new GraficoPdf(new GraficoReporte(
            "g", "Imparticiones", TipoGrafico.BarrasHorizontales, "X", "Y", [new SerieGrafico("S", puntos)]))));
        string texto = Texto(pdf);

        Assert.True(Paginas(pdf) >= 2);
        Assert.Contains("(Bloque 0)", texto);
        Assert.Contains("(Bloque 79)", texto);
    }

    [Fact]
    public void EsDeterministaParaElMismoDocumento()
    {
        DocumentoPdf documento = Documento(Tabla(10));

        Assert.Equal(_generador.Generar(documento), _generador.Generar(documento));
    }
}
