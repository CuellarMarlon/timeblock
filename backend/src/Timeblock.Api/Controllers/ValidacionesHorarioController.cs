using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/horarios/{horarioId:guid}")]
public sealed class ValidacionesHorarioController(ValidacionHorarioService servicio, HorariosService horarios, IActorActual actor) : ControllerBase
{
    [HttpPost("enviar-validacion")]
    [Authorize(Roles = "coordinador")]
    public async Task<IActionResult> Enviar(Guid horarioId, CancellationToken ct)
    {
        await servicio.CambiarEstadoAsync(horarioId, actor.PersonaId, AccionHorario.Enviar, ct);
        return NoContent();
    }

    [HttpPost("devolver-correccion")]
    [Authorize(Roles = "coordinador")]
    public async Task<IActionResult> Devolver(Guid horarioId, CancellationToken ct)
    {
        await servicio.CambiarEstadoAsync(horarioId, actor.PersonaId, AccionHorario.Devolver, ct);
        return NoContent();
    }

    [HttpPost("cancelar")]
    [Authorize(Roles = "coordinador")]
    public async Task<IActionResult> Cancelar(Guid horarioId, CancellationToken ct)
    {
        await servicio.CambiarEstadoAsync(horarioId, actor.PersonaId, AccionHorario.Cancelar, ct);
        return NoContent();
    }

    [HttpPost("validar")]
    [Authorize(Roles = "coordinador")]
    public async Task<ActionResult<ValidacionHorario>> Validar(Guid horarioId, ValidarHorarioRequest request, CancellationToken ct) =>
        Ok(await servicio.ValidarAsync(horarioId, actor.PersonaId, request.Observaciones, ct));

    [HttpGet("validacion")]
    [Authorize(Roles = "coordinador,jefeDepartamento")]
    public async Task<ActionResult<ValidacionHorario>> Obtener(Guid horarioId, CancellationToken ct)
    {
        HorarioDetalle detalle = await horarios.ObtenerAsync(horarioId, ct);
        if (User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento") &&
            !await actor.AtiendeProgramaAsync(detalle.Horario.ProgramaId, ct)) return Forbid();
        return Ok(await servicio.ObtenerAsync(horarioId, ct));
    }
}

public sealed record ValidarHorarioRequest(string? Observaciones);
