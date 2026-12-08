namespace Timeblock.Domain.Horarios;

public enum EstadoHorario
{
    Generado,
    PendienteValidacion,
    Validado,
    EnRevision,
    Aprobado,
    RequiereRegeneracion,
    Rechazado,
    Cancelado
}
