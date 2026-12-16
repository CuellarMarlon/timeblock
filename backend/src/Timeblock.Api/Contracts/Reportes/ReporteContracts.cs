using Timeblock.Api.Contracts.Horarios;
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Contracts.Reportes;

public sealed record HorarioGeneradoReporteResponse(
    Guid HorarioId,
    Guid ProgramaId,
    string ProgramaNombre,
    Guid CreadorId,
    string CreadorNombre,
    DateTimeOffset FechaCreacion,
    string PeriodoAcademico,
    EstadoHorario Estado,
    ParametrosResponse Parametros)
{
    public static HorarioGeneradoReporteResponse From(HorarioGeneradoReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new HorarioGeneradoReporteResponse(
            reporte.HorarioId,
            reporte.ProgramaId,
            reporte.ProgramaNombre,
            reporte.CreadorId,
            reporte.CreadorNombre,
            reporte.FechaCreacion,
            reporte.PeriodoAcademico,
            reporte.Estado,
            new ParametrosResponse(
                reporte.CantidadImparticiones,
                new ProporcionesDto(
                    Porcentaje(reporte.ProporcionTeoria),
                    Porcentaje(reporte.ProporcionPractica),
                    Porcentaje(reporte.ProporcionLaboratorio)),
                Porcentaje(reporte.Cobertura),
                reporte.NivelComplejidad));
    }

    private static int Porcentaje(decimal fraccion) =>
        (int)decimal.Round(fraccion * 100m, MidpointRounding.AwayFromZero);
}

public sealed record BloqueMasImpartidoResponse(
    Guid BloqueId,
    string Descripcion,
    Guid AsignaturaId,
    string AsignaturaNombre,
    TipoActividad TipoActividad,
    NivelComplejidad NivelComplejidad,
    int Imparticiones)
{
    public static BloqueMasImpartidoResponse From(BloqueMasImpartidoReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new BloqueMasImpartidoResponse(
            reporte.BloqueId,
            reporte.Descripcion,
            reporte.AsignaturaId,
            reporte.AsignaturaNombre,
            reporte.TipoActividad,
            reporte.NivelComplejidad,
            reporte.Imparticiones);
    }
}

public sealed record HorarioValidadoResponse(
    Guid HorarioId,
    Guid ProgramaId,
    string ProgramaNombre,
    DateTimeOffset FechaValidacion,
    string? Observaciones)
{
    public static HorarioValidadoResponse From(HorarioValidadoReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new HorarioValidadoResponse(
            reporte.HorarioId,
            reporte.ProgramaId,
            reporte.ProgramaNombre,
            reporte.FechaValidacion,
            reporte.Observaciones);
    }
}

public sealed record DistribucionAsignaturaResponse(
    Guid AsignaturaId,
    string AsignaturaNombre,
    int Imparticiones,
    int BloquesDistintos)
{
    public static DistribucionAsignaturaResponse From(DistribucionAsignaturaReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new DistribucionAsignaturaResponse(
            reporte.AsignaturaId,
            reporte.AsignaturaNombre,
            reporte.Imparticiones,
            reporte.BloquesDistintos);
    }
}

public sealed record DistribucionComplejidadResponse(
    NivelComplejidad NivelComplejidad,
    int Imparticiones)
{
    public static DistribucionComplejidadResponse From(DistribucionComplejidadReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new DistribucionComplejidadResponse(reporte.NivelComplejidad, reporte.Imparticiones);
    }
}

public sealed record EquilibrioResponse(
    int HorariosEvaluados,
    int HorariosSinParametros,
    int HorariosConProporcionesCumplidas,
    int HorariosConComplejidadCumplida,
    int HorariosEnEquilibrio,
    bool Equilibrado)
{
    public static EquilibrioResponse From(EquilibrioReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new EquilibrioResponse(
            reporte.HorariosEvaluados,
            reporte.HorariosSinParametros,
            reporte.HorariosConProporcionesCumplidas,
            reporte.HorariosConComplejidadCumplida,
            reporte.HorariosEnEquilibrio,
            reporte.Equilibrado);
    }
}

public sealed record ComparacionProgramaResponse(
    Guid ProgramaId,
    string ProgramaNombre,
    int HorariosConsiderados,
    int Imparticiones,
    IReadOnlyList<DistribucionAsignaturaResponse> PorAsignatura,
    IReadOnlyList<DistribucionComplejidadResponse> PorComplejidad,
    ProporcionesDto PorTipo,
    ProporcionesDto Proporciones,
    decimal? ComplejidadPromedio,
    NivelComplejidad? NivelComplejidad,
    EquilibrioResponse Equilibrio)
{
    public static ComparacionProgramaResponse From(ComparacionProgramaReporte reporte)
    {
        ArgumentNullException.ThrowIfNull(reporte);
        return new ComparacionProgramaResponse(
            reporte.ProgramaId,
            reporte.ProgramaNombre,
            reporte.HorariosConsiderados,
            reporte.Imparticiones,
            reporte.PorAsignatura.Select(DistribucionAsignaturaResponse.From).ToArray(),
            reporte.PorComplejidad.Select(DistribucionComplejidadResponse.From).ToArray(),
            new ProporcionesDto(reporte.Teoria, reporte.Practica, reporte.Laboratorio),
            new ProporcionesDto(
                Porcentaje(reporte.Teoria, reporte.Imparticiones),
                Porcentaje(reporte.Practica, reporte.Imparticiones),
                Porcentaje(reporte.Laboratorio, reporte.Imparticiones)),
            reporte.ComplejidadPromedio,
            reporte.NivelComplejidad,
            EquilibrioResponse.From(reporte.Equilibrio));
    }

    /// <summary>Porcentaje entero de un tipo sobre el total; 0 si no hay imparticiones.</summary>
    private static int Porcentaje(int cantidad, int total) =>
        total == 0 ? 0 : (int)decimal.Round(cantidad * 100m / total, MidpointRounding.AwayFromZero);
}

