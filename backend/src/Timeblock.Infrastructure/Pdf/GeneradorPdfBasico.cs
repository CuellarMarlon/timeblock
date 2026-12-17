using System.Globalization;
using System.Text;
using Timeblock.Application.Exportaciones;
using Timeblock.Application.Reportes;

namespace Timeblock.Infrastructure.Pdf;

/// <summary>
/// Generador de PDF sin dependencias externas: páginas A4 apaisadas con fuentes
/// estándar (Helvetica, codificación WinAnsi), tablas con cabecera repetida y
/// gráficos de barras y líneas dibujados con primitivas. Se mantiene detrás de
/// <see cref="IGeneradorPdf"/> para poder sustituirlo por una biblioteca.
/// </summary>
public sealed class GeneradorPdfBasico : IGeneradorPdf
{
    private const double AnchoPagina = 841.89;
    private const double AltoPagina = 595.28;
    private const double Margen = 36;
    private const double AltoPie = 30;
    private const double AltoGrafico = 220;
    private const int MaxLineasPorCelda = 10;

    private static readonly (double R, double G, double B)[] Paleta =
    [
        (0.12, 0.47, 0.71), (1.00, 0.50, 0.05), (0.17, 0.63, 0.17),
        (0.84, 0.15, 0.16), (0.58, 0.40, 0.74), (0.55, 0.34, 0.29)
    ];

    public byte[] Generar(DocumentoPdf documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var lienzo = new Lienzo();
        lienzo.Dibujar(documento);
        return lienzo.Ensamblar(documento);
    }

    private sealed class Lienzo
    {
        private readonly List<StringBuilder> _paginas = [];
        private double _y;

        private StringBuilder Actual => _paginas[^1];

        private static double Ancho => AnchoPagina - (2 * Margen);

        private static double LimiteInferior => Margen + AltoPie;

        public void Dibujar(DocumentoPdf documento)
        {
            NuevaPagina();
            Texto(Margen, _y - 16, 16, true, documento.Titulo, 0.1, 0.1, 0.1);
            _y -= 26;

            foreach (MetadatoPdf meta in documento.Metadatos)
            {
                foreach (string linea in Envolver($"{meta.Etiqueta}: {meta.Valor}", Ancho, 9, false))
                {
                    Asegurar(12);
                    Texto(Margen, _y - 9, 9, false, linea, 0.25, 0.25, 0.25);
                    _y -= 12;
                }
            }

            _y -= 8;
            foreach (SeccionPdf seccion in documento.Secciones)
            {
                switch (seccion)
                {
                    case TablaPdf tabla: DibujarTabla(tabla); break;
                    case GraficoPdf grafico: DibujarGrafico(grafico.Grafico); break;
                    case ParrafoPdf parrafo: DibujarParrafo(parrafo.Texto); break;
                }
                _y -= 10;
            }

            DibujarPies(documento.Titulo);
        }

        // ---- Páginas ---------------------------------------------------------------

        private void NuevaPagina()
        {
            _paginas.Add(new StringBuilder());
            _y = AltoPagina - Margen;
        }

        private void Asegurar(double alto)
        {
            if (_y - alto < LimiteInferior) NuevaPagina();
        }

        private void DibujarPies(string titulo)
        {
            for (int i = 0; i < _paginas.Count; i++)
            {
                StringBuilder pagina = _paginas[i];
                Linea(pagina, Margen, Margen + 18, AnchoPagina - Margen, Margen + 18, 0.8, 0.8, 0.8, 0.5);
                TextoEn(pagina, Margen, Margen + 6, 8, false, Recortar($"Timeblock - {titulo}", Ancho - 120, 8, false), 0.4, 0.4, 0.4);
                string numero = $"Página {i + 1} de {_paginas.Count}";
                TextoEn(pagina, AnchoPagina - Margen - Medir(numero, 8, false), Margen + 6, 8, false, numero, 0.4, 0.4, 0.4);
            }
        }

        // ---- Texto -----------------------------------------------------------------

        private void DibujarParrafo(string texto)
        {
            foreach (string linea in Envolver(texto, Ancho, 10, false))
            {
                Asegurar(14);
                Texto(Margen, _y - 10, 10, false, linea, 0.1, 0.1, 0.1);
                _y -= 14;
            }
        }

        // ---- Tablas ----------------------------------------------------------------

