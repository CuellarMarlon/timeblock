using Timeblock.Domain.Bloques;

namespace Timeblock.Domain.Horarios;

/// <summary>Una impartición completa con los datos de su bloque.</summary>
public sealed record ClaseProgramada(
    BloqueContenido Bloque, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin, Guid AulaId);

/// <summary>Incumplimiento de una regla; <see cref="Campo"/> usa los nombres del contrato de la API.</summary>
public sealed record ErrorProgramacion(string Campo, string Mensaje);

/// <summary>
/// Comprueba una programación completa con independencia del algoritmo que la
/// produjo (reglas §2.2 a §2.5 de M6). Se usa para verificar lo generado y para
/// validar las correcciones del creador.
/// </summary>
public static class ValidadorProgramacion
{
    /// <summary>
    /// Reglas que no dependen de la selección original de candidatos: período,
    /// cantidad, proporciones, complejidad, plantilla semanal, clave
    /// horario-bloque-fecha, solapamientos y orden estricto por asignatura.
    /// </summary>
    public static IReadOnlyList<ErrorProgramacion> Validar(
        ParametrosGeneracion parametros, PeriodoAcademico periodo, IReadOnlyCollection<ClaseProgramada> clases)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(clases);
        var errores = new List<ErrorProgramacion>();

        foreach (ClaseProgramada clase in clases)
        {
            if (!periodo.Contiene(clase.Fecha))
                errores.Add(new("fecha", $"La fecha {clase.Fecha:yyyy-MM-dd} está fuera del período académico."));
            if (clase.HoraInicio >= clase.HoraFin)
                errores.Add(new("horaFin", "La hora de inicio debe ser anterior a la hora de fin."));
            if (clase.AulaId == Guid.Empty)
                errores.Add(new("aulaId", "El aula no es válida."));
        }
        if (errores.Count > 0) return errores;

        if (clases.Count != parametros.CantidadImparticiones)
        {
            errores.Add(new("cantidadImparticiones",
                $"Se esperaban {parametros.CantidadImparticiones} imparticiones y hay {clases.Count}."));
        }
        if (!ReglasGeneracion.CumpleCantidadYProporciones(parametros, clases.Select(c => c.Bloque)))
        {
            errores.Add(new("proporciones", "La cantidad por tipo de actividad no coincide con las proporciones solicitadas."));
        }
        if (clases.Count > 0 && !parametros.CumpleComplejidad(clases.Select(c => c.Bloque.NivelComplejidad)))
        {
            errores.Add(new("nivelComplejidad", "El promedio de complejidad no corresponde al nivel solicitado."));
        }

        if (clases.GroupBy(c => (c.Bloque.Id, c.Fecha)).Any(g => g.Count() > 1))
        {
            errores.Add(new("bloques", "Un bloque no puede repetirse en la misma fecha del horario."));
        }

        ClaseProgramada[] ordenadas = clases.OrderBy(c => c.Fecha).ThenBy(c => c.HoraInicio).ToArray();
        for (int i = 1; i < ordenadas.Length; i++)
        {
            if (ordenadas[i].Fecha == ordenadas[i - 1].Fecha && ordenadas[i].HoraInicio < ordenadas[i - 1].HoraFin)
            {
                errores.Add(new("franjas", "Hay imparticiones solapadas en el mismo horario."));
                break;
            }
        }

        if (!ReglasGeneracion.RespetaPlantilla(periodo, clases.Select(c =>
                new EspacioSemestral(c.Bloque.AsignaturaId, c.Fecha, c.HoraInicio, c.HoraFin, c.AulaId))))
        {
            errores.Add(new("franjas", "Cada espacio semanal debe conservar asignatura, día, hora y aula durante el semestre."));
        }

