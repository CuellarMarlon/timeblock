using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Horarios;

/// <summary>
/// Generación, corrección y consulta de horarios. Desde M6 los horarios solo se
/// crean con el generador automático; la creación manual de M4 se retiró.
/// </summary>
public sealed class HorariosService(
    IHorarioRepository horarios, TimeProvider reloj, LimitesBusqueda? limites = null)
    : ICasoDeUso
{
    private const int MaximoFranjas = 30;
    private const int MaximoBloques = 200;
    private const int MaximoImparticiones = 1000;
    private const int MaximoDias = 366;

    private readonly LimitesBusqueda _limites = limites ?? LimitesBusqueda.Predeterminados;

    /// <summary>Genera un horario nuevo en estado <c>GENERADO</c>. Nada se guarda si no hay solución.</summary>
    public async Task<HorarioDetalle> GenerarAsync(GenerarHorarioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        DatosGeneracionCommand datos = command.Datos ?? throw new InvalidRequestException("El cuerpo de la solicitud es obligatorio.");

        HorarioDetalle generado = await PrepararGeneracionAsync(command.ProgramaId, datos, revisionOrigenId: null, ct);
        await horarios.AgregarAsync(generado.Horario, ct);
        return generado;
    }

    /// <summary>
    /// Valida los datos y los permisos del coordinador, busca la programación y arma el
    /// horario <c>GENERADO</c> <b>sin guardarlo</b>. Lo usan la generación normal y la
    /// del sustituto de una revisión (<paramref name="revisionOrigenId"/>), que lo
    /// guarda junto con el cambio de estado del original.
    /// </summary>
    public async Task<HorarioDetalle> PrepararGeneracionAsync(
        Guid programaId, DatosGeneracionCommand datos, Guid? revisionOrigenId, CancellationToken ct,
        Guid? excluirHorarioId = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ValidarId(programaId, "programaId");
        ValidarDatos(datos);

        if (!await horarios.ExisteProgramaAsync(programaId, ct))
            throw new ResourceNotFoundException($"No existe el programa '{programaId}'.");
        if (!await horarios.ExisteCoordinadorAsync(datos.CoordinadorId, ct))
            throw new ResourceNotFoundException($"No existe el coordinador '{datos.CoordinadorId}'.");

        DateTimeOffset ahora = reloj.GetUtcNow();
        AutorizacionCoordinador autorizacion = await ResolverAutorizacionAsync(
            datos.CoordinadorId, programaId, DateOnly.FromDateTime(ahora.UtcDateTime), ct);

        Dictionary<Guid, BloqueContenido> bloques = await ObtenerBloquesPorIdAsync(datos.BloqueIds.ToArray(), ct);
        List<BloqueContenido> candidatos = ComprobarCandidatos(datos.BloqueIds, bloques, programaId);

        Resultado resultado = await BuscarAsync(datos, candidatos, excluirHorarioId, ct);

        Horario horario = Horario.CrearGenerado(
            Guid.NewGuid(), ahora, resultado.Periodo, programaId, datos.CoordinadorId, autorizacion,
            resultado.Parametros, revisionOrigenId);
        foreach (ClaseGenerada clase in resultado.Clases)
        {
            horario.AgregarBloque(bloques[clase.BloqueId], clase.Fecha,
                new ProgramacionImparticion(clase.HoraInicio, clase.HoraFin, clase.AulaId));
        }

        return Detalle(horario, bloques, Cobertura(candidatos, resultado.Parametros, resultado.Clases), resultado.Optimo);
    }

    /// <summary>
    /// Vuelve a generar la programación del mismo horario con nuevos criterios y
    /// candidatos. Si no hay solución o algo falla, el horario conserva su última
    /// programación y criterios válidos.
    /// </summary>
    public async Task<HorarioDetalle> RegenerarAsync(RegenerarHorarioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        ValidarId(command.HorarioId, "horarioId");
        DatosGeneracionCommand datos = command.Datos ?? throw new InvalidRequestException("El cuerpo de la solicitud es obligatorio.");
        ValidarDatos(datos);

        Horario horario = await horarios.ObtenerAsync(command.HorarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{command.HorarioId}'.");
        if (!await horarios.ExisteCoordinadorAsync(datos.CoordinadorId, ct))
            throw new ResourceNotFoundException($"No existe el coordinador '{datos.CoordinadorId}'.");

        await ComprobarCreadorAutorizadoAsync(horario, datos.CoordinadorId, ct);
        ComprobarGenerado(horario);

        Dictionary<Guid, BloqueContenido> bloques = await ObtenerBloquesPorIdAsync(datos.BloqueIds.ToArray(), ct);
        List<BloqueContenido> candidatos = ComprobarCandidatos(datos.BloqueIds, bloques, horario.ProgramaId);

        Resultado resultado = await BuscarAsync(datos, candidatos, horario.Id, ct);

        await horarios.ReemplazarProgramacionAsync(
            horario, resultado.Periodo, resultado.Parametros,
            resultado.Clases.Select(c => new ClaseProgramada(bloques[c.BloqueId], c.Fecha, c.HoraInicio, c.HoraFin, c.AulaId)).ToList(),
            ct);

        Horario actualizado = await horarios.ObtenerAsync(horario.Id, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{command.HorarioId}'.");
        return Detalle(actualizado, bloques, Cobertura(candidatos, resultado.Parametros, resultado.Clases), resultado.Optimo);
    }

    /// <summary>
    /// Corrige la programación de un horario <c>GENERADO</c> sin cambiar sus
    /// criterios: se valida el resultado completo (reglas §2.5) y, ante cualquier
    /// error, se conserva la programación anterior.
    /// </summary>
    public async Task<HorarioDetalle> CorregirAsync(CorregirProgramacionCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        ValidarId(command.HorarioId, "horarioId");
        ValidarId(command.CoordinadorId, "coordinadorId");
        IReadOnlyList<ImparticionCommand> nuevas = command.Imparticiones ?? [];
        if (nuevas.Count == 0) throw new InvalidRequestException("imparticiones debe contener al menos un elemento.");
        if (nuevas.Count > MaximoImparticiones) throw new InvalidRequestException($"imparticiones no puede superar {MaximoImparticiones} elementos.");
        if (nuevas.Any(i => i.BloqueId == Guid.Empty || i.AulaId == Guid.Empty || i.HoraInicio >= i.HoraFin))
            throw new InvalidRequestException("imparticiones contiene identificadores no válidos o una hora de inicio no anterior a la de fin.");

        Horario horario = await horarios.ObtenerAsync(command.HorarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{command.HorarioId}'.");
        await ComprobarCreadorAutorizadoAsync(horario, command.CoordinadorId, ct);
        ComprobarGenerado(horario);
        ParametrosGeneracion parametros = ParametrosDe(horario)
            ?? throw new ProblemaGeneracionException(TipoProblemaGeneracion.EstadoInvalido,
                "El horario no tiene criterios de generación y no puede corregirse.");

        Guid[] ids = nuevas.Select(i => i.BloqueId).Concat(horario.Bloques.Select(b => b.BloqueId)).Distinct().ToArray();
        Dictionary<Guid, BloqueContenido> bloques = await ObtenerBloquesPorIdAsync(ids, ct);

        Guid[] aulas = nuevas.Select(i => i.AulaId).Distinct().ToArray();
        IReadOnlySet<Guid> existentes = await horarios.ObtenerAulasExistentesAsync(aulas, ct);
        foreach (Guid aula in aulas)
            if (!existentes.Contains(aula)) throw new ResourceNotFoundException($"No existe el aula '{aula}'.");

        var errores = new Dictionary<string, string[]>();
        for (int i = 0; i < nuevas.Count; i++)
        {
            BloqueContenido bloque = bloques[nuevas[i].BloqueId];
            if (!bloque.Activo || !bloque.PuedeUsarseEn(horario.ProgramaId))
                errores[$"imparticiones[{i}].bloqueId"] = ["El bloque está inactivo o no está asociado al programa del horario."];
        }
        if (errores.Count > 0)
            throw new ProblemaGeneracionException(TipoProblemaGeneracion.BloqueNoAsociado, "Algún bloque no puede usarse en el horario.", errores);

        PeriodoAcademico periodo = PeriodoAcademico.Parse(horario.PeriodoAcademico);
        List<ClaseProgramada> clases = nuevas
            .Select(i => new ClaseProgramada(bloques[i.BloqueId], i.Fecha, i.HoraInicio, i.HoraFin, i.AulaId)).ToList();
        List<ClaseProgramada> anteriores = horario.Bloques
            .Select(b => new ClaseProgramada(bloques[b.BloqueId], b.Fecha, b.HoraInicio!.Value, b.HoraFin!.Value, b.AulaId!.Value)).ToList();

        var problemas = new List<ErrorProgramacion>(ValidadorProgramacion.Validar(parametros, periodo, clases));
        if (problemas.Count == 0) problemas.AddRange(ValidadorProgramacion.ValidarCorreccion(anteriores, clases));
        if (problemas.Count == 0)
        {
            IReadOnlyList<ImparticionOcupada> ocupadas =
                await horarios.ObtenerImparticionesOcupadasAsync(periodo.Inicio, periodo.Fin, horario.Id, ct);
            if (clases.Any(c => ocupadas.Any(o => o.AulaId == c.AulaId && o.Fecha == c.Fecha &&
                                                  o.HoraInicio < c.HoraFin && c.HoraInicio < o.HoraFin)))
                problemas.Add(new("aulaId", "Un aula está ocupada por otro horario en ese intervalo."));
        }
        if (problemas.Count > 0)
        {
            throw new ProblemaGeneracionException(
                TipoProblemaGeneracion.CorreccionInvalida,
                "La programación corregida no cumple las reglas del horario; se conserva la anterior.",
                problemas.GroupBy(p => p.Campo).ToDictionary(g => g.Key, g => g.Select(p => p.Mensaje).Distinct().ToArray()));
        }

        await horarios.ReemplazarProgramacionAsync(horario, periodo, parametros, clases, ct);
        Horario actualizado = await horarios.ObtenerAsync(horario.Id, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{command.HorarioId}'.");
        return Detalle(actualizado, bloques);
    }

    // ----------------------------------------------------------------------
    // Generación
    // ----------------------------------------------------------------------

    private sealed record Resultado(
        PeriodoAcademico Periodo, ParametrosGeneracion Parametros, IReadOnlyList<ClaseGenerada> Clases, bool Optimo);

    private async Task<Resultado> BuscarAsync(
        DatosGeneracionCommand datos, List<BloqueContenido> candidatos, Guid? excluirHorarioId, CancellationToken ct)
    {
        var periodo = new PeriodoAcademico(datos.FechaInicio, datos.FechaFin);
        var parametros = new ParametrosGeneracion(
            datos.CantidadImparticiones,
            datos.ProporcionTeoria / 100m, datos.ProporcionPractica / 100m, datos.ProporcionLaboratorio / 100m,
            datos.CoberturaMinima / 100m, datos.NivelComplejidad);

        IReadOnlyList<Guid> aulas = await horarios.ObtenerAulasAsync(ct);
        IReadOnlyList<ImparticionOcupada> ocupadas =
            await horarios.ObtenerImparticionesOcupadasAsync(periodo.Inicio, periodo.Fin, excluirHorarioId, ct);
        var solicitud = new SolicitudGeneracion(
            periodo,
            datos.Franjas.Select(f => new FranjaSemanal(f.Dia, f.HoraInicio, f.HoraFin)).ToList(),
            candidatos, parametros, aulas, ocupadas, _limites);

        ResultadoGeneracion resultado = GeneradorSemestral.Generar(solicitud);
        switch (resultado)
        {
            case ResultadoGeneracion.Generado generado:
                IReadOnlyList<ErrorProgramacion> fallos = ValidadorProgramacion.VerificarGeneracion(solicitud, generado.Clases);
                if (fallos.Count > 0)
                    throw new InvalidOperationException("El generador produjo una programación inválida: " +
                        string.Join("; ", fallos.Select(f => $"{f.Campo}: {f.Mensaje}")));
                return new Resultado(periodo, parametros, generado.Clases, generado.OptimizacionCompleta);
            case ResultadoGeneracion.SinSolucion sin:
                throw new ProblemaGeneracionException(TipoProblemaGeneracion.SinSolucion, sin.Motivo,
                    sin.Campos.ToDictionary(c => c, _ => new[] { sin.Motivo }));
            case ResultadoGeneracion.Interrumpida interrumpida:
                throw new ProblemaGeneracionException(TipoProblemaGeneracion.BusquedaInterrumpida, interrumpida.Motivo);
            default:
                throw new InvalidOperationException("Resultado de generación desconocido.");
        }
    }

    private static List<BloqueContenido> ComprobarCandidatos(
        IReadOnlyList<Guid> ids, Dictionary<Guid, BloqueContenido> bloques, Guid programaId)
    {
        var errores = new Dictionary<string, string[]>();
        for (int i = 0; i < ids.Count; i++)
        {
            BloqueContenido bloque = bloques[ids[i]];
            if (!bloque.Activo || !bloque.PuedeUsarseEn(programaId))
                errores[$"bloqueIds[{i}]"] = ["El bloque está inactivo o no está asociado al programa."];
        }
        if (errores.Count > 0)
            throw new ProblemaGeneracionException(TipoProblemaGeneracion.BloqueNoAsociado,
                "Algún bloque seleccionado no se puede usar en el programa.", errores);
        return ids.Select(id => bloques[id]).ToList();
    }

    private static List<CoberturaAsignatura> Cobertura(
        IReadOnlyList<BloqueContenido> candidatos, ParametrosGeneracion parametros, IReadOnlyList<ClaseGenerada> clases)
    {
        HashSet<Guid> usados = clases.Select(c => c.BloqueId).ToHashSet();
        return candidatos.GroupBy(b => b.AsignaturaId)
            .Select(g => new CoberturaAsignatura(
                g.Key, g.Count(), parametros.CoberturaMinima(g.Count()), g.Count(b => usados.Contains(b.Id))))
            .ToList();
    }

    private async Task ComprobarCreadorAutorizadoAsync(Horario horario, Guid coordinadorId, CancellationToken ct)
    {
        if (horario.CoordinadorId != coordinadorId)
            throw new DomainException("Solo el coordinador que creó el horario puede modificarlo.", TipoErrorDominio.AutorizacionNegocio);
        await ResolverAutorizacionAsync(
            horario.CoordinadorId, horario.ProgramaId, DateOnly.FromDateTime(reloj.GetUtcNow().UtcDateTime), ct);
    }

    private static void ComprobarGenerado(Horario horario)
    {
        if (horario.Estado != EstadoHorario.Generado)
            throw new ProblemaGeneracionException(TipoProblemaGeneracion.EstadoInvalido,
                "Solo se puede modificar un horario en estado GENERADO.");
    }

    private static ParametrosGeneracion? ParametrosDe(Horario h) =>
        h.CantidadImparticionesSolicitada is { } cantidad && h.ProporcionTeoria is { } teoria &&
        h.ProporcionPractica is { } practica && h.ProporcionLaboratorio is { } laboratorio &&
        h.CoberturaSolicitada is { } cobertura && h.ComplejidadSolicitada is { } nivel
            ? new ParametrosGeneracion(cantidad, teoria, practica, laboratorio, cobertura, nivel)
            : null;

    /// <summary>Formato y rangos del cuerpo (400), con los nombres de campo del contrato.</summary>
    private static void ValidarDatos(DatosGeneracionCommand d)
    {
        var errores = new Dictionary<string, string[]>();
        void Error(string campo, string mensaje) => errores[campo] = [mensaje];

        if (d.CoordinadorId == Guid.Empty) Error("coordinadorId", "coordinadorId no es válido.");
        if (d.FechaFin < d.FechaInicio) Error("fechaFin", "La fecha de fin no puede ser anterior a la de inicio.");
        else if (d.FechaFin.DayNumber - d.FechaInicio.DayNumber > MaximoDias)
            Error("fechaFin", $"El período no puede superar {MaximoDias} días.");

        IReadOnlyList<FranjaCommand> franjas = d.Franjas ?? [];
        if (franjas.Count is 0 or > MaximoFranjas) Error("franjas", $"franjas debe tener entre 1 y {MaximoFranjas} elementos.");
        for (int i = 0; i < franjas.Count; i++)
        {
            FranjaCommand f = franjas[i];
            if (f.Dia is DayOfWeek.Sunday || !Enum.IsDefined(f.Dia)) Error($"franjas[{i}].diaSemana", "El día debe ser de lunes a sábado.");
            if (f.HoraInicio >= f.HoraFin) Error($"franjas[{i}].horaFin", "La hora de fin debe ser posterior a la de inicio.");
            else if (franjas.Take(i).Any(o => o.Dia == f.Dia && o.HoraInicio < f.HoraFin && f.HoraInicio < o.HoraFin))
                Error($"franjas[{i}].horaInicio", "Se solapa con otra franja del mismo día.");
        }

        IReadOnlyList<Guid> ids = d.BloqueIds ?? [];
        if (ids.Count is 0 or > MaximoBloques) Error("bloqueIds", $"bloqueIds debe tener entre 1 y {MaximoBloques} elementos.");
        var vistos = new HashSet<Guid>();
        for (int i = 0; i < ids.Count; i++)
        {
            if (ids[i] == Guid.Empty) Error($"bloqueIds[{i}]", "El identificador del bloque no es válido.");
            else if (!vistos.Add(ids[i])) Error($"bloqueIds[{i}]", "El bloque está repetido.");
        }

        if (d.CantidadImparticiones is < 1 or > MaximoImparticiones)
            Error("cantidadImparticiones", $"La cantidad debe estar entre 1 y {MaximoImparticiones}.");
        if (d.ProporcionTeoria is < 0 or > 100) Error("proporciones.teoria", "La proporción debe estar entre 0 y 100.");
        if (d.ProporcionPractica is < 0 or > 100) Error("proporciones.practica", "La proporción debe estar entre 0 y 100.");
        if (d.ProporcionLaboratorio is < 0 or > 100) Error("proporciones.laboratorio", "La proporción debe estar entre 0 y 100.");
        if (!errores.Keys.Any(k => k.StartsWith("proporciones", StringComparison.Ordinal)) &&
            d.ProporcionTeoria + d.ProporcionPractica + d.ProporcionLaboratorio != 100)
            Error("proporciones", "Las proporciones deben sumar 100.");
        if (d.CoberturaMinima is < 0 or > 100) Error("coberturaMinima", "La cobertura debe estar entre 0 y 100.");
        if (!Enum.IsDefined(d.NivelComplejidad)) Error("nivelComplejidad", "El nivel de complejidad no es válido.");

        if (errores.Count > 0) throw new ValidacionCamposException(errores);
    }

    public async Task<HorarioDetalle> ObtenerAsync(Guid horarioId, CancellationToken ct)
    {
        ValidarId(horarioId, "horarioId");

        Horario horario = await horarios.ObtenerAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{horarioId}'.");

        return (await DetallarAsync([horario], ct))[0];
    }

    public async Task<PagedResult<HorarioDetalle>> ListarAsync(
        HorarioFilter filter,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);

        PageRequest pagina = PageRequest.Create(page, pageSize);
        if (filter.Estado is { } estado && !Enum.IsDefined(estado))
        {
            throw new InvalidRequestException("estado no es válido.");
        }

        HorarioFilter normalizado = filter with
        {
            PeriodoAcademico = string.IsNullOrWhiteSpace(filter.PeriodoAcademico)
                ? null
                : filter.PeriodoAcademico.Trim(),
        };

        PagedResult<Horario> resultado = await horarios.ListarAsync(normalizado, pagina, ct);
        IReadOnlyList<HorarioDetalle> detalles = await DetallarAsync(resultado.Items, ct);

        return new PagedResult<HorarioDetalle>(
            detalles,
            resultado.Page,
            resultado.PageSize,
            resultado.TotalItems);
    }

    /// <summary>
    /// Busca la autorización del coordinador que está vigente hoy y permite
    /// generar; si hay varias, la de inicio más reciente. La vigencia la decide
    /// el dominio.
    /// </summary>
    private async Task<AutorizacionCoordinador> ResolverAutorizacionAsync(
        Guid coordinadorId,
        Guid programaId,
        DateOnly hoy,
        CancellationToken ct)
    {
        IReadOnlyList<AutorizacionCoordinador> autorizaciones =
            await horarios.ObtenerAutorizacionesAsync(coordinadorId, programaId, ct);

        return autorizaciones
                .Where(autorizacion => autorizacion.PermiteGenerarEn(hoy))
                .OrderByDescending(autorizacion => autorizacion.FechaInicio)
                .FirstOrDefault()
            ?? throw new DomainException(
                "El coordinador no tiene una autorización vigente con permiso para generar horarios en el programa.",
                TipoErrorDominio.AutorizacionNegocio);
    }

    private async Task<Dictionary<Guid, BloqueContenido>> ObtenerBloquesPorIdAsync(
        Guid[] bloquesIds,
        CancellationToken ct)
    {
        IReadOnlyList<BloqueContenido> bloques = await horarios.ObtenerBloquesAsync(bloquesIds, ct);
        Dictionary<Guid, BloqueContenido> porId = bloques.ToDictionary(bloque => bloque.Id);

        foreach (Guid bloqueId in bloquesIds)
        {
            if (!porId.ContainsKey(bloqueId))
            {
                throw new ResourceNotFoundException($"No existe el bloque '{bloqueId}'.");
            }
        }

        return porId;
    }

    /// <summary>Completa varios horarios con una sola consulta de bloques.</summary>
    private async Task<IReadOnlyList<HorarioDetalle>> DetallarAsync(
        IReadOnlyCollection<Horario> lista,
        CancellationToken ct)
    {
        Guid[] bloquesIds = lista
            .SelectMany(horario => horario.Bloques)
            .Select(asociacion => asociacion.BloqueId)
            .Distinct()
            .ToArray();

        Dictionary<Guid, BloqueContenido> bloques = bloquesIds.Length == 0
            ? []
            : await ObtenerBloquesPorIdAsync(bloquesIds, ct);

        return lista.Select(horario => Detalle(horario, bloques)).ToList();
    }

    private static HorarioDetalle Detalle(
        Horario horario,
        IReadOnlyDictionary<Guid, BloqueContenido> bloques,
        IReadOnlyList<CoberturaAsignatura>? cobertura = null,
        bool? optimizacionCompleta = null) =>
        new(
            horario,
            horario.Bloques
                .Select(asociacion =>
                    new BloqueEnHorarioDetalle(asociacion, bloques[asociacion.BloqueId]))
                .OrderBy(detalle => detalle.Asociacion.Fecha)
                .ThenBy(detalle => detalle.Asociacion.HoraInicio)
                .ThenBy(detalle => detalle.Bloque.DescripcionNormalizada, StringComparer.Ordinal)
                .ThenBy(detalle => detalle.Bloque.Id)
                .ToList(),
            cobertura,
            optimizacionCompleta);

    private static void ValidarId(Guid id, string nombre)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidRequestException($"{nombre} no es válido.");
        }
    }
}