        private void DibujarTabla(TablaPdf tabla)
        {
            if (tabla.Titulo is { } titulo)
            {
                Asegurar(40);
                Texto(Margen, _y - 12, 12, true, titulo, 0.1, 0.1, 0.1);
                _y -= 20;
            }

            double totalPeso = tabla.Columnas.Sum(columna => columna.Peso);
            double[] anchos = tabla.Columnas.Select(columna => Ancho * columna.Peso / totalPeso).ToArray();

            DibujarFilaTabla(tabla, anchos, tabla.Columnas.Select(c => c.Encabezado).ToList(), true);
            if (tabla.Filas.Count == 0)
            {
                Asegurar(16);
                Texto(Margen + 4, _y - 11, 9, false, "Sin resultados.", 0.4, 0.4, 0.4);
                _y -= 16;
                return;
            }

            foreach (IReadOnlyList<string> fila in tabla.Filas)
                DibujarFilaTabla(tabla, anchos, fila, false);
        }

        private void DibujarFilaTabla(TablaPdf tabla, double[] anchos, IReadOnlyList<string> celdas, bool cabecera)
        {
            const double tamano = 8.5;
            const double interlineado = 11;
            const double relleno = 4;

            var lineasPorCelda = new List<List<string>>();
            for (int i = 0; i < anchos.Length; i++)
            {
                string valor = i < celdas.Count ? celdas[i] : string.Empty;
                List<string> lineas = Envolver(valor, anchos[i] - (2 * relleno), tamano, cabecera);
                if (lineas.Count > MaxLineasPorCelda)
                {
                    lineas = lineas.Take(MaxLineasPorCelda).ToList();
                    lineas[^1] = Recortar(lineas[^1] + "...", anchos[i] - (2 * relleno) - 2, tamano, cabecera);
                }
                lineasPorCelda.Add(lineas);
            }

            double alto = (Math.Max(1, lineasPorCelda.Max(l => l.Count)) * interlineado) + (2 * relleno);

            if (_y - alto < LimiteInferior)
            {
                NuevaPagina();
                if (!cabecera)
                    DibujarFilaTabla(tabla, anchos, tabla.Columnas.Select(c => c.Encabezado).ToList(), true);
            }

            double x = Margen;
            if (cabecera) Rectangulo(Actual, Margen, _y - alto, Ancho, alto, 0.88, 0.9, 0.93);
            for (int i = 0; i < anchos.Length; i++)
            {
                double y = _y - relleno - 8;
                foreach (string linea in lineasPorCelda[i])
                {
                    double posX = tabla.Columnas[i].AlinearDerecha
                        ? x + anchos[i] - relleno - Medir(linea, tamano, cabecera)
                        : x + relleno;
                    Texto(posX, y, tamano, cabecera, linea, 0.1, 0.1, 0.1);
                    y -= interlineado;
                }
                x += anchos[i];
            }

            Linea(Actual, Margen, _y - alto, Margen + Ancho, _y - alto, 0.8, 0.8, 0.8, 0.5);
            _y -= alto;
        }

        // ---- Gráficos --------------------------------------------------------------

        private void DibujarGrafico(GraficoReporte grafico)
        {
            // Título, leyenda y gráfico juntos: no se separan con un salto de página.
            Asegurar(grafico.Tipo == TipoGrafico.BarrasHorizontales ? 80 : AltoGrafico + 60);
            Texto(Margen, _y - 12, 12, true, grafico.Titulo, 0.1, 0.1, 0.1);
            _y -= 20;

            List<string> categorias = grafico.Series
                .SelectMany(serie => serie.Puntos).Select(punto => punto.Clave).Distinct().ToList();
            decimal maximo = grafico.Series.SelectMany(s => s.Puntos).Select(p => p.Valor ?? 0m)
                .DefaultIfEmpty(0m).Max();

            if (categorias.Count == 0)
            {
                Asegurar(16);
                Texto(Margen + 4, _y - 11, 9, false, "Sin datos para graficar.", 0.4, 0.4, 0.4);
                _y -= 16;
                return;
            }

            if (grafico.Series.Count > 1) DibujarLeyenda(grafico);

            double tope = EscalaAgradable((double)maximo);
            switch (grafico.Tipo)
            {
                case TipoGrafico.BarrasHorizontales: DibujarBarrasHorizontales(grafico, categorias, tope); break;
                case TipoGrafico.Lineas: DibujarLineas(grafico, categorias, tope); break;
                default: DibujarBarras(grafico, categorias, tope); break;
            }
        }

