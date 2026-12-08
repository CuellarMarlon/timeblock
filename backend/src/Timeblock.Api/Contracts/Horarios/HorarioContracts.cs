using Timeblock.Application.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Contracts.Horarios;

/// <summary>Día (<c>lunes</c> a <c>sabado</c>, sin tildes) y horas <c>HH:mm</c> o <c>HH:mm:ss</c>.</summary>
public sealed record FranjaRequest
{
    public required string DiaSemana { get; init; }

    public required string HoraInicio { get; init; }

    public required string HoraFin { get; init; }
}

/// <summary>Porcentajes enteros entre 0 y 100 que suman 100.</summary>
public sealed record ProporcionesDto(int Teoria, int Practica, int Laboratorio);

/// <summary>
/// Criterios de generación o regeneración. <c>bloqueIds</c> está en orden de
/// prioridad y no se conserva. El estado, la fecha de creación y la autorización
/// los determina el servidor.
/// </summary>
public record DatosGeneracionRequest
{
    public required Guid CoordinadorId { get; init; }

    public required DateOnly FechaInicio { get; init; }

    public required DateOnly FechaFin { get; init; }

    public required IReadOnlyList<FranjaRequest> Franjas { get; init; }

    public required IReadOnlyList<Guid> BloqueIds { get; init; }

    public required int CantidadImparticiones { get; init; }

    public required ProporcionesDto Proporciones { get; init; }

    public required int CoberturaMinima { get; init; }

    public required NivelComplejidad NivelComplejidad { get; init; }
}

public sealed record GenerarHorarioRequest : DatosGeneracionRequest
{
    public required Guid ProgramaId { get; init; }
}

public sealed record ImparticionRequest
{
    public required Guid BloqueId { get; init; }

    public required DateOnly Fecha { get; init; }

    public required TimeOnly HoraInicio { get; init; }

    public required TimeOnly HoraFin { get; init; }

    public required Guid AulaId { get; init; }
}

/// <summary>Programación completa corregida; sustituye a la anterior si es válida.</summary>
public sealed record CorregirProgramacionRequest
{
    public required IReadOnlyList<ImparticionRequest> Imparticiones { get; init; }
}

public sealed record BloqueEnHorarioResponse(
    Guid BloqueId,
    string Descripcion,
    Guid AsignaturaId,
    TipoActividad TipoActividad,
    NivelComplejidad NivelComplejidad,
    DateOnly Fecha,
    TimeOnly? HoraInicio,
    TimeOnly? HoraFin,
    string? PeriodoImp,
    Guid? AulaId,
    bool BloqueActivo);

public sealed record ParametrosResponse(
    int CantidadImparticiones,
    ProporcionesDto Proporciones,
    int CoberturaMinima,
    NivelComplejidad NivelComplejidad);

public sealed record CoberturaResponse(
    Guid AsignaturaId, int BloquesSeleccionados, int BloquesRequeridos, int BloquesUtilizados);

/// <param name="Cobertura">Solo en la respuesta de generar y regenerar.</param>
/// <param name="OptimizacionCompleta">Solo al generar o regenerar; falso si no se comprobó que sea la mejor programación.</param>
public sealed record ResumenResponse(
    int Imparticiones,
    int BloquesDistintos,
    ProporcionesDto PorTipo,
    decimal ComplejidadPromedio,
    NivelComplejidad NivelComplejidad,
    IReadOnlyList<CoberturaResponse>? Cobertura,
    bool? OptimizacionCompleta);

public sealed record HorarioResponse(
    Guid Id,
    Guid ProgramaId,
    string PeriodoAcademico,
    Guid CoordinadorId,
    DateOnly FechaInicioAutorizacion,
    DateTimeOffset FechaCreacion,
    EstadoHorario Estado,
    int CantTotalBloques,
    ParametrosResponse? Parametros,
    ResumenResponse? Resumen,
    IReadOnlyList<BloqueEnHorarioResponse> Bloques,
    Guid? RevisionOrigenId = null)
{
    public static HorarioResponse FromDetalle(HorarioDetalle detalle)
    {
        ArgumentNullException.ThrowIfNull(detalle);

        Horario horario = detalle.Horario;
        ParametrosResponse? parametros =
            horario.CantidadImparticionesSolicitada is { } cantidad &&
            horario.ProporcionTeoria is { } teoria && horario.ProporcionPractica is { } practica &&
            horario.ProporcionLaboratorio is { } laboratorio && horario.CoberturaSolicitada is { } cobertura &&
            horario.ComplejidadSolicitada is { } complejidad
                ? new ParametrosResponse(
                    cantidad, new ProporcionesDto(Porcentaje(teoria), Porcentaje(practica), Porcentaje(laboratorio)),
                    Porcentaje(cobertura), complejidad)
                : null;

        ResumenResponse? resumen = detalle.Resumen is { } r
            ? new ResumenResponse(
                r.Imparticiones, r.BloquesDistintos, new ProporcionesDto(r.Teoria, r.Practica, r.Laboratorio),
                r.ComplejidadPromedio, r.NivelComplejidad,
                r.Cobertura?.Select(c => new CoberturaResponse(
                    c.AsignaturaId, c.BloquesSeleccionados, c.BloquesRequeridos, c.BloquesUtilizados)).ToArray(),
                detalle.OptimizacionCompleta)
            : null;

        return new HorarioResponse(
            horario.Id,
            horario.ProgramaId,
            horario.PeriodoAcademico,
            horario.CoordinadorId,
            horario.FechaInicioAutorizacion,
            horario.FechaCreacion,
            horario.Estado,
            detalle.CantTotalBloques,
            parametros,
            resumen,
            detalle.Bloques
                .Select(item => new BloqueEnHorarioResponse(
                    item.Bloque.Id,
                    item.Bloque.Descripcion,
                    item.Bloque.AsignaturaId,
                    item.Bloque.TipoActividad,
                    item.Bloque.NivelComplejidad,
                    item.Asociacion.Fecha,
                    item.Asociacion.HoraInicio,
                    item.Asociacion.HoraFin,
                    item.Asociacion.PeriodoImp,
                    item.Asociacion.AulaId,
                    item.Bloque.Activo))
                .ToArray(),
            horario.RevisionOrigenId);
    }

    private static int Porcentaje(decimal fraccion) => (int)decimal.Round(fraccion * 100m, MidpointRounding.AwayFromZero);
}
