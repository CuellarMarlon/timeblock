using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Solicitudes;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Api.Controllers;

/// <summary>
/// Solicitudes de cambio: creación y consulta por el estudiante de la sesión
/// (M6-19) y gestión, resolución y cancelación por los coordinadores
/// habilitados (M6-20). La persona que actúa es siempre la de la sesión.
/// </summary>
[ApiController]
[Authorize(Roles = "estudiante,coordinador")]
public sealed class SolicitudesCambioController(
    SolicitudesCambioService solicitudes,
    GestionSolicitudesCambioService gestion,
    IActorActual actor)
    : ControllerBase
{
    [HttpPost("api/solicitudes-cambio")]
    [Authorize(Roles = "estudiante")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SolicitudCambioResponse>> Crear(
        CrearSolicitudCambioRequest request,
        CancellationToken ct)
    {
        SolicitudCambioDetalle creada = await solicitudes.CrearAsync(
            new CrearSolicitudCambioCommand(
                actor.PersonaId, request.HorarioOriginalId, request.Motivo, request.CoordinadorApoyoId),
            ct);

        return CreatedAtAction(
            nameof(Obtener),
            new { solicitudId = creada.Solicitud.Id },
            SolicitudCambioResponse.From(creada));
    }

    [HttpGet("api/solicitudes-cambio")]
    [Authorize(Roles = "estudiante")]
    [ProducesResponseType<PagedResult<SolicitudCambioResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<SolicitudCambioResponse>>> Listar(
        [FromQuery] EstadoSolicitud? estado,
        [FromQuery] Guid? horarioOriginalId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        PagedResult<SolicitudCambioDetalle> resultado = await solicitudes.ListarPorEstudianteAsync(
            actor.PersonaId, estado, horarioOriginalId, page, pageSize, ct);
        return Ok(resultado.Map(SolicitudCambioResponse.From));
    }

    /// <summary>
    /// Bandeja del coordinador: solicitudes de sus estudiantes asignados y
    /// aquellas en las que es el apoyo, de los programas que atiende hoy.
    /// </summary>
    [HttpGet("api/solicitudes-cambio/bandeja")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<PagedResult<SolicitudCambioResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<SolicitudCambioResponse>>> ListarBandeja(
        [FromQuery] EstadoSolicitud? estado,
        [FromQuery] Guid? horarioOriginalId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        PagedResult<SolicitudCambioDetalle> resultado = await gestion.ListarBandejaAsync(
            actor.PersonaId, estado, horarioOriginalId, page, pageSize, ct);
        return Ok(resultado.Map(SolicitudCambioResponse.From));
    }

    /// <summary>La consultan el estudiante dueño y los coordinadores habilitados para gestionarla.</summary>
    [HttpGet("api/solicitudes-cambio/{solicitudId:guid}")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SolicitudCambioResponse>> Obtener(Guid solicitudId, CancellationToken ct) =>
        Ok(SolicitudCambioResponse.From(await gestion.ObtenerAsync(
            solicitudId, actor.PersonaId, User.IsInRole("estudiante"), User.IsInRole("coordinador"), ct)));

    /// <summary>Un coordinador habilitado empieza a gestionar una solicitud pendiente.</summary>
    [HttpPost("api/solicitudes-cambio/{solicitudId:guid}/revision")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SolicitudCambioResponse>> PonerEnRevision(
        Guid solicitudId,
        CancellationToken ct) =>
        Ok(SolicitudCambioResponse.From(await gestion.PonerEnRevisionAsync(solicitudId, actor.PersonaId, ct)));

    /// <summary>
    /// Aprueba el cambio: cierra la asignación al horario original y crea la
    /// del horario nuevo en la misma transacción (RII07).
    /// </summary>
    [HttpPost("api/solicitudes-cambio/{solicitudId:guid}/aprobacion")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SolicitudCambioResponse>> Aprobar(
        Guid solicitudId,
        AprobarSolicitudRequest request,
        CancellationToken ct)
    {
        SolicitudCambioDetalle aprobada = await gestion.AprobarAsync(
            solicitudId,
            new AprobarSolicitudCommand(actor.PersonaId, request.HorarioNuevoId, request.Resultado),
            ct);
        return Ok(SolicitudCambioResponse.From(aprobada));
    }

    [HttpPost("api/solicitudes-cambio/{solicitudId:guid}/rechazo")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SolicitudCambioResponse>> Rechazar(
        Guid solicitudId,
        RechazarSolicitudRequest request,
        CancellationToken ct)
    {
        SolicitudCambioDetalle rechazada = await gestion.RechazarAsync(
            solicitudId, new RechazarSolicitudCommand(actor.PersonaId, request.Resultado), ct);
        return Ok(SolicitudCambioResponse.From(rechazada));
    }

    /// <summary>
    /// Cancela una solicitud activa. El cuerpo es opcional para el estudiante;
    /// un coordinador debe indicar el motivo.
    /// </summary>
    [HttpPost("api/solicitudes-cambio/{solicitudId:guid}/cancelacion")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SolicitudCambioResponse>> Cancelar(
        Guid solicitudId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelarSolicitudRequest? request,
        CancellationToken ct)
    {
        SolicitudCambioDetalle cancelada = await gestion.CancelarAsync(
            solicitudId,
            new CancelarSolicitudCommand(
                actor.PersonaId, User.IsInRole("estudiante"), User.IsInRole("coordinador"), request?.Motivo),
            ct);
        return Ok(SolicitudCambioResponse.From(cancelada));
    }

    /// <summary>Elige, añade o cambia el coordinador de apoyo de una solicitud activa.</summary>
    [HttpPut("api/solicitudes-cambio/{solicitudId:guid}/apoyo")]
    [Authorize(Roles = "estudiante")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SolicitudCambioResponse>> CambiarApoyo(
        Guid solicitudId,
        CambiarApoyoRequest request,
        CancellationToken ct)
    {
        SolicitudCambioDetalle actualizada = await solicitudes.CambiarApoyoAsync(
            solicitudId, new CambiarApoyoCommand(actor.PersonaId, request.CoordinadorApoyoId), ct);
        return Ok(SolicitudCambioResponse.From(actualizada));
    }

    /// <summary>
    /// Coordinadores que pueden dar apoyo en una solicitud sobre el horario,
    /// con los datos justos para identificarlos.
    /// </summary>
    [HttpGet("api/horarios/{horarioId:guid}/coordinadores-apoyo")]
    [Authorize(Roles = "estudiante")]
    [ProducesResponseType<IReadOnlyList<CoordinadorApoyoResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<CoordinadorApoyoResponse>>> ListarCoordinadoresApoyo(
        Guid horarioId,
        CancellationToken ct)
    {
        IReadOnlyList<CoordinadorApoyo> coordinadores =
            await solicitudes.ListarCoordinadoresApoyoAsync(horarioId, actor.PersonaId, ct);
        return Ok(coordinadores.Select(CoordinadorApoyoResponse.From).ToList());
    }
}
