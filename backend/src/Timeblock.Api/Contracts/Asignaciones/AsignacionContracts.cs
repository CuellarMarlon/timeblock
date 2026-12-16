using Timeblock.Application.Asignaciones;
using Timeblock.Domain.Asignaciones;

namespace Timeblock.Api.Contracts.Asignaciones;

/// <summary>
/// El servidor fija la fecha de asignación. El <c>coordinadorId</c> identifica
/// la atribución funcional mientras no haya autenticación.
/// </summary>
public sealed record AsignarHorarioRequest
{
    public required Guid CoordinadorId { get; init; }

    public required IReadOnlyList<Guid> EstudiantesIds { get; init; }
}

public sealed record CerrarAsignacionRequest
{
    public required Guid CoordinadorId { get; init; }
}

public sealed record AsignacionResponse(
    Guid EstudianteId,
    Guid HorarioId,
    Guid ProgramaId,
    string PeriodoAcademico,
    DateTimeOffset FechaAsignacion,
    DateTimeOffset? FechaFinAsignacion,
    bool Vigente,
    string? ProgramaNombre = null)
{
    public static AsignacionResponse From(AsignacionDetalle detalle, DateTimeOffset ahora) =>
        From(detalle.Asignacion, detalle.ProgramaId, detalle.PeriodoAcademico, ahora) with { ProgramaNombre = detalle.ProgramaNombre };

    public static AsignacionResponse From(
        AsignacionHorario asignacion,
        Guid programaId,
        string periodoAcademico,
        DateTimeOffset ahora) =>
        new(
            asignacion.EstudianteId,
            asignacion.HorarioId,
            programaId,
            periodoAcademico,
            asignacion.FechaAsignacion,
            asignacion.FechaFinAsignacion,
            asignacion.EstaVigenteEn(ahora));
}

public sealed record ResultadoAsignacionResponse(
    Guid EstudianteId,
    bool Asignado,
    DateTimeOffset? FechaAsignacion,
    string? Motivo)
{
    public static ResultadoAsignacionResponse From(ResultadoAsignacion resultado) =>
        new(
            resultado.EstudianteId,
            resultado.Asignada,
            resultado.Asignacion?.FechaAsignacion,
            resultado.Motivo);
}

public sealed record AsignarHorarioResponse(
    int Asignados,
    int Rechazados,
    IReadOnlyList<ResultadoAsignacionResponse> Resultados)
{
    public static AsignarHorarioResponse From(IReadOnlyList<ResultadoAsignacion> resultados)
    {
        int asignados = resultados.Count(resultado => resultado.Asignada);
        return new(
            asignados,
            resultados.Count - asignados,
            resultados.Select(ResultadoAsignacionResponse.From).ToList());
    }
}
