using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Horarios;

namespace Timeblock.Infrastructure.Persistence;

/// <summary>Agregaciones PostgreSQL de asistencia. El alcance y filtros reducen la fuente antes de agrupar.</summary>
public sealed class ReportesAsistenciaRepository(TimeblockDbContext db) : IReportesAsistenciaRepository
{
    public Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct) =>
        db.Programas.AsNoTracking().AnyAsync(p => p.Id == programaId, ct);

    public async Task<IReadOnlyList<CeldaAsistenciaReporte>> ObtenerCeldasAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
    {
        IQueryable<Horario> horarios = HorariosVisibles(filtro.Alcance).Where(h => h.ProgramaId == filtro.ProgramaId);
        if (filtro.HorarioId is { } horarioId) horarios = horarios.Where(h => h.Id == horarioId);
        if (filtro.PeriodoAcademico is { } periodo) horarios = horarios.Where(h => h.PeriodoAcademico == periodo);
        var sesiones = await (from b in db.BloquesEnHorario.AsNoTracking()
                    join h in horarios on b.HorarioId equals h.Id
                    join bloque in db.Bloques.AsNoTracking() on b.BloqueId equals bloque.Id
                    join persona in db.Personas.AsNoTracking() on bloque.CoordinadorCreadorId equals persona.IdPersona
                    where b.HoraInicio != null
                        && (filtro.Desde == null || b.Fecha >= filtro.Desde)
                        && (filtro.Hasta == null || b.Fecha <= filtro.Hasta)
                    select new
                    {
                        b.HorarioId, h.ProgramaId, h.PeriodoAcademico, b.Fecha, b.BloqueId,
                        bloque.Descripcion, bloque.NivelComplejidad, CreadorId = bloque.CoordinadorCreadorId,
                        CreadorNombre = persona.NombrePersona,
                        ProgramaNombre = db.Programas.Where(p => p.Id == h.ProgramaId).Select(p => p.Nombre).Single()
                    }).ToListAsync(ct);

        var filas = new List<CeldaAsistenciaReporte>(sesiones.Count);
        foreach (var sesion in sesiones)
        {
            DateTimeOffset inicio = new(sesion.Fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            DateTimeOffset fin = inicio.AddDays(1);
            var elegibles = await db.Asignaciones.AsNoTracking().Where(a => a.HorarioId == sesion.HorarioId
                    && a.FechaAsignacion < fin && (a.FechaFinAsignacion == null || a.FechaFinAsignacion > inicio))
                .Select(a => a.EstudianteId).Distinct().ToArrayAsync(ct);
            var estados = await db.Asistencias.AsNoTracking().Where(a => a.HorarioId == sesion.HorarioId
                    && a.BloqueId == sesion.BloqueId && a.Fecha == sesion.Fecha && elegibles.Contains(a.EstudianteId))
                .Select(a => a.Estado).ToArrayAsync(ct);
            filas.Add(new CeldaAsistenciaReporte(sesion.ProgramaId, sesion.ProgramaNombre, sesion.HorarioId,
                sesion.PeriodoAcademico, sesion.Fecha, sesion.BloqueId, sesion.Descripcion, sesion.NivelComplejidad,
                sesion.CreadorId, sesion.CreadorNombre, elegibles.Length,
                estados.Count(e => e == EstadoAsistencia.Presente), estados.Count(e => e == EstadoAsistencia.Ausente),
                estados.Count(e => e == EstadoAsistencia.Tardanza), estados.Count(e => e == EstadoAsistencia.AusenciaJustificada)));
        }
        return filas;
    }

    public async Task<IReadOnlyList<GrupoSolicitanteCelda>> CompararSolicitantesAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
    {
        IQueryable<Horario> visibles = HorariosVisibles(filtro.Alcance)
            .Where(h => h.ProgramaId == filtro.ProgramaId && h.PeriodoAcademico != null);
        if (filtro.HorarioId is { } horarioId) visibles = visibles.Where(h => h.Id == horarioId);
        if (filtro.PeriodoAcademico is { } periodo) visibles = visibles.Where(h => h.PeriodoAcademico == periodo);
        var horarios = await visibles.Select(h => new { h.Id, h.ProgramaId, h.PeriodoAcademico }).ToListAsync(ct);
        if (horarios.Count == 0) return [];
        Guid[] horariosIds = horarios.Select(h => h.Id).ToArray();

        var solicitantes = await (from solicitud in db.SolicitudesCambio.AsNoTracking()
                                  join horario in visibles on solicitud.HorarioOriginalId equals horario.Id
                                  join estudiante in db.Estudiantes.AsNoTracking() on solicitud.EstudianteId equals estudiante.IdEstudiante
                                  select new { solicitud.EstudianteId, estudiante.Grupo, horario.ProgramaId, horario.PeriodoAcademico })
            .Distinct().ToListAsync(ct);
        if (solicitantes.Count == 0) return [];

        var sesiones = await (from b in db.BloquesEnHorario.AsNoTracking()
                              where horariosIds.Contains(b.HorarioId) && b.HoraInicio != null
                                  && (filtro.Desde == null || b.Fecha >= filtro.Desde)
                                  && (filtro.Hasta == null || b.Fecha <= filtro.Hasta)
                              select new { b.HorarioId, b.BloqueId, b.Fecha }).ToListAsync(ct);
        var grupos = solicitantes.GroupBy(x => new { x.ProgramaId, x.PeriodoAcademico, x.Grupo });
        string nombrePrograma = await db.Programas.AsNoTracking().Where(p => p.Id == filtro.ProgramaId)
            .Select(p => p.Nombre).SingleOrDefaultAsync(ct) ?? string.Empty;
        var resultado = new List<GrupoSolicitanteCelda>();

        foreach (var grupo in grupos)
        {
            var horariosGrupo = horarios.Where(h => h.ProgramaId == grupo.Key.ProgramaId
                && h.PeriodoAcademico == grupo.Key.PeriodoAcademico).Select(h => h.Id).ToArray();
            var solicitantesIds = grupo.Select(x => x.EstudianteId).Distinct().ToArray();
            var estudiantesGrupo = await db.Estudiantes.AsNoTracking().Where(e => e.Grupo == grupo.Key.Grupo)
                .Select(e => e.IdEstudiante).ToArrayAsync(ct);
            int registrosGrupo = 0, asistenciaGrupo = 0, registrosSolicitantes = 0, asistenciaSolicitantes = 0;
            foreach (var sesion in sesiones.Where(s => horariosGrupo.Contains(s.HorarioId)))
            {
                DateTimeOffset inicio = new(sesion.Fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
                DateTimeOffset fin = inicio.AddDays(1);
                var elegibles = await db.Asignaciones.AsNoTracking().Where(a => a.HorarioId == sesion.HorarioId
                        && a.FechaAsignacion < fin && (a.FechaFinAsignacion == null || a.FechaFinAsignacion > inicio))
                    .Select(a => a.EstudianteId).Distinct().ToArrayAsync(ct);
                Guid[] miembros = elegibles.Intersect(estudiantesGrupo).ToArray();
                var marcas = await db.Asistencias.AsNoTracking().Where(a => a.HorarioId == sesion.HorarioId
                        && a.BloqueId == sesion.BloqueId && a.Fecha == sesion.Fecha && miembros.Contains(a.EstudianteId))
                    .Select(a => new { a.EstudianteId, a.Estado }).ToArrayAsync(ct);
                registrosGrupo += marcas.Length;
                asistenciaGrupo += marcas.Count(m => m.Estado is EstadoAsistencia.Presente or EstadoAsistencia.Tardanza);
                var deSolicitantes = marcas.Where(m => solicitantesIds.Contains(m.EstudianteId)).ToArray();
                registrosSolicitantes += deSolicitantes.Length;
                asistenciaSolicitantes += deSolicitantes.Count(m => m.Estado is EstadoAsistencia.Presente or EstadoAsistencia.Tardanza);
            }

            resultado.Add(new GrupoSolicitanteCelda(grupo.Key.ProgramaId, nombrePrograma,
                grupo.Key.PeriodoAcademico!, grupo.Key.Grupo, solicitantesIds.Length, registrosSolicitantes,
                asistenciaSolicitantes, registrosGrupo, asistenciaGrupo));
        }
        return resultado;
    }

    private IQueryable<Horario> HorariosVisibles(AlcanceReporte? alcance)
    {
        IQueryable<Horario> query = db.Horarios.AsNoTracking();
        if (alcance?.CoordinadorId is { } coordinador)
        {
            DateOnly fecha = alcance.FechaVigencia;
            query = query.Where(h => db.Autorizaciones.Any(a => a.CoordinadorId == coordinador && a.ProgramaId == h.ProgramaId
                && a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha)));
        }
        return query;
    }
}
