using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Bloques;

namespace Timeblock.Application.Reportes;

public sealed record FiltroReporteAsistencia(
    Guid ProgramaId,
    string? PeriodoAcademico = null,
    Guid? HorarioId = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    AlcanceReporte? Alcance = null);

public sealed record DesempenoComplejidadReporte(NivelComplejidad Nivel, int Imparticiones, int EstudiantesEvaluados,
    int Presentes, int Ausentes, int Tardanzas, int Justificadas, int SinRegistro, decimal? TasaAsistencia,
    decimal? TasaInasistencia);

public sealed record DesempenoHorarioReporte(Guid ProgramaId, string ProgramaNombre, Guid HorarioId,
    string PeriodoAcademico, IReadOnlyList<DesempenoComplejidadReporte> PorComplejidad);

public sealed record CorrelacionProgramaReporte(Guid ProgramaId, string ProgramaNombre, string PeriodoAcademico,
    int ImparticionesEvaluadas, int EstudiantesEvaluados, double? CorrelacionPearson,
    IReadOnlyList<DesempenoComplejidadReporte> PorComplejidad);

public sealed record BloqueConInasistenciaReporte(Guid ProgramaId, string ProgramaNombre, string PeriodoAcademico,
    Guid BloqueId, string Descripcion, NivelComplejidad NivelComplejidad, Guid CreadorId, string CreadorNombre,
    int Imparticiones, int EstudiantesEvaluados, int Presentes, int Ausentes, int Tardanzas, int Justificadas,
    int SinRegistro, decimal? TasaInasistencia);

public sealed record ComparacionSolicitantesReporte(Guid ProgramaId, string ProgramaNombre, string PeriodoAcademico,
    string Grupo, int Solicitantes, int RegistrosSolicitantes, decimal? TasaSolicitantes,
    int RegistrosGrupo, decimal? TasaGrupo, decimal? DiferenciaPuntosPorcentuales);

public sealed record ReportesAsistenciaResultado(
    IReadOnlyList<DesempenoHorarioReporte> DesempenoHorarios,
    IReadOnlyList<CorrelacionProgramaReporte> Correlaciones,
    IReadOnlyList<BloqueConInasistenciaReporte> BloquesConInasistencia,
    IReadOnlyList<ComparacionSolicitantesReporte> ComparacionesSolicitantes);

/// <summary>Filas agregadas en SQL, con la población elegible obtenida de asignaciones históricas.</summary>
public sealed record CeldaAsistenciaReporte(Guid ProgramaId, string ProgramaNombre, Guid HorarioId,
    string PeriodoAcademico, DateOnly Fecha, Guid BloqueId, string Descripcion, NivelComplejidad Nivel,
    Guid CreadorId, string CreadorNombre, int Elegibles, int Presentes, int Ausentes, int Tardanzas, int Justificadas);

public sealed record GrupoSolicitanteCelda(Guid ProgramaId, string ProgramaNombre, string PeriodoAcademico,
    string Grupo, int Solicitantes, int RegistrosSolicitantes, int PresentesTardanzasSolicitantes,
    int RegistrosGrupo, int PresentesTardanzasGrupo);

public interface IReportesAsistenciaRepository
{
    Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct);
    Task<IReadOnlyList<CeldaAsistenciaReporte>> ObtenerCeldasAsync(FiltroReporteAsistencia filtro, CancellationToken ct);
    Task<IReadOnlyList<GrupoSolicitanteCelda>> CompararSolicitantesAsync(FiltroReporteAsistencia filtro, CancellationToken ct);
}

/// <summary>Lee desde el almacén columnar los hechos agregados de RF38, RF40 y RF41.</summary>
public interface IRepositorioAsistenciaAnalitica
{
    Task<ReportesAsistenciaResultado> ObtenerReportesAsync(FiltroReporteAsistencia filtro, CancellationToken ct);
}

