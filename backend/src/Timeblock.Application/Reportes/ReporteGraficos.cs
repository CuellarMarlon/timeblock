using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Reportes;

/// <summary>
/// Construye los gráficos de cada reporte a partir de datos ya calculados con el
/// alcance aplicado. Son funciones puras: no consultan nada.
/// </summary>
public static class ReporteGraficos
{
    private static readonly NivelComplejidad[] Niveles =
        [NivelComplejidad.Bajo, NivelComplejidad.Medio, NivelComplejidad.Alto];

    private static readonly TipoActividad[] Tipos =
        [TipoActividad.Teoria, TipoActividad.Practica, TipoActividad.Laboratorio];

    public static IReadOnlyList<GraficoReporte> HorariosGenerados(ResumenHorariosGenerados resumen)
    {
        ArgumentNullException.ThrowIfNull(resumen);

        return
        [
            new GraficoReporte(
                "horariosPorEstado", "Horarios generados por estado", TipoGrafico.Barras, "Estado", "Horarios",
                [
                    new SerieGrafico("Horarios",
                        Enum.GetValues<EstadoHorario>()
                            .Select(estado => new PuntoGrafico(
                                EtiquetasReporte.Clave(estado),
                                EtiquetasReporte.Estado(estado),
                                resumen.PorEstado.GetValueOrDefault(estado)))
                            .ToList())
                ]),
            new GraficoReporte(
                "horariosPorComplejidad", "Horarios generados por complejidad solicitada", TipoGrafico.Barras,
                "Complejidad", "Horarios",
                [
                    new SerieGrafico("Horarios",
                        Niveles.Select(nivel => new PuntoGrafico(
                                EtiquetasReporte.Clave(nivel),
                                EtiquetasReporte.Nivel(nivel),
                                resumen.PorComplejidad.GetValueOrDefault(nivel)))
                            .ToList())
                ])
        ];
    }

    public static IReadOnlyList<GraficoReporte> BloquesMasImpartidos(
        IReadOnlyList<BloqueMasImpartidoReporte> bloques)
    {
        ArgumentNullException.ThrowIfNull(bloques);

        return
        [
            new GraficoReporte(
                "imparticionesPorBloque", "Imparticiones por bloque", TipoGrafico.BarrasHorizontales,
                "Imparticiones", "Bloque",
                [
                    new SerieGrafico("Imparticiones",
                        bloques.Select(bloque => new PuntoGrafico(
                                bloque.BloqueId.ToString(), bloque.Descripcion, bloque.Imparticiones))
                            .ToList())
                ]),
            new GraficoReporte(
                "imparticionesPorComplejidad", "Imparticiones por complejidad", TipoGrafico.Barras,
                "Complejidad", "Imparticiones",
                [
                    new SerieGrafico("Imparticiones",
                        Niveles.Select(nivel => new PuntoGrafico(
                                EtiquetasReporte.Clave(nivel),
                                EtiquetasReporte.Nivel(nivel),
                                bloques.Where(bloque => bloque.NivelComplejidad == nivel)
                                    .Sum(bloque => bloque.Imparticiones)))
                            .ToList())
                ])
        ];
    }

    public static IReadOnlyList<GraficoReporte> HorariosValidados(ResumenHorariosValidados resumen)
    {
        ArgumentNullException.ThrowIfNull(resumen);

        return
        [
            new GraficoReporte(
                "validacionesPorMes", "Validaciones por mes", TipoGrafico.Lineas, "Mes", "Validaciones",
                [new SerieGrafico("Validaciones", PuntosPorMes(resumen.PorMes))]),
            new GraficoReporte(
                "validacionesPorPrograma", "Validaciones por programa", TipoGrafico.Barras,
                "Programa", "Validaciones",
                [
                    new SerieGrafico("Validaciones",
                        resumen.PorPrograma.Select(programa => new PuntoGrafico(
                                programa.ProgramaId.ToString(), programa.ProgramaNombre, programa.Cantidad))
                            .ToList())
                ])
        ];
    }

    public static IReadOnlyList<GraficoReporte> ComparacionProgramas(
        IReadOnlyList<ComparacionProgramaReporte> programas)
    {
        ArgumentNullException.ThrowIfNull(programas);

        return
        [
            new GraficoReporte(
                "imparticionesPorComplejidad", "Imparticiones por complejidad y programa", TipoGrafico.Barras,
                "Complejidad", "Imparticiones",
                programas.Select(programa => new SerieGrafico(
                    programa.ProgramaNombre,
                    Niveles.Select(nivel => new PuntoGrafico(
                            EtiquetasReporte.Clave(nivel),
                            EtiquetasReporte.Nivel(nivel),
                            programa.PorComplejidad.FirstOrDefault(d => d.NivelComplejidad == nivel)?.Imparticiones ?? 0))
                        .ToList())).ToList()),
            new GraficoReporte(
                "proporcionesPorTipo", "Proporción por tipo de actividad y programa", TipoGrafico.Barras,
                "Tipo de actividad", "Porcentaje",
                programas.Select(programa => new SerieGrafico(
                    programa.ProgramaNombre,
                    Tipos.Select(tipo => new PuntoGrafico(
                            EtiquetasReporte.Clave(tipo),
                            EtiquetasReporte.Tipo(tipo),
                            ReporteOrdenador.Porcentaje(CantidadDe(programa, tipo), programa.Imparticiones)))
                        .ToList())).ToList()),
            new GraficoReporte(
                "complejidadPromedio", "Complejidad promedio por programa", TipoGrafico.Barras,
                "Programa", "Complejidad promedio (1 a 3)",
                [
                    new SerieGrafico("Complejidad promedio",
                        programas.Select(programa => new PuntoGrafico(
                                programa.ProgramaId.ToString(), programa.ProgramaNombre, programa.ComplejidadPromedio))
                            .ToList())
                ])
        ];
    }

    private static int CantidadDe(ComparacionProgramaReporte programa, TipoActividad tipo) => tipo switch
    {
        TipoActividad.Teoria => programa.Teoria,
        TipoActividad.Practica => programa.Practica,
        _ => programa.Laboratorio
    };

    /// <summary>Un punto por mes entre el primero y el último con datos; los meses intermedios sin validaciones valen 0.</summary>
    private static List<PuntoGrafico> PuntosPorMes(IReadOnlyList<MesValidaciones> meses)
    {
        if (meses.Count == 0) return [];

        Dictionary<(int, int), int> cantidades = meses
            .GroupBy(mes => (mes.Anio, mes.Mes))
            .ToDictionary(grupo => grupo.Key, grupo => grupo.Sum(mes => mes.Cantidad));

        int primero = cantidades.Keys.Min(clave => (clave.Item1 * 12) + (clave.Item2 - 1));
        int ultimo = cantidades.Keys.Max(clave => (clave.Item1 * 12) + (clave.Item2 - 1));

        var puntos = new List<PuntoGrafico>();
        for (int indice = primero; indice <= ultimo; indice++)
        {
            int anio = indice / 12;
            int mes = (indice % 12) + 1;
            puntos.Add(new PuntoGrafico(
                $"{anio:0000}-{mes:00}",
                EtiquetasReporte.Mes(anio, mes),
                cantidades.GetValueOrDefault((anio, mes))));
        }
        return puntos;
    }
}
