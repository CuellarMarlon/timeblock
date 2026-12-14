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
        IQueryable<Horario> horarios = HorariosVisibles(filtro.Alcance)
            .Where(horario => horario.ProgramaId == filtro.ProgramaId)
            // Solo los generados con el generador semestral: los manuales de M4 no
            // tienen parámetros y quedan fuera del reporte.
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

        var consulta = from horario in horarios
                       join programa in db.Programas.AsNoTracking() on horario.ProgramaId equals programa.Id
                       join creador in db.Personas.AsNoTracking() on horario.CoordinadorId equals creador.IdPersona
                       select new
                       {
                           horario.Id,
                           horario.ProgramaId,
                           ProgramaNombre = programa.Nombre,
                           CreadorId = creador.IdPersona,
                           CreadorNombre = creador.NombrePersona,
                           horario.FechaCreacion,
                           horario.PeriodoAcademico,
                           horario.Estado,
                           horario.CantidadImparticionesSolicitada,
                           horario.ComplejidadSolicitada,
                           horario.ProporcionTeoria,
                           horario.ProporcionPractica,
                           horario.ProporcionLaboratorio,
                           horario.CoberturaSolicitada
                       };

        PagedResult<HorarioGeneradoReporte> resultado = await consulta
            .OrderByDescending(fila => fila.FechaCreacion)
            .ThenBy(fila => fila.Id)
            .Select(fila => new HorarioGeneradoReporte(
                fila.Id,
                fila.ProgramaId,
                fila.ProgramaNombre,
                fila.CreadorId,
                fila.CreadorNombre,
                fila.FechaCreacion,
                fila.PeriodoAcademico,
                fila.Estado,
                fila.CantidadImparticionesSolicitada ?? 0,
                fila.ComplejidadSolicitada ?? NivelComplejidad.Bajo,
                fila.ProporcionTeoria ?? 0m,
                fila.ProporcionPractica ?? 0m,
                fila.ProporcionLaboratorio ?? 0m,
                fila.CoberturaSolicitada ?? 0m))
            .ToPagedResultAsync(pagina, ct);

        return resultado;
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

        var consulta = from validacion in validaciones
                       join programa in db.Programas.AsNoTracking()
                           on validacion.ProgramaId equals programa.Id
                       select new
                       {
                           validacion.HorarioId,
                           validacion.ProgramaId,
                           ProgramaNombre = programa.Nombre,
                           validacion.FechaValidacion,
                           validacion.Observaciones
                       };

        PagedResult<HorarioValidadoReporte> resultado = await consulta
            .OrderByDescending(fila => fila.FechaValidacion)
            .ThenBy(fila => fila.HorarioId)
            .Select(fila => new HorarioValidadoReporte(
                fila.HorarioId, fila.ProgramaId, fila.ProgramaNombre, fila.FechaValidacion, fila.Observaciones))
            .ToPagedResultAsync(pagina, ct);

        return resultado;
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
