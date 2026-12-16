namespace Timeblock.Application.Reportes;

/// <summary>
/// Ordenación en memoria de los reportes que no se pagina (RF36 y RF39). Se
/// aplica sobre el resultado completo ya calculado; es estable, de modo que los
/// empates conservan el orden de entrada (el desempate fijo del reporte). Los
/// nulos van siempre al final. El texto se compara sin distinguir mayúsculas.
/// </summary>
public static class ReporteOrdenador
{
    private static readonly StringComparer Texto = StringComparer.InvariantCultureIgnoreCase;

    public static IReadOnlyList<BloqueMasImpartidoReporte> Ordenar(
        IReadOnlyList<BloqueMasImpartidoReporte> filas, ReporteOrden? orden)
    {
        if (orden is null || orden.EsPorDefecto) return filas;
        // Solo dirección: se aplica a la columna por defecto del reporte (imparticiones).
        string columna = orden.Columna ?? "imparticiones";
        bool desc = orden.Descendente ?? ReporteColumnas.DescendentePorDefecto(columna);

        return columna switch
        {
            "descripcion" => Por(filas, f => f.Descripcion, desc, Texto),
            "asignaturaNombre" => Por(filas, f => f.AsignaturaNombre, desc, Texto),
            "tipoActividad" => Por(filas, f => (int)f.TipoActividad, desc),
            "nivelComplejidad" => Por(filas, f => (int)f.NivelComplejidad, desc),
            "imparticiones" => Por(filas, f => f.Imparticiones, desc),
            _ => filas
        };
    }

    public static IReadOnlyList<ComparacionProgramaReporte> Ordenar(
        IReadOnlyList<ComparacionProgramaReporte> filas, ReporteOrden? orden)
    {
        if (orden is null || orden.EsPorDefecto) return filas;
        // Solo dirección: el orden por defecto es el de los programaIds solicitados;
        // descendente lo invierte y ascendente lo deja igual.
        if (orden.Columna is not { } columna)
            return orden.Descendente == true ? filas.Reverse().ToList() : filas;
        bool desc = orden.Descendente ?? ReporteColumnas.DescendentePorDefecto(columna);

        return columna switch
        {
            "programaNombre" => Por(filas, f => f.ProgramaNombre, desc, Texto),
            "horariosConsiderados" => Por(filas, f => f.HorariosConsiderados, desc),
            "imparticiones" => Por(filas, f => f.Imparticiones, desc),
            "proporciones.teoria" => Por(filas, f => Porcentaje(f.Teoria, f.Imparticiones), desc),
            "proporciones.practica" => Por(filas, f => Porcentaje(f.Practica, f.Imparticiones), desc),
            "proporciones.laboratorio" => Por(filas, f => Porcentaje(f.Laboratorio, f.Imparticiones), desc),
            "complejidadPromedio" => PorNulable(filas, f => f.ComplejidadPromedio, desc),
            "nivelComplejidad" => PorNulable(filas, f => (int?)f.NivelComplejidad, desc),
            "equilibrio.horariosEnEquilibrio" => Por(filas, f => f.Equilibrio.HorariosEnEquilibrio, desc),
            "equilibrio.equilibrado" => Por(filas, f => f.Equilibrio.Equilibrado, desc),
            _ => filas
        };
    }

    /// <summary>
    /// Mismo redondeo que la respuesta de la API: porcentaje entero, mitades
    /// hacia arriba, 0 sin imparticiones.
    /// </summary>
    public static int Porcentaje(int cantidad, int total) =>
        total == 0 ? 0 : (int)decimal.Round(cantidad * 100m / total, MidpointRounding.AwayFromZero);

    private static IReadOnlyList<T> Por<T, TKey>(
        IReadOnlyList<T> filas, Func<T, TKey> clave, bool descendente, IComparer<TKey>? comparador = null) =>
        (descendente
            ? filas.OrderByDescending(clave, comparador)
            : filas.OrderBy(clave, comparador)).ToList();

    private static IReadOnlyList<T> PorNulable<T, TKey>(
        IReadOnlyList<T> filas, Func<T, TKey?> clave, bool descendente)
        where TKey : struct, IComparable<TKey>
    {
        IOrderedEnumerable<T> primero = filas.OrderBy(fila => clave(fila) is null);
        return (descendente
            ? primero.ThenByDescending(fila => clave(fila) ?? default(TKey))
            : primero.ThenBy(fila => clave(fila) ?? default(TKey))).ToList();
    }
}
