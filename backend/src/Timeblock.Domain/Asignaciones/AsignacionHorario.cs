using Timeblock.Domain.Common;

namespace Timeblock.Domain.Asignaciones;

/// <summary>
/// Asignación de un horario a un estudiante (HORARIO_ESTUDIANTE, RI21). Se
/// identifica por estudiante, horario y fecha de asignación, así que un mismo
/// horario puede volver a asignarse tras cerrar la asignación anterior.
/// </summary>
/// <remarks>
/// La vigencia es el intervalo semiabierto <c>[FechaAsignacion,
/// FechaFinAsignacion)</c>, en UTC; sin fecha de fin sigue abierta. Cerrar una
/// asignación y crear otra en el mismo instante no se solapa, como exige un
/// cambio de horario aprobado (RII07). Las marcas se guardan con precisión de
/// microsegundos, la de PostgreSQL.
/// </remarks>
public sealed class AsignacionHorario
{
    private AsignacionHorario(Guid estudianteId, Guid horarioId, DateTimeOffset fechaAsignacion)
    {
        EstudianteId = estudianteId;
        HorarioId = horarioId;
        FechaAsignacion = fechaAsignacion;
    }

    public Guid EstudianteId { get; private set; }

    public Guid HorarioId { get; private set; }

    public DateTimeOffset FechaAsignacion { get; private set; }

    public DateTimeOffset? FechaFinAsignacion { get; private set; }

    public bool EstaAbierta => FechaFinAsignacion is null;

    private bool EsVacia => FechaFinAsignacion == FechaAsignacion;

    public static AsignacionHorario Crear(Guid estudianteId, Guid horarioId, DateTimeOffset ahora) =>
        new(
            Guard.IdValido(estudianteId, "estudianteId"),
            Guard.IdValido(horarioId, "horarioId"),
            Normalizar(ahora));

    /// <summary>Indica si la asignación está vigente en el instante dado.</summary>
    public bool EstaVigenteEn(DateTimeOffset instante) =>
        FechaAsignacion <= instante && (FechaFinAsignacion is null || instante < FechaFinAsignacion);

    /// <summary>
    /// Indica si la asignación está vigente en algún momento del día UTC
    /// indicado, como pide RII05 para una fecha de impartición. El día del
    /// cambio están vigentes la anterior y la nueva. RII06 se comprueba con el
    /// instante de la solicitud (<see cref="EstaVigenteEn"/>).
    /// </summary>
    public bool EstaVigenteEnFecha(DateOnly fecha)
    {
        DateTimeOffset inicioDia = new(fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        return FechaAsignacion < inicioDia.AddDays(1)
            && (FechaFinAsignacion is null || FechaFinAsignacion > inicioDia);
    }

    /// <summary>
    /// Indica si las vigencias de dos asignaciones tienen algún instante en
    /// común. Una vigencia vacía, cerrada en su mismo inicio, no se solapa con
    /// ninguna, como un rango vacío en PostgreSQL.
    /// </summary>
    public bool SeSolapaCon(AsignacionHorario otra)
    {
        ArgumentNullException.ThrowIfNull(otra);

        return !EsVacia && !otra.EsVacia
            && (otra.FechaFinAsignacion is null || FechaAsignacion < otra.FechaFinAsignacion)
            && (FechaFinAsignacion is null || otra.FechaAsignacion < FechaFinAsignacion);
    }

    /// <summary>
    /// Cierra la asignación en el instante dado, sin borrarla. No se puede
    /// cerrar dos veces ni antes de que empiece.
    /// </summary>
    public void Cerrar(DateTimeOffset ahora)
    {
        if (!EstaAbierta)
        {
            throw new DomainException("La asignación ya está cerrada.", TipoErrorDominio.Conflicto);
        }

        DateTimeOffset fin = Normalizar(ahora);
        if (fin < FechaAsignacion)
        {
            throw new DomainException(
                "La asignación no puede cerrarse antes de su fecha de asignación.",
                TipoErrorDominio.Conflicto);
        }

        FechaFinAsignacion = fin;
    }

    /// <summary>UTC y sin fracciones por debajo del microsegundo.</summary>
    private static DateTimeOffset Normalizar(DateTimeOffset instante)
    {
        DateTimeOffset utc = instante.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - (utc.Ticks % 10), TimeSpan.Zero);
    }
}
