using Timeblock.Application.Reportes;

namespace Timeblock.Application.Exportaciones;

/// <summary>Modelo de un PDF independiente de la biblioteca que lo dibuja.</summary>
public sealed record DocumentoPdf(
    string Titulo,
    DateTimeOffset GeneradoEn,
    IReadOnlyList<MetadatoPdf> Metadatos,
    IReadOnlyList<SeccionPdf> Secciones);

public sealed record MetadatoPdf(string Etiqueta, string Valor);

public abstract record SeccionPdf;

/// <summary>Tabla. <c>Peso</c> reparte el ancho entre columnas; los números se alinean a la derecha.</summary>
public sealed record TablaPdf(
    string? Titulo,
    IReadOnlyList<ColumnaPdf> Columnas,
    IReadOnlyList<IReadOnlyList<string>> Filas) : SeccionPdf;

public sealed record ColumnaPdf(string Encabezado, double Peso = 1, bool AlinearDerecha = false);

public sealed record GraficoPdf(GraficoReporte Grafico) : SeccionPdf;

public sealed record ParrafoPdf(string Texto) : SeccionPdf;

public interface IGeneradorPdf
{
    /// <summary>Genera el PDF completo en memoria. No devuelve archivos parciales.</summary>
    byte[] Generar(DocumentoPdf documento);
}

public sealed record ArchivoPdf(string NombreArchivo, byte[] Contenido);
