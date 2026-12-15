using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Solicitudes;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Api.Controllers;

/// <summary>
/// Solicitudes de cambio del estudiante de la sesión (M6-19). La gestión y la
/// resolución por los coordinadores corresponden a M6-20.
/// </summary>
[ApiController]
[Authorize(Roles = "estudiante")]
public sealed class SolicitudesCambioController(SolicitudesCambioService solicitudes, IActorActual actor)
    : ControllerBase
{
    [HttpPost("api/solicitudes-cambio")]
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

    [HttpGet("api/solicitudes-cambio/{solicitudId:guid}")]
    [ProducesResponseType<SolicitudCambioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SolicitudCambioResponse>> Obtener(Guid solicitudId, CancellationToken ct) =>
        Ok(SolicitudCambioResponse.From(await solicitudes.ObtenerAsync(solicitudId, actor.PersonaId, ct)));

    /// <summary>Elige, añade o cambia el coordinador de apoyo de una solicitud activa.</summary>
    [HttpPut("api/solicitudes-cambio/{solicitudId:guid}/apoyo")]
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