public sealed class ReportesAsistenciaService(
    IReportesAsistenciaRepository repositorio,
    IRepositorioAsistenciaAnalitica? analitica = null)
{
    public async Task<ReportesAsistenciaResultado> ObtenerAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.ProgramaId == Guid.Empty) throw new Timeblock.Application.Common.Exceptions.InvalidRequestException("programaId no es válido.");
        if (filtro.HorarioId == Guid.Empty) throw new Timeblock.Application.Common.Exceptions.InvalidRequestException("horarioId no es válido.");
        if (filtro.Desde is { } desde && filtro.Hasta is { } hasta && hasta < desde)
            throw new Timeblock.Application.Common.Exceptions.InvalidRequestException("hasta no puede ser anterior a desde.");
        if (!await repositorio.ExisteProgramaAsync(filtro.ProgramaId, ct))
            throw new Timeblock.Application.Common.Exceptions.ResourceNotFoundException($"No existe el programa '{filtro.ProgramaId}'.");

        filtro = filtro with { PeriodoAcademico = string.IsNullOrWhiteSpace(filtro.PeriodoAcademico) ? null : filtro.PeriodoAcademico.Trim() };
        if (analitica is not null)
        {
            // Los agregados históricos van a ClickHouse. La consulta de grupos
            // de solicitantes permanece en PostgreSQL por sus dimensiones actuales.
            ReportesAsistenciaResultado historicos = await analitica.ObtenerReportesAsync(filtro, ct);
            IReadOnlyList<ComparacionSolicitantesReporte> comparaciones =
                await CrearComparacionSolicitantesAsync(filtro, ct);
            return historicos with { ComparacionesSolicitantes = comparaciones };
        }

        IReadOnlyList<CeldaAsistenciaReporte> celdas = await repositorio.ObtenerCeldasAsync(filtro, ct);
        var desempeños = celdas.GroupBy(c => new { c.ProgramaId, c.ProgramaNombre, c.HorarioId, c.PeriodoAcademico })
            .Select(g => new DesempenoHorarioReporte(g.Key.ProgramaId, g.Key.ProgramaNombre, g.Key.HorarioId,
                g.Key.PeriodoAcademico, g.GroupBy(c => c.Nivel).OrderBy(n => n.Key).Select(n => CrearComplejidad(n.ToArray())).ToArray()))
            .OrderBy(x => x.PeriodoAcademico).ThenBy(x => x.HorarioId).ToArray();

        var correlaciones = celdas.GroupBy(c => new { c.ProgramaId, c.ProgramaNombre, c.PeriodoAcademico })
            .Select(g =>
            {
                var observaciones = g.Select(c =>
                {
                    int n = c.Presentes + c.Ausentes + c.Tardanzas + c.Justificadas;
                    return (Nivel: (double)c.Nivel, Asistencia: n == 0 ? (double?)null : 100d * (c.Presentes + c.Tardanzas) / n);
                }).Where(x => x.Asistencia.HasValue).Select(x => (x.Nivel, x.Asistencia!.Value)).ToArray();
                var niveles = g.GroupBy(c => c.Nivel).Select(n => CrearComplejidad(n.ToArray())).ToArray();
                return new CorrelacionProgramaReporte(g.Key.ProgramaId, g.Key.ProgramaNombre, g.Key.PeriodoAcademico,
                    observaciones.Length, g.Sum(c => c.Elegibles), CalculosAsistencia.Pearson(observaciones), niveles);
            }).OrderBy(x => x.PeriodoAcademico).ToArray();

        var topBloques = celdas.GroupBy(c => new { c.ProgramaId, c.ProgramaNombre, c.PeriodoAcademico, c.BloqueId, c.Descripcion, c.Nivel, c.CreadorId, c.CreadorNombre })
            .Select(g =>
            {
                var stats = Calcular(g.ToArray());
                return new BloqueConInasistenciaReporte(g.Key.ProgramaId, g.Key.ProgramaNombre, g.Key.PeriodoAcademico,
                    g.Key.BloqueId, g.Key.Descripcion, g.Key.Nivel, g.Key.CreadorId, g.Key.CreadorNombre,
                    g.Count(), stats.Elegibles, stats.Presentes, stats.Ausentes, stats.Tardanzas, stats.Justificadas,
                    stats.SinRegistro, stats.TasaInasistencia);
            }).Where(x => x.TasaInasistencia.HasValue)
            .OrderByDescending(x => x.TasaInasistencia).ThenByDescending(x => x.Ausentes).ThenBy(x => x.Descripcion)
            .ThenBy(x => x.BloqueId).Take(10).ToArray();

        IReadOnlyList<ComparacionSolicitantesReporte> grupos = await CrearComparacionSolicitantesAsync(filtro, ct);

        return new ReportesAsistenciaResultado(desempeños, correlaciones, topBloques, grupos);
    }

    private async Task<IReadOnlyList<ComparacionSolicitantesReporte>> CrearComparacionSolicitantesAsync(
        FiltroReporteAsistencia filtro, CancellationToken ct) =>
        (await repositorio.CompararSolicitantesAsync(filtro, ct)).Select(g =>
        {
            decimal? solicitantes = g.RegistrosSolicitantes == 0 ? null : 100m * g.PresentesTardanzasSolicitantes / g.RegistrosSolicitantes;
            decimal? grupo = g.RegistrosGrupo == 0 ? null : 100m * g.PresentesTardanzasGrupo / g.RegistrosGrupo;
            return new ComparacionSolicitantesReporte(g.ProgramaId, g.ProgramaNombre, g.PeriodoAcademico, g.Grupo,
                g.Solicitantes, g.RegistrosSolicitantes, solicitantes, g.RegistrosGrupo, grupo,
                solicitantes is null || grupo is null ? null : solicitantes - grupo);
        }).ToArray();

    private static DesempenoComplejidadReporte CrearComplejidad(CeldaAsistenciaReporte[] filas)
    {
        var s = Calcular(filas);
        return new DesempenoComplejidadReporte(filas[0].Nivel, filas.Length, s.Elegibles,
            s.Presentes, s.Ausentes, s.Tardanzas, s.Justificadas, s.SinRegistro, s.TasaAsistencia, s.TasaInasistencia);
    }

    private static (int Elegibles, int Presentes, int Ausentes, int Tardanzas, int Justificadas, int SinRegistro,
        decimal? TasaAsistencia, decimal? TasaInasistencia) Calcular(CeldaAsistenciaReporte[] filas)
    {
        int presentes = filas.Sum(x => x.Presentes), ausentes = filas.Sum(x => x.Ausentes);
        int tardanzas = filas.Sum(x => x.Tardanzas), justificadas = filas.Sum(x => x.Justificadas);
        int elegibles = filas.Sum(x => x.Elegibles), registrados = presentes + ausentes + tardanzas + justificadas;
        return (elegibles, presentes, ausentes, tardanzas, justificadas, elegibles - registrados,
            registrados == 0 ? null : 100m * (presentes + tardanzas) / registrados,
            registrados == 0 ? null : 100m * ausentes / registrados);
    }
}