        private void DibujarLeyenda(GraficoReporte grafico)
        {
            double x = Margen;
            Asegurar(16);
            for (int i = 0; i < grafico.Series.Count; i++)
            {
                string nombre = Recortar(grafico.Series[i].Nombre, 160, 8, false);
                double ancho = 14 + Medir(nombre, 8, false) + 14;
                if (x + ancho > Margen + Ancho)
                {
                    x = Margen;
                    _y -= 13;
                    Asegurar(16);
                }
                (double r, double g, double b) = Paleta[i % Paleta.Length];
                Rectangulo(Actual, x, _y - 9, 8, 8, r, g, b);
                Texto(x + 12, _y - 8, 8, false, nombre, 0.2, 0.2, 0.2);
                x += ancho;
            }
            _y -= 16;
        }

        private void DibujarBarras(GraficoReporte grafico, List<string> categorias, double tope)
        {
            Asegurar(AltoGrafico + 20);
            const double izq = 44;
            double x0 = Margen + izq;
            double ancho = Ancho - izq - 8;
            double yTop = _y - 10;
            double alto = AltoGrafico - 50;
            double yBase = yTop - alto;

            Texto(Margen, yTop + 8, 7.5, false, grafico.EjeY, 0.4, 0.4, 0.4);
            DibujarRejilla(x0, ancho, yBase, alto, tope);

            double ranura = ancho / categorias.Count;
            int nSeries = grafico.Series.Count;
            double barra = Math.Min(40, ranura * 0.7 / nSeries);

            for (int c = 0; c < categorias.Count; c++)
            {
                double inicio = x0 + (c * ranura) + ((ranura - (barra * nSeries)) / 2);
                for (int s = 0; s < nSeries; s++)
                {
                    PuntoGrafico? punto = grafico.Series[s].Puntos.FirstOrDefault(p => p.Clave == categorias[c]);
                    if (punto?.Valor is not { } valor) continue;
                    double h = tope <= 0 ? 0 : alto * (double)valor / tope;
                    (double r, double g, double b) = Paleta[s % Paleta.Length];
                    Rectangulo(Actual, inicio + (s * barra), yBase, barra - 1, Math.Max(h, 0.5), r, g, b);
                    string texto = Formato(valor);
                    Texto(inicio + (s * barra) + ((barra - 1 - Medir(texto, 7, false)) / 2), yBase + h + 3, 7, false, texto, 0.2, 0.2, 0.2);
                }

                string etiqueta = Recortar(
                    grafico.Series[0].Puntos.FirstOrDefault(p => p.Clave == categorias[c])?.Etiqueta
                        ?? grafico.Series.SelectMany(se => se.Puntos).First(p => p.Clave == categorias[c]).Etiqueta,
                    ranura - 4, 8, false);
                Texto(x0 + (c * ranura) + ((ranura - Medir(etiqueta, 8, false)) / 2), yBase - 12, 8, false, etiqueta, 0.2, 0.2, 0.2);
            }

            Texto(x0 + ((ancho - Medir(grafico.EjeX, 7.5, false)) / 2), yBase - 26, 7.5, false, grafico.EjeX, 0.4, 0.4, 0.4);
            _y = yBase - 34;
        }

