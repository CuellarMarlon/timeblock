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