        foreach (IGrouping<Guid, ClaseProgramada> asignatura in ordenadas.GroupBy(c => c.Bloque.AsignaturaId))
        {
            var vistos = new HashSet<Guid>();
            Guid? actual = null;
            foreach (ClaseProgramada clase in asignatura)
            {
                if (clase.Bloque.Id == actual) continue;
                if (!vistos.Add(clase.Bloque.Id))
                {
                    errores.Add(new("orden", "Todas las imparticiones de un bloque deben ocurrir antes que las del siguiente bloque de su asignatura."));
                    return errores;
                }
                actual = clase.Bloque.Id;
            }
        }
        return errores;
    }

    /// <summary>
    /// Compara un horario corregido con el anterior (reglas §2.5): cada espacio
    /// semanal conserva su asignatura y aula, solo se sustituyen bloques por
    /// otros de la misma asignatura y no disminuye la cantidad de bloques
    /// distintos que usa cada asignatura.
    /// </summary>
    public static IReadOnlyList<ErrorProgramacion> ValidarCorreccion(
        IReadOnlyCollection<ClaseProgramada> anteriores, IReadOnlyCollection<ClaseProgramada> nuevas)
    {
        ArgumentNullException.ThrowIfNull(anteriores);
        ArgumentNullException.ThrowIfNull(nuevas);
        var errores = new List<ErrorProgramacion>();

        var espacios = anteriores
            .GroupBy(c => (c.Fecha.DayOfWeek, c.HoraInicio))
            .ToDictionary(g => g.Key, g => g.Select(c => (c.Bloque.AsignaturaId, c.HoraFin, c.AulaId)).Distinct().First());
        foreach (ClaseProgramada clase in nuevas)
        {
            if (!espacios.TryGetValue((clase.Fecha.DayOfWeek, clase.HoraInicio), out var espacio) ||
                espacio.AsignaturaId != clase.Bloque.AsignaturaId || espacio.HoraFin != clase.HoraFin || espacio.AulaId != clase.AulaId)
            {
                errores.Add(new("bloques",
                    "La corrección solo puede usar los espacios semanales del horario, con su asignatura, hora y aula."));
                break;
            }
        }

        if (!ReglasGeneracion.ConservaCoberturaAlEditar(anteriores.Select(c => c.Bloque), nuevas.Select(c => c.Bloque)))
        {
            errores.Add(new("bloques", "La corrección no puede reducir la cantidad de bloques distintos usados por una asignatura."));
        }
        return errores;
    }

    /// <summary>Verifica una generación contra la solicitud completa, incluida la selección de candidatos.</summary>
    public static IReadOnlyList<ErrorProgramacion> VerificarGeneracion(
        SolicitudGeneracion solicitud, IReadOnlyCollection<ClaseGenerada> clases)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        ArgumentNullException.ThrowIfNull(clases);
        var candidatos = solicitud.CandidatosOrdenados.ToDictionary(b => b.Id);
        if (clases.Any(c => !candidatos.ContainsKey(c.BloqueId)))
            return [new("bloqueIds", "La programación usa un bloque que no es candidato.")];

        ClaseProgramada[] programadas = clases.Select(c =>
            new ClaseProgramada(candidatos[c.BloqueId], c.Fecha, c.HoraInicio, c.HoraFin, c.AulaId)).ToArray();
        var errores = new List<ErrorProgramacion>(Validar(solicitud.Parametros, solicitud.Periodo, programadas));

        ClaseProgramada[] cronologicas = programadas.OrderBy(c => c.Fecha).ThenBy(c => c.HoraInicio).ToArray();
        if (!ReglasGeneracion.CumpleCobertura(solicitud.CandidatosOrdenados, programadas.Select(c => c.Bloque), solicitud.Parametros.Cobertura))
            errores.Add(new("coberturaMinima", "La cobertura mínima por asignatura no se alcanza."));
        if (!ReglasGeneracion.RespetaOrden(solicitud.CandidatosOrdenados, cronologicas.Select(c => c.Bloque)))
            errores.Add(new("orden", "No se respeta el orden de los candidatos dentro de cada asignatura."));

        foreach (ClaseProgramada clase in programadas)
        {
            if (!solicitud.Franjas.Any(f => f.Dia == clase.Fecha.DayOfWeek && f.HoraInicio == clase.HoraInicio && f.HoraFin == clase.HoraFin))
                errores.Add(new("franjas", "Una impartición no corresponde a ninguna de las franjas indicadas."));
            if (!solicitud.Aulas.Contains(clase.AulaId) ||
                solicitud.Ocupaciones.Any(o => o.AulaId == clase.AulaId && o.Fecha == clase.Fecha &&
                                               o.HoraInicio < clase.HoraFin && clase.HoraInicio < o.HoraFin))
                errores.Add(new("franjas", "Una impartición usa un aula que no existe o está ocupada."));
        }
        return errores.DistinctBy(e => (e.Campo, e.Mensaje)).ToList();
    }
}