        private void DibujarLineas(GraficoReporte grafico, List<string> categorias, double tope)
        {
            Asegurar(AltoGrafico + 20);
            const double izq = 44;
            double x0 = Margen + izq;
            double ancho = Ancho - izq - 8;
            double yTop = _y - 10;
            double alto = AltoGrafico - 50;
            double yBase = yTop - alto;

            Texto(Margen, yTop + 8, 7.5, false, grafico.EjeY, 0.4, 0.4, 0.4);
            DibujarRejilla(x0, ancho, yBase, alto, tope);

            double paso = categorias.Count == 1 ? 0 : (ancho - 20) / (categorias.Count - 1);
            double X(int c) => categorias.Count == 1 ? x0 + (ancho / 2) : x0 + 10 + (c * paso);

            for (int s = 0; s < grafico.Series.Count; s++)
            {
                (double r, double g, double b) = Paleta[s % Paleta.Length];
                double? anteriorX = null, anteriorY = null;
                for (int c = 0; c < categorias.Count; c++)
                {
                    PuntoGrafico? punto = grafico.Series[s].Puntos.FirstOrDefault(p => p.Clave == categorias[c]);
                    if (punto?.Valor is not { } valor) { anteriorX = anteriorY = null; continue; }
                    double px = X(c);
                    double py = yBase + (tope <= 0 ? 0 : alto * (double)valor / tope);
                    if (anteriorX is { } ax && anteriorY is { } ay) Linea(Actual, ax, ay, px, py, r, g, b, 1.5);
                    Rectangulo(Actual, px - 2, py - 2, 4, 4, r, g, b);
                    string texto = Formato(valor);
                    Texto(px - (Medir(texto, 7, false) / 2), py + 5, 7, false, texto, 0.2, 0.2, 0.2);
                    anteriorX = px;
                    anteriorY = py;
                }
            }

            // Si hay muchas categorías, se rotula una de cada varias para que no se solapen.
            double maxEtiqueta = categorias
                .Select(c => Medir(grafico.Series.SelectMany(se => se.Puntos).First(p => p.Clave == c).Etiqueta, 8, false))
                .Max() + 6;
            int salto = Math.Max(1, (int)Math.Ceiling(maxEtiqueta / Math.Max(paso, 1)));
            for (int c = 0; c < categorias.Count; c += salto)
            {
                string etiqueta = grafico.Series.SelectMany(se => se.Puntos).First(p => p.Clave == categorias[c]).Etiqueta;
                Texto(X(c) - (Medir(etiqueta, 8, false) / 2), yBase - 12, 8, false, etiqueta, 0.2, 0.2, 0.2);
            }

            Texto(x0 + ((ancho - Medir(grafico.EjeX, 7.5, false)) / 2), yBase - 26, 7.5, false, grafico.EjeX, 0.4, 0.4, 0.4);
            _y = yBase - 34;
        }

        private void DibujarBarrasHorizontales(GraficoReporte grafico, List<string> categorias, double tope)
        {
            const double ranura = 16;
            const double etiquetas = 190;
            double x0 = Margen + etiquetas;
            double ancho = Ancho - etiquetas - 40;

            // Si hay más categorías de las que caben en la página, el gráfico continúa
            // en la siguiente con la misma escala.
            int indice = 0;
            while (indice < categorias.Count)
            {
                Asegurar(ranura * 3);
                int caben = Math.Max(1, (int)((_y - LimiteInferior - 10) / ranura));
                int cuantas = Math.Min(caben, categorias.Count - indice);

                for (int c = 0; c < cuantas; c++)
                {
                    string clave = categorias[indice + c];
                    double y = _y - ((c + 1) * ranura);
                    string etiqueta = Recortar(
                        grafico.Series.SelectMany(se => se.Puntos).First(p => p.Clave == clave).Etiqueta, etiquetas - 8, 8, false);
                    Texto(Margen, y + 4, 8, false, etiqueta, 0.2, 0.2, 0.2);

                    for (int s = 0; s < grafico.Series.Count; s++)
                    {
                        PuntoGrafico? punto = grafico.Series[s].Puntos.FirstOrDefault(p => p.Clave == clave);
                        if (punto?.Valor is not { } valor) continue;
                        double w = tope <= 0 ? 0 : ancho * (double)valor / tope;
                        (double r, double g, double b) = Paleta[s % Paleta.Length];
                        Rectangulo(Actual, x0, y + 2, Math.Max(w, 0.5), ranura - 5, r, g, b);
                        Texto(x0 + w + 4, y + 4, 8, false, Formato(valor), 0.2, 0.2, 0.2);
                    }
                }

                Linea(Actual, x0, _y - (cuantas * ranura), x0, _y, 0.6, 0.6, 0.6, 0.5);
                _y -= (cuantas * ranura) + 6;
                indice += cuantas;
                if (indice < categorias.Count) NuevaPagina();
            }
        }

        private void DibujarRejilla(double x0, double ancho, double yBase, double alto, double tope)
        {
            const int divisiones = 4;
            for (int i = 0; i <= divisiones; i++)
            {
                double y = yBase + (alto * i / divisiones);
                Linea(Actual, x0, y, x0 + ancho, y, 0.85, 0.85, 0.85, 0.5);
                string texto = Formato((decimal)(tope * i / divisiones));
                Texto(x0 - 6 - Medir(texto, 7, false), y - 2.5, 7, false, texto, 0.4, 0.4, 0.4);
            }
            Linea(Actual, x0, yBase, x0 + ancho, yBase, 0.4, 0.4, 0.4, 0.8);
        }

        // ---- Ensamblado del archivo ---------------------------------------------------

