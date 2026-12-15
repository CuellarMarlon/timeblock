namespace Timeblock.Domain.Horarios;

/// <summary>
/// Dominio <c>estadoHorario</c> del diseño (§7.1). El flujo permitido está en las
/// reglas de negocio de M6, sección 3.
/// </summary>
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
