using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;

namespace Timeblock.Domain.Horarios;

/// <summary>Parámetros solicitados para una generación semestral.</summary>
public sealed record ParametrosGeneracion
{
    public int CantidadImparticiones { get; }
    public decimal ProporcionTeoria { get; }
    public decimal ProporcionPractica { get; }
    public decimal ProporcionLaboratorio { get; }
    public decimal Cobertura { get; }
    public NivelComplejidad Complejidad { get; }

    public ParametrosGeneracion(int cantidadImparticiones, decimal proporcionTeoria,
        decimal proporcionPractica, decimal proporcionLaboratorio, decimal cobertura, NivelComplejidad complejidad)
    {
        if (cantidadImparticiones <= 0) throw new DomainException("La cantidad de imparticiones debe ser positiva.");
        if (proporcionTeoria is < 0 or > 1 || proporcionPractica is < 0 or > 1 ||
            proporcionLaboratorio is < 0 or > 1 || proporcionTeoria + proporcionPractica + proporcionLaboratorio != 1)
            throw new DomainException("Las proporciones deben estar entre 0 y 1 y sumar 1.");
        if (cobertura is < 0 or > 1) throw new DomainException("La cobertura debe estar entre 0 y 1.");
        if (!Enum.IsDefined(complejidad)) throw new DomainException("El nivel de complejidad no es válido.");
        CantidadImparticiones = cantidadImparticiones;
        ProporcionTeoria = proporcionTeoria;
        ProporcionPractica = proporcionPractica;
        ProporcionLaboratorio = proporcionLaboratorio;
        Cobertura = cobertura;
        Complejidad = complejidad;
    }

    /// <summary>Asigna los restos mayores; en empate: teoría, práctica, laboratorio.</summary>
    public IReadOnlyDictionary<TipoActividad, int> Distribucion()
    {
        var partes = new[]
        {
            (Tipo: TipoActividad.Teoria, Ideal: CantidadImparticiones * ProporcionTeoria),
            (Tipo: TipoActividad.Practica, Ideal: CantidadImparticiones * ProporcionPractica),
            (Tipo: TipoActividad.Laboratorio, Ideal: CantidadImparticiones * ProporcionLaboratorio)
        };
        var resultado = partes.ToDictionary(p => p.Tipo, p => (int)decimal.Floor(p.Ideal));
        int faltantes = CantidadImparticiones - resultado.Values.Sum();
        foreach (var parte in partes.OrderByDescending(p => p.Ideal - decimal.Floor(p.Ideal))
                     .ThenBy(p => p.Tipo).Take(faltantes))
            resultado[parte.Tipo]++;
        return resultado;
    }

    public int CoberturaMinima(int candidatos)
    {
        if (candidatos < 0) throw new DomainException("La cantidad de candidatos no puede ser negativa.");
        return (int)decimal.Ceiling(candidatos * Cobertura);
    }

    public bool CumpleComplejidad(IEnumerable<NivelComplejidad> imparticiones)
    {
        ArgumentNullException.ThrowIfNull(imparticiones);
        var niveles = imparticiones.ToArray();
        if (niveles.Length == 0 || niveles.Any(n => !Enum.IsDefined(n))) return false;
        decimal promedio = niveles.Average(n => (decimal)n);
        return Complejidad switch
        {
            NivelComplejidad.Bajo => promedio < 1.5m,
            NivelComplejidad.Medio => promedio >= 1.5m && promedio < 2.5m,
            NivelComplejidad.Alto => promedio >= 2.5m,
            _ => false
        };
    }
}