        public byte[] Ensamblar(DocumentoPdf documento)
        {
            var cuerpos = new List<byte[]>();
            int total = _paginas.Count;
            int primeraPagina = 5;
            int info = primeraPagina + (2 * total);

            cuerpos.Add(Bytes("<< /Type /Catalog /Pages 2 0 R >>"));
            string kids = string.Join(" ", Enumerable.Range(0, total).Select(i => $"{primeraPagina + (2 * i)} 0 R"));
            cuerpos.Add(Bytes($"<< /Type /Pages /Kids [{kids}] /Count {total} >>"));
            cuerpos.Add(Bytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
            cuerpos.Add(Bytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));

            for (int i = 0; i < total; i++)
            {
                int contenido = primeraPagina + (2 * i) + 1;
                cuerpos.Add(Bytes(
                    $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {N(AnchoPagina)} {N(AltoPagina)}] " +
                    $"/Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {contenido} 0 R >>"));

                byte[] flujo = Bytes(_paginas[i].ToString());
                using var ms = new MemoryStream();
                ms.Write(Bytes($"<< /Length {flujo.Length} >>\nstream\n"));
                ms.Write(flujo);
                ms.Write(Bytes("\nendstream"));
                cuerpos.Add(ms.ToArray());
            }

            string fecha = documento.GeneradoEn.UtcDateTime.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
            cuerpos.Add(Bytes(
                $"<< /Title {Literal(documento.Titulo)} /Producer (Timeblock) /CreationDate (D:{fecha}Z) >>"));

            using var salida = new MemoryStream();
            salida.Write(Bytes("%PDF-1.4\n"));
            salida.Write([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);

            var offsets = new List<long>();
            for (int i = 0; i < cuerpos.Count; i++)
            {
                offsets.Add(salida.Position);
                salida.Write(Bytes($"{i + 1} 0 obj\n"));
                salida.Write(cuerpos[i]);
                salida.Write(Bytes("\nendobj\n"));
            }

            long inicioXref = salida.Position;
            var xref = new StringBuilder();
            xref.Append($"xref\n0 {cuerpos.Count + 1}\n0000000000 65535 f \n");
            foreach (long offset in offsets) xref.Append($"{offset:D10} 00000 n \n");
            xref.Append($"trailer\n<< /Size {cuerpos.Count + 1} /Root 1 0 R /Info {info} 0 R >>\nstartxref\n{inicioXref}\n%%EOF\n");
            salida.Write(Bytes(xref.ToString()));
            return salida.ToArray();
        }

        // ---- Primitivas de dibujo ----------------------------------------------------

        private void Texto(double x, double y, double tamano, bool negrita, string texto, double r, double g, double b) =>
            TextoEn(Actual, x, y, tamano, negrita, texto, r, g, b);

        private static void TextoEn(
            StringBuilder pagina, double x, double y, double tamano, bool negrita, string texto,
            double r, double g, double b)
        {
            if (texto.Length == 0) return;
            pagina.Append($"{N(r)} {N(g)} {N(b)} rg BT /{(negrita ? "F2" : "F1")} {N(tamano)} Tf {N(x)} {N(y)} Td {Literal(texto)} Tj ET\n");
        }

        private static void Rectangulo(StringBuilder pagina, double x, double y, double ancho, double alto, double r, double g, double b) =>
            pagina.Append($"{N(r)} {N(g)} {N(b)} rg {N(x)} {N(y)} {N(ancho)} {N(alto)} re f\n");

        private static void Linea(
            StringBuilder pagina, double x1, double y1, double x2, double y2, double r, double g, double b, double grosor) =>
            pagina.Append($"{N(r)} {N(g)} {N(b)} RG {N(grosor)} w {N(x1)} {N(y1)} m {N(x2)} {N(y2)} l S\n");
    }

    // ---- Texto: medición, ajuste y codificación ------------------------------------------

    private static readonly Dictionary<char, int> AnchosRegular = CrearAnchos(
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~",
        [278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278,
         556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556, 1015,
         667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611,
         278, 278, 278, 469, 556, 333,
         556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500,
         334, 260, 334, 584]);

    private static readonly Dictionary<char, int> AnchosNegrita = CrearAnchos(
        " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~",
        [278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278,
         556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611, 975,
         722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611,
         333, 278, 333, 584, 556, 333,
         556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500,
         389, 280, 389, 584]);

    private static Dictionary<char, int> CrearAnchos(string caracteres, int[] anchos)
    {
        var mapa = new Dictionary<char, int>();
        for (int i = 0; i < caracteres.Length; i++) mapa[caracteres[i]] = anchos[i];
        return mapa;
    }

