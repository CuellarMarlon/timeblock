using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Reportes;

/// <summary>RF35: horarios generados por programa con creador, fecha y parámetros.</summary>
public sealed record ReporteHorariosGeneradosFilter(
    Guid ProgramaId,
    string? PeriodoAcademico = null,
    EstadoHorario? Estado = null,
    AlcanceReporte? Alcance = null);

/// <summary>RF36: bloques más impartidos en los horarios finales de un programa.</summary>
public sealed record ReporteBloquesMasImpartidosFilter(
    Guid ProgramaId,
    NivelComplejidad? Complejidad = null,
    Guid? AsignaturaId = null,
    string? PeriodoAcademico = null,
    int Limite = ReporteLimites.BloquesMasImpartidosPredeterminado,
    AlcanceReporte? Alcance = null);

/// <summary>RF37: horarios validados por un coordinador, con fecha y observaciones.</summary>
public sealed record ReporteHorariosValidadosFilter(
    Guid CoordinadorId,
    Guid? ProgramaId = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    AlcanceReporte? Alcance = null);

/// <summary>RF39: comparación de los horarios finales de varios programas.</summary>
public sealed record ReporteComparacionProgramasFilter(
    IReadOnlyList<Guid> ProgramaIds,
    string? PeriodoAcademico = null,
    AlcanceReporte? Alcance = null);

public static class ReporteLimites
{
    /// <summary>Límite usado por RF36 cuando no se indica <c>limite</c>.</summary>
    public const int BloquesMasImpartidosPredeterminado = 20;

    /// <summary>Máximo de bloques devueltos por RF36, coherente con el tamaño de página.</summary>
    public const int BloquesMasImpartidosMaximo = 100;

    /// <summary>Mínimo de programas que compara RF39.</summary>
    public const int ProgramasMinimosComparacion = 2;
}

public sealed record HorarioGeneradoReporte(
    Guid HorarioId,
    Guid ProgramaId,
    string ProgramaNombre,
    Guid CreadorId,
    string CreadorNombre,
    DateTimeOffset FechaCreacion,
    string PeriodoAcademico,
    EstadoHorario Estado,
    int CantidadImparticiones,
    NivelComplejidad NivelComplejidad,
    decimal ProporcionTeoria,
    decimal ProporcionPractica,
    decimal ProporcionLaboratorio,
    decimal Cobertura);

public sealed record BloqueMasImpartidoReporte(
    Guid BloqueId,
    string Descripcion,
    Guid AsignaturaId,
    string AsignaturaNombre,
    TipoActividad TipoActividad,
    NivelComplejidad NivelComplejidad,
    int Imparticiones);

public sealed record HorarioValidadoReporte(
    Guid HorarioId,
    Guid ProgramaId,
    string ProgramaNombre,
    DateTimeOffset FechaValidacion,
    string? Observaciones);

public sealed record DistribucionAsignaturaReporte(
    Guid AsignaturaId,
    string AsignaturaNombre,
    int Imparticiones,
    int BloquesDistintos);

public sealed record DistribucionComplejidadReporte(
    NivelComplejidad NivelComplejidad,
    int Imparticiones);

/// <summary>
/// Evaluación de equilibrio de un programa. Se calcula por horario final con
/// parámetros de generación y se resume aquí.
/// </summary>
public sealed record EquilibrioReporte(
    int HorariosEvaluados,
    int HorariosSinParametros,
    int HorariosConProporcionesCumplidas,
    int HorariosConComplejidadCumplida,
    int HorariosEnEquilibrio,
    bool Equilibrado);

public sealed record ComparacionProgramaReporte(
    Guid ProgramaId,
    string ProgramaNombre,
    int HorariosConsiderados,
    int Imparticiones,
    IReadOnlyList<DistribucionAsignaturaReporte> PorAsignatura,
    IReadOnlyList<DistribucionComplejidadReporte> PorComplejidad,
    int Teoria,
    int Practica,
    int Laboratorio,
    decimal? ComplejidadPromedio,
    NivelComplejidad? NivelComplejidad,
    EquilibrioReporte Equilibrio);
