using Timeblock.Domain.Common;

namespace Timeblock.Domain.Horarios;

/// <summary>Validación y autorización concreta que la permitió.</summary>
public sealed class ValidacionHorario
{
    private ValidacionHorario(Guid id, Guid horarioId, Guid programaId, Guid coordinadorId,
        DateOnly fechaInicioAutorizacion, DateTimeOffset fechaValidacion, string? observaciones)
    {
        Id = Guard.IdValido(id, "validacionId");
        HorarioId = Guard.IdValido(horarioId, "horarioId");
        ProgramaId = Guard.IdValido(programaId, "programaId");
        CoordinadorId = Guard.IdValido(coordinadorId, "coordinadorId");
        FechaInicioAutorizacion = fechaInicioAutorizacion;
        FechaValidacion = PrecisionTemporal.EnMicrosegundosUtc(fechaValidacion);
        Observaciones = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
    }

    public Guid Id { get; }
    public Guid HorarioId { get; }
    public Guid ProgramaId { get; }
    public Guid CoordinadorId { get; }
    public DateOnly FechaInicioAutorizacion { get; }
    public DateTimeOffset FechaValidacion { get; }
    public string? Observaciones { get; }

    public static ValidacionHorario Crear(Guid id, Guid horarioId, Guid programaId, Guid coordinadorId,
        DateOnly fechaInicioAutorizacion, DateTimeOffset fechaValidacion, string? observaciones) =>
        new(id, horarioId, programaId, coordinadorId, fechaInicioAutorizacion, fechaValidacion, observaciones);
}