    private const string SinAcento = "AAAAAAACEEEEIIIIDNOOOOOxOUUUUYTsaaaaaaaceeeeiiiidnooooo/ouuuuyty";

    /// <summary>Ancho en puntos. Las letras acentuadas miden como su letra base.</summary>
    private static double Medir(string texto, double tamano, bool negrita)
    {
        Dictionary<char, int> tabla = negrita ? AnchosNegrita : AnchosRegular;
        double suma = 0;
        foreach (char c in texto)
        {
            char baseLetra = c is >= '\u00C0' and <= '\u00FF' ? SinAcento[c - '\u00C0'] : c;
            suma += tabla.TryGetValue(baseLetra, out int ancho) ? ancho : 556;
        }
        return suma * tamano / 1000.0;
    }

    private static List<string> Envolver(string texto, double ancho, double tamano, bool negrita)
    {
        var lineas = new List<string>();
        foreach (string parrafo in (texto ?? string.Empty).Replace("\r", string.Empty).Split('\n'))
        {
            string actual = string.Empty;
            foreach (string palabra in parrafo.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string candidata = actual.Length == 0 ? palabra : $"{actual} {palabra}";
                if (Medir(candidata, tamano, negrita) <= ancho)
                {
                    actual = candidata;
                    continue;
                }

                if (actual.Length > 0) lineas.Add(actual);
                actual = palabra;

                // Palabra más ancha que la celda (por ejemplo, un identificador): se parte.
                while (Medir(actual, tamano, negrita) > ancho && actual.Length > 1)
                {
                    int corte = actual.Length - 1;
                    while (corte > 1 && Medir(actual[..corte], tamano, negrita) > ancho) corte--;
                    lineas.Add(actual[..corte]);
                    actual = actual[corte..];
                }
            }
            lineas.Add(actual);
        }
        return lineas;
    }

    private static string Recortar(string texto, double ancho, double tamano, bool negrita)
    {
        if (Medir(texto, tamano, negrita) <= ancho) return texto;
        string recortado = texto;
        while (recortado.Length > 1 && Medir(recortado + "...", tamano, negrita) > ancho)
            recortado = recortado[..^1];
        return recortado + "...";
    }

    private static string Formato(decimal valor) =>
        valor == decimal.Truncate(valor)
            ? decimal.Truncate(valor).ToString(CultureInfo.InvariantCulture)
            : valor.ToString("0.##", CultureInfo.InvariantCulture);

    private static string N(double valor) => valor.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Tope «redondo» del eje (1, 2, 5, 10 × 10^k) que contiene el máximo.</summary>
    private static double EscalaAgradable(double maximo)
    {
        if (maximo <= 0) return 1;
        double potencia = Math.Pow(10, Math.Floor(Math.Log10(maximo)));
        double fraccion = maximo / potencia;
        double bonito = fraccion <= 1 ? 1 : fraccion <= 2 ? 2 : fraccion <= 4 ? 4 : fraccion <= 5 ? 5 : 10;
        return bonito * potencia;
    }

    private static readonly Dictionary<char, byte> Cp1252 = new()
    {
        ['€'] = 0x80, ['‚'] = 0x82, ['„'] = 0x84, ['…'] = 0x85, ['‘'] = 0x91, ['’'] = 0x92,
        ['“'] = 0x93, ['”'] = 0x94, ['•'] = 0x95, ['–'] = 0x96, ['—'] = 0x97
    };

    /// <summary>
    /// Cadena literal de PDF en WinAnsi. Lo no representable (por ejemplo emojis)
    /// se sustituye por «?», en lugar de producir un archivo inválido.
    /// </summary>
    private static string Literal(string texto)
    {
        var sb = new StringBuilder("(");
        foreach (char c in texto)
        {
            int codigo = c < 0x80 || (c >= 0xA0 && c <= 0xFF) ? c
                : Cp1252.TryGetValue(c, out byte b) ? b
                : '?';
            if (codigo < 0x20) codigo = ' ';
            if (codigo is '(' or ')' or '\\') sb.Append('\\');
            sb.Append((char)codigo);
        }
        return sb.Append(')').ToString();
    }

    /// <summary>Cada carácter de la cadena es un byte (0–255).</summary>
    private static byte[] Bytes(string texto) => Encoding.Latin1.GetBytes(texto);
}
