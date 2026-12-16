namespace Timeblock.Application.Reportes;

/// <summary>Conteos observados y oportunidades sin registro de asistencia.</summary>
public sealed record EstadisticasAsistencia(int Presentes, int Ausentes, int Tardanzas, int Justificadas, int SinRegistro)
{
    public int Registrados => Presentes + Ausentes + Tardanzas + Justificadas;

    /// <summary>Porcentaje de presencia o tardanza sobre registros, o null sin registros.</summary>
    public decimal? TasaAsistencia => Registrados == 0 ? null : 100m * (Presentes + Tardanzas) / Registrados;

    /// <summary>Porcentaje de ausencias confirmadas sobre registros, o null sin registros.</summary>
    public decimal? TasaInasistencia => Registrados == 0 ? null : 100m * Ausentes / Registrados;
}

/// <summary>Operaciones estadísticas compartidas por los reportes de asistencia.</summary>
public static class CalculosAsistencia
{
    /// <summary>
    /// Correlación de Pearson entre complejidad y tasa de asistencia por impartición.
    /// Devuelve null cuando hay menos de dos observaciones o alguna variable no varía.
    /// </summary>
    public static double? Pearson(IEnumerable<(double Complejidad, double Asistencia)> observaciones)
    {
        var datos = observaciones.ToArray();
        if (datos.Length < 2) return null;

        double mediaX = datos.Average(d => d.Complejidad);
        double mediaY = datos.Average(d => d.Asistencia);
        double covarianza = 0, varianzaX = 0, varianzaY = 0;
        foreach (var dato in datos)
        {
            double x = dato.Complejidad - mediaX;
            double y = dato.Asistencia - mediaY;
            covarianza += x * y;
            varianzaX += x * x;
            varianzaY += y * y;
        }

        return varianzaX == 0 || varianzaY == 0
            ? null
            : Math.Clamp(covarianza / Math.Sqrt(varianzaX * varianzaY), -1d, 1d);
    }
}
