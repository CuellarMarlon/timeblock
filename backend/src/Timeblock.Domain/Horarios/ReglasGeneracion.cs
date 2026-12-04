using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;

namespace Timeblock.Domain.Horarios;

/// <summary>Comprobaciones independientes del algoritmo de búsqueda.</summary>
public static class ReglasGeneracion
{
    /// <summary>Preferencias aplicables únicamente a soluciones ya válidas.</summary>
    public static PreferenciaGeneracion MedirPreferencia(IEnumerable<ImparticionPreferencia> imparticiones)
    {
        ArgumentNullException.ThrowIfNull(imparticiones);
        var entradas = imparticiones.ToArray();
        int cambios = 0;
        foreach (var espacio in entradas.GroupBy(i => (i.AsignaturaId, i.Fecha.DayOfWeek, i.HoraInicio, i.HoraFin, i.AulaId)))
        {
            TipoActividad? anterior = null;
            foreach (var clase in espacio.OrderBy(i => i.Fecha))
            {
                if (anterior.HasValue && anterior.Value != clase.TipoActividad) cambios++;
                anterior = clase.TipoActividad;
            }
        }
        return new PreferenciaGeneracion(entradas.Select(i => i.BloqueId).Distinct().Count(), cambios);
    }

    /// <summary>Comprueba los espacios observados sin exigir clase en todas las semanas.</summary>
    public static bool RespetaPlantilla(PeriodoAcademico periodo, IEnumerable<EspacioSemestral> clases)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(clases);
        var entradas = clases.ToArray();
        if (entradas.Any(e => !periodo.Contiene(e.Fecha) || e.HoraInicio >= e.HoraFin ||
            e.AsignaturaId == Guid.Empty || e.AulaId == Guid.Empty)) return false;
        return entradas.GroupBy(e => (e.Fecha.DayOfWeek, e.HoraInicio)).All(grupo =>
            grupo.Select(e => (e.AsignaturaId, e.HoraFin, e.AulaId)).Distinct().Count() == 1);
    }

    public static bool CumpleCantidadYProporciones(
        ParametrosGeneracion parametros, IEnumerable<BloqueContenido> imparticiones)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        ArgumentNullException.ThrowIfNull(imparticiones);
        var bloques = imparticiones.ToArray();
        if (bloques.Length != parametros.CantidadImparticiones) return false;
        var cantidades = bloques.GroupBy(b => b.TipoActividad).ToDictionary(g => g.Key, g => g.Count());
        return parametros.Distribucion().All(p => cantidades.GetValueOrDefault(p.Key) == p.Value);
    }

    public static bool CumpleCobertura(
        IEnumerable<BloqueContenido> candidatos, IEnumerable<BloqueContenido> utilizados, decimal cobertura)
    {
        ArgumentNullException.ThrowIfNull(candidatos);
        ArgumentNullException.ThrowIfNull(utilizados);
        if (cobertura is < 0 or > 1) throw new DomainException("La cobertura debe estar entre 0 y 1.");
        BloqueContenido[] seleccion = candidatos.ToArray();
        BloqueContenido[] usados = utilizados.ToArray();
        var ids = seleccion.Select(b => b.Id).ToHashSet();
        if (seleccion.Length != ids.Count || usados.Any(b => !ids.Contains(b.Id))) return false;
        var asignaturas = seleccion.ToDictionary(b => b.Id, b => b.AsignaturaId);
        if (usados.Any(b => asignaturas[b.Id] != b.AsignaturaId)) return false;
        var usadosPorAsignatura = usados.GroupBy(b => b.AsignaturaId)
            .ToDictionary(g => g.Key, g => g.Select(b => b.Id).Distinct().Count());
        return seleccion.GroupBy(b => b.AsignaturaId).All(g =>
            usadosPorAsignatura.GetValueOrDefault(g.Key) >= decimal.Ceiling(g.Count() * cobertura));
    }

    /// <summary>Compara el conjunto distinto utilizado antes y después de una edición.</summary>
    public static bool ConservaCoberturaAlEditar(
        IEnumerable<BloqueContenido> anteriores, IEnumerable<BloqueContenido> posteriores)
    {
        ArgumentNullException.ThrowIfNull(anteriores);
        ArgumentNullException.ThrowIfNull(posteriores);
        var antes = anteriores.GroupBy(b => b.AsignaturaId)
            .ToDictionary(g => g.Key, g => g.Select(b => b.Id).Distinct().Count());
        var despues = posteriores.GroupBy(b => b.AsignaturaId)
            .ToDictionary(g => g.Key, g => g.Select(b => b.Id).Distinct().Count());
        return antes.All(g => despues.GetValueOrDefault(g.Key) >= g.Value);
    }

    /// <summary>Cada sustitución de una clase debe conservar su asignatura.</summary>
    public static bool SustitucionesRespetanAsignatura(IEnumerable<SustitucionBloque> sustituciones)
    {
        ArgumentNullException.ThrowIfNull(sustituciones);
        return sustituciones.All(s => s.Anterior.AsignaturaId == s.Nuevo.AsignaturaId);
    }

    /// <summary>El orden de candidatos es independiente para cada asignatura.</summary>
    public static bool RespetaOrden(
        IEnumerable<BloqueContenido> candidatosOrdenados, IEnumerable<BloqueContenido> imparticionesCronologicas)
    {
        ArgumentNullException.ThrowIfNull(candidatosOrdenados);
        ArgumentNullException.ThrowIfNull(imparticionesCronologicas);
        var orden = new Dictionary<Guid, (Guid Asignatura, int Posicion)>();
        var siguiente = new Dictionary<Guid, int>();
        foreach (BloqueContenido bloque in candidatosOrdenados)
        {
            int posicion = siguiente.GetValueOrDefault(bloque.AsignaturaId);
            if (!orden.TryAdd(bloque.Id, (bloque.AsignaturaId, posicion))) return false;
            siguiente[bloque.AsignaturaId] = posicion + 1;
        }
        var ultima = new Dictionary<Guid, int>();
        foreach (BloqueContenido bloque in imparticionesCronologicas)
        {
            if (!orden.TryGetValue(bloque.Id, out var valor) || valor.Asignatura != bloque.AsignaturaId ||
                valor.Posicion < ultima.GetValueOrDefault(valor.Asignatura, -1)) return false;
            ultima[valor.Asignatura] = valor.Posicion;
        }
        return true;
    }
}

public sealed record EspacioSemestral(
    Guid AsignaturaId, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin, Guid AulaId);

public sealed record SustitucionBloque(BloqueContenido Anterior, BloqueContenido Nuevo);

public sealed record ImparticionPreferencia(
    Guid BloqueId, Guid AsignaturaId, DateOnly Fecha, TimeOnly HoraInicio,
    TimeOnly HoraFin, Guid AulaId, TipoActividad TipoActividad);

/// <summary>Más bloques usados tiene prioridad sobre menos cambios de tipo.</summary>
public sealed record PreferenciaGeneracion(int BloquesDistintos, int CambiosDeTipo) : IComparable<PreferenciaGeneracion>
{
    public int CompareTo(PreferenciaGeneracion? otra)
    {
        if (otra is null) return 1;
        int bloques = BloquesDistintos.CompareTo(otra.BloquesDistintos);
        return bloques != 0 ? bloques : otra.CambiosDeTipo.CompareTo(CambiosDeTipo);
    }
}