public sealed record DesempenoComplejidadResponse(NivelComplejidad Nivel, int Imparticiones,
    int EstudiantesEvaluados, int Presentes, int Ausentes, int Tardanzas, int Justificadas,
    int SinRegistro, decimal? TasaAsistencia, decimal? TasaInasistencia)
{
    public static DesempenoComplejidadResponse From(DesempenoComplejidadReporte x) =>
        new(x.Nivel, x.Imparticiones, x.EstudiantesEvaluados, x.Presentes, x.Ausentes, x.Tardanzas,
            x.Justificadas, x.SinRegistro, x.TasaAsistencia, x.TasaInasistencia);
}

public sealed record DesempenoHorarioResponse(Guid ProgramaId, string ProgramaNombre, Guid HorarioId,
    string PeriodoAcademico, IReadOnlyList<DesempenoComplejidadResponse> PorComplejidad)
{
    public static DesempenoHorarioResponse From(DesempenoHorarioReporte x) =>
        new(x.ProgramaId, x.ProgramaNombre, x.HorarioId, x.PeriodoAcademico,
            x.PorComplejidad.Select(DesempenoComplejidadResponse.From).ToArray());
}

public sealed record CorrelacionProgramaResponse(Guid ProgramaId, string ProgramaNombre, string PeriodoAcademico,
    int ImparticionesEvaluadas, int EstudiantesEvaluados, double? CorrelacionPearson,
    IReadOnlyList<DesempenoComplejidadResponse> PorComplejidad)
{
    public static CorrelacionProgramaResponse From(CorrelacionProgramaReporte x) =>
        new(x.ProgramaId, x.ProgramaNombre, x.PeriodoAcademico, x.ImparticionesEvaluadas,
            x.EstudiantesEvaluados, x.CorrelacionPearson, x.PorComplejidad.Select(DesempenoComplejidadResponse.From).ToArray());
}

public sealed record BloqueInasistenciaResponse(Guid ProgramaId, string ProgramaNombre, string PeriodoAcademico,
    Guid BloqueId, string Descripcion, NivelComplejidad NivelComplejidad, Guid CreadorId, string CreadorNombre,
    int Imparticiones, int EstudiantesEvaluados, int Presentes, int Ausentes, int Tardanzas, int Justificadas,
    int SinRegistro, decimal? TasaInasistencia)
{
    public static BloqueInasistenciaResponse From(BloqueConInasistenciaReporte x) => new(x.ProgramaId,
        x.ProgramaNombre, x.PeriodoAcademico, x.BloqueId, x.Descripcion, x.NivelComplejidad,
        x.CreadorId, x.CreadorNombre, x.Imparticiones, x.EstudiantesEvaluados, x.Presentes,
        x.Ausentes, x.Tardanzas, x.Justificadas, x.SinRegistro, x.TasaInasistencia);
}

public sealed record ComparacionSolicitantesResponse(Guid ProgramaId, string ProgramaNombre,
    string PeriodoAcademico, string Grupo, int Solicitantes, int RegistrosSolicitantes,
    decimal? TasaSolicitantes, int RegistrosGrupo, decimal? TasaGrupo, decimal? DiferenciaPuntosPorcentuales)
{
    public static ComparacionSolicitantesResponse From(ComparacionSolicitantesReporte x) => new(x.ProgramaId,
        x.ProgramaNombre, x.PeriodoAcademico, x.Grupo, x.Solicitantes, x.RegistrosSolicitantes,
        x.TasaSolicitantes, x.RegistrosGrupo, x.TasaGrupo, x.DiferenciaPuntosPorcentuales);
}

public sealed record ReportesAsistenciaResponse(
    IReadOnlyList<DesempenoHorarioResponse> DesempenoHorarios,
    IReadOnlyList<CorrelacionProgramaResponse> Correlaciones,
    IReadOnlyList<BloqueInasistenciaResponse> DiezBloquesMayorInasistencia,
    IReadOnlyList<ComparacionSolicitantesResponse> ComparacionSolicitantes)
{
    public static ReportesAsistenciaResponse From(ReportesAsistenciaResultado x) => new(
        x.DesempenoHorarios.Select(DesempenoHorarioResponse.From).ToArray(),
        x.Correlaciones.Select(CorrelacionProgramaResponse.From).ToArray(),
        x.BloquesConInasistencia.Select(BloqueInasistenciaResponse.From).ToArray(),
        x.ComparacionesSolicitantes.Select(ComparacionSolicitantesResponse.From).ToArray());
}
