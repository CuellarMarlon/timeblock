using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Infrastructure.Persistence;

/// <summary>
/// Consultas de solo lectura de M6-23. El alcance se aplica siempre en la
/// consulta base de horarios, antes de unir bloques, agrupar, ordenar o paginar.
/// </summary>
public sealed class ReportesRepository(TimeblockDbContext db) : IReportesRepository
{
    /// <summary>RF36: estado terminal acordado para los horarios finales.</summary>
    private const EstadoHorario EstadoFinal = EstadoHorario.Aprobado;

    public async Task<IReadOnlySet<Guid>> ObtenerProgramasExistentesAsync(
        IReadOnlyCollection<Guid> programasIds, CancellationToken ct)
    {
        Guid[] ids = programasIds.Distinct().ToArray();
        return (await db.Programas.AsNoTracking()
                .Where(programa => ids.Contains(programa.Id))
                .Select(programa => programa.Id)
                .ToListAsync(ct))
            .ToHashSet();
    }

    public Task<bool> ExisteAsignaturaAsync(Guid asignaturaId, CancellationToken ct) =>
        db.Asignaturas.AsNoTracking().AnyAsync(asignatura => asignatura.Id == asignaturaId, ct);

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct) =>
        db.Coordinadores.AsNoTracking().AnyAsync(coordinador => coordinador.IdCoordinador == coordinadorId, ct);

    public async Task<PagedResult<HorarioGeneradoReporte>> ListarHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro, PageRequest pagina, CancellationToken ct)
    {
        IQueryable<FilaHorarioGenerado> consulta =
            from horario in HorariosGeneradosBase(filtro)
            join programa in db.Programas.AsNoTracking() on horario.ProgramaId equals programa.Id
            join creador in db.Personas.AsNoTracking() on horario.CoordinadorId equals creador.IdPersona
            select new FilaHorarioGenerado
            {
                Id = horario.Id,
                ProgramaId = horario.ProgramaId,
                ProgramaNombre = programa.Nombre,
                CreadorId = creador.IdPersona,
                CreadorNombre = creador.NombrePersona,
                FechaCreacion = horario.FechaCreacion,
                PeriodoAcademico = horario.PeriodoAcademico,
                Estado = horario.Estado,
                CantidadImparticiones = horario.CantidadImparticionesSolicitada ?? 0,
                Complejidad = horario.ComplejidadSolicitada ?? NivelComplejidad.Bajo,
                ProporcionTeoria = horario.ProporcionTeoria ?? 0m,
                ProporcionPractica = horario.ProporcionPractica ?? 0m,
                ProporcionLaboratorio = horario.ProporcionLaboratorio ?? 0m,
                Cobertura = horario.CoberturaSolicitada ?? 0m
            };

        // El orden elegido se aplica a todo el conjunto filtrado y con alcance,
        // antes de contar y paginar (RF44).
        PagedResult<HorarioGeneradoReporte> resultado = await OrdenarHorariosGenerados(consulta, filtro.Orden)
            .Select(fila => new HorarioGeneradoReporte(
                fila.Id,
                fila.ProgramaId,
                fila.ProgramaNombre,
                fila.CreadorId,
                fila.CreadorNombre,
                fila.FechaCreacion,
                fila.PeriodoAcademico,
                fila.Estado,
                fila.CantidadImparticiones,
                fila.Complejidad,
                fila.ProporcionTeoria,
                fila.ProporcionPractica,
                fila.ProporcionLaboratorio,
                fila.Cobertura))
            .ToPagedResultAsync(pagina, ct);

        return resultado;
    }

    public async Task<ResumenHorariosGenerados> ObtenerResumenHorariosGeneradosAsync(
        ReporteHorariosGeneradosFilter filtro, CancellationToken ct)
    {
        IQueryable<Horario> horarios = HorariosGeneradosBase(filtro);

        var porEstado = await horarios
            .GroupBy(horario => horario.Estado)
            .Select(grupo => new { Estado = grupo.Key, Cantidad = grupo.Count() })
            .ToListAsync(ct);
        var porNivel = await horarios
            .GroupBy(horario => horario.ComplejidadSolicitada)
            .Select(grupo => new { Nivel = grupo.Key, Cantidad = grupo.Count() })
            .ToListAsync(ct);

        return new ResumenHorariosGenerados(
            porEstado.ToDictionary(fila => fila.Estado, fila => fila.Cantidad),
            porNivel.Where(fila => fila.Nivel != null)
                .ToDictionary(fila => fila.Nivel!.Value, fila => fila.Cantidad));
    }

    /// <summary>
    /// Horarios de RF35 con el alcance ya aplicado: solo los generados con el
    /// generador semestral (los manuales de M4 no tienen parámetros y quedan fuera).
    /// Lo usan el listado y los conteos de los gráficos, para que coincidan.
    /// </summary>
    private IQueryable<Horario> HorariosGeneradosBase(ReporteHorariosGeneradosFilter filtro)
    {
        IQueryable<Horario> horarios = HorariosVisibles(filtro.Alcance)
            .Where(horario => horario.ProgramaId == filtro.ProgramaId)
            .Where(horario => horario.CantidadImparticionesSolicitada != null
                && horario.ComplejidadSolicitada != null
                && horario.ProporcionTeoria != null
                && horario.ProporcionPractica != null
                && horario.ProporcionLaboratorio != null
                && horario.CoberturaSolicitada != null);

        if (filtro.PeriodoAcademico is { } periodo)
            horarios = horarios.Where(horario => horario.PeriodoAcademico == periodo);
        if (filtro.Estado is { } estado)
            horarios = horarios.Where(horario => horario.Estado == estado);

        return horarios;
    }

    public async Task<IReadOnlyList<BloqueMasImpartidoReporte>> ListarBloquesMasImpartidosAsync(
        ReporteBloquesMasImpartidosFilter filtro, CancellationToken ct)
    {
        IQueryable<Horario> horarios = HorariosVisibles(filtro.Alcance)
            .Where(horario => horario.ProgramaId == filtro.ProgramaId && horario.Estado == EstadoFinal);
        if (filtro.PeriodoAcademico is { } periodo)
            horarios = horarios.Where(horario => horario.PeriodoAcademico == periodo);

        NivelComplejidad? complejidad = filtro.Complejidad;
        Guid? asignaturaId = filtro.AsignaturaId;

        var filas = await (from imparticion in db.BloquesEnHorario.AsNoTracking()
                           join horario in horarios on imparticion.HorarioId equals horario.Id
                           join bloque in db.Bloques.AsNoTracking() on imparticion.BloqueId equals bloque.Id
                           join asignatura in db.Asignaturas.AsNoTracking() on bloque.AsignaturaId equals asignatura.Id
                           where (complejidad == null || bloque.NivelComplejidad == complejidad)
                               && (asignaturaId == null || bloque.AsignaturaId == asignaturaId)
                           group imparticion by new
                           {
                               bloque.Id,
                               bloque.Descripcion,
                               bloque.AsignaturaId,
                               AsignaturaNombre = asignatura.Nombre,
                               bloque.TipoActividad,
                               bloque.NivelComplejidad
                           }
                           into grupo
                           orderby grupo.Count() descending, grupo.Key.Descripcion, grupo.Key.Id
                           select new BloqueMasImpartidoReporte(
                               grupo.Key.Id,
                               grupo.Key.Descripcion,
                               grupo.Key.AsignaturaId,
                               grupo.Key.AsignaturaNombre,
                               grupo.Key.TipoActividad,
                               grupo.Key.NivelComplejidad,
                               grupo.Count()))
                          .Take(filtro.Limite)
                          .ToListAsync(ct);

        return filas;
    }

    public async Task<PagedResult<HorarioValidadoReporte>> ListarHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro, PageRequest pagina, CancellationToken ct)
    {
        IQueryable<FilaHorarioValidado> consulta =
            from validacion in ValidacionesBase(filtro)
            join programa in db.Programas.AsNoTracking()
                on validacion.ProgramaId equals programa.Id
            select new FilaHorarioValidado
            {
                HorarioId = validacion.HorarioId,
                ProgramaId = validacion.ProgramaId,
                ProgramaNombre = programa.Nombre,
                FechaValidacion = validacion.FechaValidacion,
                Observaciones = validacion.Observaciones
            };

        PagedResult<HorarioValidadoReporte> resultado = await OrdenarHorariosValidados(consulta, filtro.Orden)
            .Select(fila => new HorarioValidadoReporte(
                fila.HorarioId, fila.ProgramaId, fila.ProgramaNombre, fila.FechaValidacion, fila.Observaciones))
            .ToPagedResultAsync(pagina, ct);

        return resultado;
    }

    public async Task<ResumenHorariosValidados> ObtenerResumenHorariosValidadosAsync(
        ReporteHorariosValidadosFilter filtro, CancellationToken ct)
    {
        IQueryable<ValidacionHorario> validaciones = ValidacionesBase(filtro);

        // Solo se traen las marcas de tiempo (no las filas) y se agrupan por mes UTC
        // en memoria: evita depender de cómo traduce el proveedor las partes de
        // una fecha con zona horaria.
        List<DateTimeOffset> fechas = await validaciones
            .Select(validacion => validacion.FechaValidacion)
            .ToListAsync(ct);
        List<MesValidaciones> porMes = fechas
            .GroupBy(fecha => (fecha.UtcDateTime.Year, fecha.UtcDateTime.Month))
            .Select(grupo => new MesValidaciones(grupo.Key.Year, grupo.Key.Month, grupo.Count()))
            .OrderBy(mes => mes.Anio)
            .ThenBy(mes => mes.Mes)
            .ToList();

        List<ProgramaValidaciones> porPrograma = await (
                from validacion in validaciones
                join programa in db.Programas.AsNoTracking()
                    on validacion.ProgramaId equals programa.Id
                group validacion by new { programa.Id, programa.Nombre }
                into grupo
                orderby grupo.Key.Nombre, grupo.Key.Id
                select new ProgramaValidaciones(grupo.Key.Id, grupo.Key.Nombre, grupo.Count()))
            .ToListAsync(ct);

        return new ResumenHorariosValidados(porMes, porPrograma);
    }

    /// <summary>
    /// Validaciones de RF37 con el alcance y los filtros aplicados. Lo usan el
    /// listado y los conteos de los gráficos, para que coincidan.
    /// </summary>
    private IQueryable<ValidacionHorario> ValidacionesBase(ReporteHorariosValidadosFilter filtro)
    {
        IQueryable<ValidacionHorario> validaciones = db.Validaciones.AsNoTracking()
            .Where(validacion => validacion.CoordinadorId == filtro.CoordinadorId);

        AlcanceReporte alcance = filtro.Alcance ?? AlcanceReporte.Global;
        if (alcance.CoordinadorId is { } coordinador)
        {
            DateOnly fecha = alcance.FechaVigencia;
            validaciones = validaciones.Where(validacion => db.Autorizaciones.Any(autorizacion =>
                autorizacion.CoordinadorId == coordinador
                && autorizacion.ProgramaId == validacion.ProgramaId
                && autorizacion.FechaInicio <= fecha
                && (autorizacion.FechaFin == null || autorizacion.FechaFin >= fecha)));
        }

        if (filtro.ProgramaId is { } programaId)
            validaciones = validaciones.Where(validacion => validacion.ProgramaId == programaId);

        if (filtro.Desde is { } desde)
        {
            var limiteInferior = new DateTimeOffset(desde.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            validaciones = validaciones.Where(validacion => validacion.FechaValidacion >= limiteInferior);
        }
        if (filtro.Hasta is { } hasta && hasta < DateOnly.MaxValue)
        {
            var limiteSuperior = new DateTimeOffset(
                hasta.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            validaciones = validaciones.Where(validacion => validacion.FechaValidacion < limiteSuperior);
        }

        return validaciones;
    }

    public async Task<IReadOnlyList<ComparacionProgramaReporte>> CompararProgramasAsync(
        ReporteComparacionProgramasFilter filtro, CancellationToken ct)
    {
        Guid[] ids = filtro.ProgramaIds.Distinct().ToArray();

        Dictionary<Guid, string> nombres = (await db.Programas.AsNoTracking()
                .Where(programa => ids.Contains(programa.Id))
                .Select(programa => new { programa.Id, programa.Nombre })
                .ToListAsync(ct))
            .ToDictionary(programa => programa.Id, programa => programa.Nombre);

        IQueryable<Horario> horarios = HorariosVisibles(filtro.Alcance)
            .Where(horario => ids.Contains(horario.ProgramaId) && horario.Estado == EstadoFinal);
        if (filtro.PeriodoAcademico is { } periodo)
            horarios = horarios.Where(horario => horario.PeriodoAcademico == periodo);

        var porHorario = await horarios.Select(horario => new
        {
            horario.Id,
            horario.ProgramaId,
            horario.CantidadImparticionesSolicitada,
            horario.ComplejidadSolicitada,
            horario.ProporcionTeoria,
            horario.ProporcionPractica,
            horario.ProporcionLaboratorio,
            horario.CoberturaSolicitada
        }).ToListAsync(ct);

        var tipos = await (from imparticion in db.BloquesEnHorario.AsNoTracking()
                           join horario in horarios on imparticion.HorarioId equals horario.Id
                           join bloque in db.Bloques.AsNoTracking() on imparticion.BloqueId equals bloque.Id
                           group imparticion by new { imparticion.HorarioId, horario.ProgramaId, bloque.TipoActividad }
                           into grupo
                           select new
                           {
                               grupo.Key.HorarioId,
                               grupo.Key.ProgramaId,
                               grupo.Key.TipoActividad,
                               Imparticiones = grupo.Count()
                           }).ToListAsync(ct);

        var niveles = await (from imparticion in db.BloquesEnHorario.AsNoTracking()
                             join horario in horarios on imparticion.HorarioId equals horario.Id
                             join bloque in db.Bloques.AsNoTracking() on imparticion.BloqueId equals bloque.Id
                             group imparticion by new { imparticion.HorarioId, horario.ProgramaId, bloque.NivelComplejidad }
                             into grupo
                             select new
                             {
                                 grupo.Key.HorarioId,
                                 grupo.Key.ProgramaId,
                                 grupo.Key.NivelComplejidad,
                                 Imparticiones = grupo.Count()
                             }).ToListAsync(ct);

        // Una fila por programa, asignatura y bloque usado. Permite sumar
        // imparticiones y contar bloques distintos sin cargar cada impartición.
        var bloquesPorAsignatura = await (from imparticion in db.BloquesEnHorario.AsNoTracking()
                                          join horario in horarios on imparticion.HorarioId equals horario.Id
                                          join bloque in db.Bloques.AsNoTracking() on imparticion.BloqueId equals bloque.Id
                                          join asignatura in db.Asignaturas.AsNoTracking()
                                              on bloque.AsignaturaId equals asignatura.Id
                                          group imparticion by new
                                          {
                                              horario.ProgramaId,
                                              bloque.AsignaturaId,
                                              AsignaturaNombre = asignatura.Nombre,
                                              imparticion.BloqueId
                                          }
                                          into grupo
                                          select new
                                          {
                                              grupo.Key.ProgramaId,
                                              grupo.Key.AsignaturaId,
                                              grupo.Key.AsignaturaNombre,
                                              grupo.Key.BloqueId,
                                              Imparticiones = grupo.Count()
                                          }).ToListAsync(ct);

        Dictionary<Guid, Dictionary<TipoActividad, int>> tiposPorHorario =
            tipos.GroupBy(fila => fila.HorarioId).ToDictionary(
                grupo => grupo.Key,
                grupo => grupo.ToDictionary(fila => fila.TipoActividad, fila => fila.Imparticiones));
        Dictionary<Guid, Dictionary<NivelComplejidad, int>> nivelesPorHorario =
            niveles.GroupBy(fila => fila.HorarioId).ToDictionary(
                grupo => grupo.Key,
                grupo => grupo.ToDictionary(fila => fila.NivelComplejidad, fila => fila.Imparticiones));

        Dictionary<Guid, AcumuladoPrograma> acumulados = ids.ToDictionary(
            id => id, _ => new AcumuladoPrograma());

        foreach (var horario in porHorario)
        {
            AcumuladoPrograma acumulado = acumulados[horario.ProgramaId];
            Dictionary<TipoActividad, int> porTipo = tiposPorHorario.GetValueOrDefault(horario.Id) ?? [];
            Dictionary<NivelComplejidad, int> porNivel = nivelesPorHorario.GetValueOrDefault(horario.Id) ?? [];

            int teoria = porTipo.GetValueOrDefault(TipoActividad.Teoria);
            int practica = porTipo.GetValueOrDefault(TipoActividad.Practica);
            int laboratorio = porTipo.GetValueOrDefault(TipoActividad.Laboratorio);
            int total = teoria + practica + laboratorio;

            acumulado.HorariosConsiderados++;
            acumulado.Teoria += teoria;
            acumulado.Practica += practica;
            acumulado.Laboratorio += laboratorio;
            acumulado.Imparticiones += total;
            foreach ((NivelComplejidad nivel, int cantidad) in porNivel)
            {
                acumulado.SumaNiveles += (int)nivel * cantidad;
                acumulado.PorComplejidad[nivel] = acumulado.PorComplejidad.GetValueOrDefault(nivel) + cantidad;
            }

            if (ParametrosDe(
                    horario.CantidadImparticionesSolicitada,
                    horario.ComplejidadSolicitada,
                    horario.ProporcionTeoria,
                    horario.ProporcionPractica,
                    horario.ProporcionLaboratorio,
                    horario.CoberturaSolicitada) is { } parametros)
            {
                IReadOnlyDictionary<TipoActividad, int> esperado = parametros.Distribucion();
                bool proporciones = esperado[TipoActividad.Teoria] == teoria
                    && esperado[TipoActividad.Practica] == practica
                    && esperado[TipoActividad.Laboratorio] == laboratorio;
                bool complejidad = parametros.CumpleComplejidad(Niveles(porNivel));

                acumulado.HorariosEvaluados++;
                if (proporciones) acumulado.HorariosConProporcionesCumplidas++;
                if (complejidad) acumulado.HorariosConComplejidadCumplida++;
                if (proporciones && complejidad) acumulado.HorariosEnEquilibrio++;
            }
            else
            {
                // Horario final antiguo o incompleto: cuenta en las distribuciones,
                // pero no se puede afirmar que cumpla los criterios de equilibrio.
                acumulado.HorariosSinParametros++;
            }
        }

        Dictionary<Guid, List<DistribucionAsignaturaReporte>> asignaturas = bloquesPorAsignatura
            .GroupBy(fila => fila.ProgramaId)
            .ToDictionary(
                grupo => grupo.Key,
                grupo => grupo
                    .GroupBy(fila => new { fila.AsignaturaId, fila.AsignaturaNombre })
                    .Select(asignatura => new DistribucionAsignaturaReporte(
                        asignatura.Key.AsignaturaId,
                        asignatura.Key.AsignaturaNombre,
                        asignatura.Sum(fila => fila.Imparticiones),
                        asignatura.Count()))
                    .OrderBy(asignatura => asignatura.AsignaturaNombre)
                    .ThenBy(asignatura => asignatura.AsignaturaId)
                    .ToList());

        return ids.Select(id =>
        {
            AcumuladoPrograma acumulado = acumulados[id];
            decimal? promedio = acumulado.Imparticiones == 0
                ? null
                : decimal.Round((decimal)acumulado.SumaNiveles / acumulado.Imparticiones, 2);
            NivelComplejidad? nivel = promedio is null
                ? null
                : promedio < 1.5m ? NivelComplejidad.Bajo
                : promedio < 2.5m ? NivelComplejidad.Medio
                : NivelComplejidad.Alto;

            return new ComparacionProgramaReporte(
                id,
                nombres.GetValueOrDefault(id, string.Empty),
                acumulado.HorariosConsiderados,
                acumulado.Imparticiones,
                asignaturas.GetValueOrDefault(id) ?? [],
                new[]
                {
                    new DistribucionComplejidadReporte(
                        NivelComplejidad.Bajo, acumulado.PorComplejidad.GetValueOrDefault(NivelComplejidad.Bajo)),
                    new DistribucionComplejidadReporte(
                        NivelComplejidad.Medio, acumulado.PorComplejidad.GetValueOrDefault(NivelComplejidad.Medio)),
                    new DistribucionComplejidadReporte(
                        NivelComplejidad.Alto, acumulado.PorComplejidad.GetValueOrDefault(NivelComplejidad.Alto))
                },
                acumulado.Teoria,
                acumulado.Practica,
                acumulado.Laboratorio,
                promedio,
                nivel,
                new EquilibrioReporte(
                    acumulado.HorariosEvaluados,
                    acumulado.HorariosSinParametros,
                    acumulado.HorariosConProporcionesCumplidas,
                    acumulado.HorariosConComplejidadCumplida,
                    acumulado.HorariosEnEquilibrio,
                    acumulado.HorariosEvaluados > 0
                        && acumulado.HorariosSinParametros == 0
                        && acumulado.HorariosEnEquilibrio == acumulado.HorariosEvaluados));
        }).ToList();
    }

    // ---- Ordenación (RF44) ----------------------------------------------------------
    // Los enums se guardan como texto, así que ordenar por la propiedad los
    // ordenaría alfabéticamente. Se ordena por el valor del flujo o del nivel.

    private static readonly Expression<Func<FilaHorarioGenerado, int>> OrdenEstado = fila =>
        fila.Estado == EstadoHorario.Generado ? 0
        : fila.Estado == EstadoHorario.PendienteValidacion ? 1
        : fila.Estado == EstadoHorario.Validado ? 2
        : fila.Estado == EstadoHorario.EnRevision ? 3
        : fila.Estado == EstadoHorario.Aprobado ? 4
        : fila.Estado == EstadoHorario.RequiereRegeneracion ? 5
        : fila.Estado == EstadoHorario.Rechazado ? 6
        : 7;

    private static readonly Expression<Func<FilaHorarioGenerado, int>> OrdenNivel = fila =>
        fila.Complejidad == NivelComplejidad.Bajo ? 1
        : fila.Complejidad == NivelComplejidad.Medio ? 2
        : 3;

    // El período se guarda como "dd-MM-yyyy - dd-MM-yyyy". Se ordena por la fecha
    // de inicio, reordenada como yyyyMMdd, y no como texto.
    private static readonly Expression<Func<FilaHorarioGenerado, string>> InicioPeriodo = fila =>
        fila.PeriodoAcademico.Substring(6, 4)
        + fila.PeriodoAcademico.Substring(3, 2)
        + fila.PeriodoAcademico.Substring(0, 2);

    private static IOrderedQueryable<T> Ordenar<T, TKey>(
        IQueryable<T> consulta, Expression<Func<T, TKey>> clave, bool descendente) =>
        descendente ? consulta.OrderByDescending(clave) : consulta.OrderBy(clave);

    /// <summary>
    /// Orden por defecto: fecha de creación descendente. Con otra columna, los
    /// empates se resuelven por fecha de creación descendente y, al final, por identificador.
    /// </summary>
    private static IOrderedQueryable<FilaHorarioGenerado> OrdenarHorariosGenerados(
        IQueryable<FilaHorarioGenerado> consulta, ReporteOrden? orden)
    {
        string columna = orden?.Columna ?? "fechaCreacion";
        bool descendente = orden?.Descendente ?? ReporteColumnas.DescendentePorDefecto(columna);

        IOrderedQueryable<FilaHorarioGenerado> primero = columna switch
        {
            "programaNombre" => Ordenar(consulta, fila => fila.ProgramaNombre, descendente),
            "creadorNombre" => Ordenar(consulta, fila => fila.CreadorNombre, descendente),
            "fechaCreacion" => Ordenar(consulta, fila => fila.FechaCreacion, descendente),
            "periodoAcademico" => Ordenar(consulta, InicioPeriodo, descendente),
            "estado" => Ordenar(consulta, OrdenEstado, descendente),
            "parametros.cantidadImparticiones" => Ordenar(consulta, fila => fila.CantidadImparticiones, descendente),
            "parametros.proporciones.teoria" => Ordenar(consulta, fila => fila.ProporcionTeoria, descendente),
            "parametros.proporciones.practica" => Ordenar(consulta, fila => fila.ProporcionPractica, descendente),
            "parametros.proporciones.laboratorio" => Ordenar(consulta, fila => fila.ProporcionLaboratorio, descendente),
            "parametros.coberturaMinima" => Ordenar(consulta, fila => fila.Cobertura, descendente),
            "parametros.nivelComplejidad" => Ordenar(consulta, OrdenNivel, descendente),
            _ => throw new ArgumentOutOfRangeException(nameof(orden), columna, "Columna de ordenación no soportada.")
        };

        return columna == "fechaCreacion"
            ? primero.ThenBy(fila => fila.Id)
            : primero.ThenByDescending(fila => fila.FechaCreacion).ThenBy(fila => fila.Id);
    }

    /// <summary>
    /// Orden por defecto: fecha de validación descendente. Con otra columna, los
    /// empates se resuelven por fecha de validación descendente y por horario. Las
    /// observaciones nulas van siempre al final.
    /// </summary>
    private static IOrderedQueryable<FilaHorarioValidado> OrdenarHorariosValidados(
        IQueryable<FilaHorarioValidado> consulta, ReporteOrden? orden)
    {
        string columna = orden?.Columna ?? "fechaValidacion";
        bool descendente = orden?.Descendente ?? ReporteColumnas.DescendentePorDefecto(columna);

        IOrderedQueryable<FilaHorarioValidado> primero = columna switch
        {
            "programaNombre" => Ordenar(consulta, fila => fila.ProgramaNombre, descendente),
            "fechaValidacion" => Ordenar(consulta, fila => fila.FechaValidacion, descendente),
            "observaciones" => descendente
                ? consulta.OrderBy(fila => fila.Observaciones == null).ThenByDescending(fila => fila.Observaciones)
                : consulta.OrderBy(fila => fila.Observaciones == null).ThenBy(fila => fila.Observaciones),
            _ => throw new ArgumentOutOfRangeException(nameof(orden), columna, "Columna de ordenación no soportada.")
        };

        return columna == "fechaValidacion"
            ? primero.ThenBy(fila => fila.HorarioId)
            : primero.ThenByDescending(fila => fila.FechaValidacion).ThenBy(fila => fila.HorarioId);
    }

    private sealed class FilaHorarioGenerado
    {
        public Guid Id { get; set; }
        public Guid ProgramaId { get; set; }
        public string ProgramaNombre { get; set; } = string.Empty;
        public Guid CreadorId { get; set; }
        public string CreadorNombre { get; set; } = string.Empty;
        public DateTimeOffset FechaCreacion { get; set; }
        public string PeriodoAcademico { get; set; } = string.Empty;
        public EstadoHorario Estado { get; set; }
        public int CantidadImparticiones { get; set; }
        public NivelComplejidad Complejidad { get; set; }
        public decimal ProporcionTeoria { get; set; }
        public decimal ProporcionPractica { get; set; }
        public decimal ProporcionLaboratorio { get; set; }
        public decimal Cobertura { get; set; }
    }

    private sealed class FilaHorarioValidado
    {
        public Guid HorarioId { get; set; }
        public Guid ProgramaId { get; set; }
        public string ProgramaNombre { get; set; } = string.Empty;
        public DateTimeOffset FechaValidacion { get; set; }
        public string? Observaciones { get; set; }
    }

    private IQueryable<Horario> HorariosVisibles(AlcanceReporte? alcance)
    {
        IQueryable<Horario> consulta = db.Horarios.AsNoTracking();
        AlcanceReporte efectivo = alcance ?? AlcanceReporte.Global;
        if (efectivo.CoordinadorId is { } coordinador)
        {
            DateOnly fecha = efectivo.FechaVigencia;
            consulta = consulta.Where(horario => db.Autorizaciones.Any(autorizacion =>
                autorizacion.CoordinadorId == coordinador
                && autorizacion.ProgramaId == horario.ProgramaId
                && autorizacion.FechaInicio <= fecha
                && (autorizacion.FechaFin == null || autorizacion.FechaFin >= fecha)));
        }
        return consulta;
    }

    private static ParametrosGeneracion? ParametrosDe(
        int? cantidad, NivelComplejidad? complejidad, decimal? teoria, decimal? practica,
        decimal? laboratorio, decimal? cobertura) =>
        cantidad is { } c && complejidad is { } nivel && teoria is { } t && practica is { } p
            && laboratorio is { } l && cobertura is { } cob
            ? new ParametrosGeneracion(c, t, p, l, cob, nivel)
            : null;

    private static IEnumerable<NivelComplejidad> Niveles(
        IReadOnlyDictionary<NivelComplejidad, int> porNivel) =>
        porNivel.SelectMany(par => Enumerable.Repeat(par.Key, par.Value));

    private sealed class AcumuladoPrograma
    {
        public int HorariosConsiderados;
        public int Imparticiones;
        public int Teoria;
        public int Practica;
        public int Laboratorio;
        public int SumaNiveles;
        public int HorariosEvaluados;
        public int HorariosSinParametros;
        public int HorariosConProporcionesCumplidas;
        public int HorariosConComplejidadCumplida;
        public int HorariosEnEquilibrio;
        public Dictionary<NivelComplejidad, int> PorComplejidad { get; } = [];
    }
}
