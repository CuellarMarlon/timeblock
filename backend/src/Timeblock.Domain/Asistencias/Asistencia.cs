using Timeblock.Domain.Common;

namespace Timeblock.Domain.Asistencias;

public enum EstadoAsistencia { Presente, Ausente, Tardanza, AusenciaJustificada }

/// <summary>Registro explícito de asistencia; si no existe no se presume ausencia.</summary>
public sealed class Asistencia
{
    private Asistencia(Guid estudianteId, Guid horarioId, Guid bloqueId, DateOnly fecha,
        EstadoAsistencia estado, DateTimeOffset fechaRegistro)
    {
        EstudianteId = Guard.IdValido(estudianteId, "estudianteId");
        HorarioId = Guard.IdValido(horarioId, "horarioId");
        BloqueId = Guard.IdValido(bloqueId, "bloqueId");
        Fecha = fecha;
        Actualizar(estado, fechaRegistro);
    }

    public Guid EstudianteId { get; }
    public Guid HorarioId { get; }
    public Guid BloqueId { get; }
    public DateOnly Fecha { get; }
    public EstadoAsistencia Estado { get; private set; }
    public DateTimeOffset FechaRegistro { get; private set; }

    public static Asistencia Crear(Guid estudianteId, Guid horarioId, Guid bloqueId, DateOnly fecha,
        EstadoAsistencia estado, DateTimeOffset fechaRegistro) =>
        new(estudianteId, horarioId, bloqueId, fecha, estado, fechaRegistro);

    public void Actualizar(EstadoAsistencia estado, DateTimeOffset ahora)
    {
        Estado = Guard.EnumValido(estado, "estadoAsistencia");
        FechaRegistro = PrecisionTemporal.EnMicrosegundosUtc(ahora);
    }
}
