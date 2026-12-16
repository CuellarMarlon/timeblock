namespace Timeblock.Domain.Solicitudes;

/// <summary>Dominio <c>estadoSolicitud</c> de SOLICITUD_CAMBIO (§7.1 del diseño).</summary>
public enum EstadoSolicitud
{
    Pendiente,
    EnRevision,
    Aprobada,
    Rechazada,
    Cancelada,
}
