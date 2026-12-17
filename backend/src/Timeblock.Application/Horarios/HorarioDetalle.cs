using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Horarios;

/// <param name="Cobertura">Solo se calcula al generar: la selección completa de candidatos no se conserva.</param>
/// <param name="OptimizacionCompleta">Solo al generar; verdadero si se comprobó que no hay mejor programación.</param>
public sealed record HorarioDetalle(
    Horario Horario,
    IReadOnlyList<BloqueEnHorarioDetalle> Bloques,
    IReadOnlyList<CoberturaAsignatura>? Cobertura = null,
    bool? OptimizacionCompleta = null)
{
    /// Cantidad de imparticiones; las repeticiones en fechas distintas cuentan.
    public int CantTotalBloques => Horario.CantidadImparticionesSolicitada ?? Bloques.Count;

    /// <summary>Resumen de criterios; nulo en horarios sin parámetros de generación.</summary>
    public ResumenHorario? Resumen => ResumenHorario.De(this);
}

public sealed record BloqueEnHorarioDetalle(
    BloqueEnHorario Asociacion,
    BloqueContenido Bloque);

public sealed record CoberturaAsignatura(
    Guid AsignaturaId, int BloquesSeleccionados, int BloquesRequeridos, int BloquesUtilizados);

public sealed record ResumenHorario(
    int Imparticiones,
    int BloquesDistintos,
    int Teoria,
    int Practica,
    int Laboratorio,
    decimal ComplejidadPromedio,
    NivelComplejidad NivelComplejidad,
    IReadOnlyList<CoberturaAsignatura>? Cobertura)
{
    public static ResumenHorario? De(HorarioDetalle detalle)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        if (detalle.Horario.CantidadImparticionesSolicitada is null || detalle.Bloques.Count == 0) return null;

        decimal promedio = decimal.Round(detalle.Bloques.Average(b => (decimal)b.Bloque.NivelComplejidad), 2);
        decimal exacto = detalle.Bloques.Average(b => (decimal)b.Bloque.NivelComplejidad);
        NivelComplejidad nivel = exacto < 1.5m ? NivelComplejidad.Bajo
            : exacto < 2.5m ? NivelComplejidad.Medio : NivelComplejidad.Alto;
        int Contar(TipoActividad tipo) => detalle.Bloques.Count(b => b.Bloque.TipoActividad == tipo);
        return new ResumenHorario(
            detalle.Bloques.Count,
            detalle.Bloques.Select(b => b.Bloque.Id).Distinct().Count(),
            Contar(TipoActividad.Teoria), Contar(TipoActividad.Practica), Contar(TipoActividad.Laboratorio),
            promedio, nivel, detalle.Cobertura);
    }
}
