using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Bloques;
using Timeblock.Api.Contracts.Common;
using Timeblock.Application.Bloques;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Bloques;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "coordinador")]
[Route("api/bloques")]
public sealed class BloquesController(BloquesService bloques, IActorActual actor) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<BloqueResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BloqueResponse>> Crear(
        CrearBloqueRequest request,
        CancellationToken ct)
    {
        if (request.CoordinadorId != actor.PersonaId)
            return Forbid();
        foreach (Guid programaId in (request.ProgramasIds ?? []).Distinct())
        {
            if (!await actor.AtiendeProgramaAsync(programaId, ct)) return Forbid();
        }

        BloqueResponse creado = BloqueResponse.FromDomain(
            await bloques.CrearAsync(BloquesRequestMapper.ToCommand(request), ct));

        return CreatedAtAction(nameof(Obtener), new { bloqueId = creado.Id }, creado);
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<BloqueResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<BloqueResponse>>> Listar(
        [FromQuery] Guid? programaId,
        [FromQuery] Guid? asignaturaId,
        [FromQuery] Guid? coordinadorId,
        [FromQuery] TipoActividad? tipoActividad,
        [FromQuery] NivelComplejidad? nivelComplejidad,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        if (programaId is { } programa && !await actor.AtiendeProgramaAsync(programa, ct))
            return Forbid();
        var filtro = new BloqueFilter(
            programaId,
            asignaturaId,
            coordinadorId,
            tipoActividad,
            nivelComplejidad,
            actor.PersonaId,
            actor.FechaUtc);

        PagedResult<BloqueContenido> resultado =
            await bloques.ListarAsync(filtro, page, pageSize, ct);

        return Ok(resultado.Map(BloqueResponse.FromDomain));
    }

    [HttpGet("{bloqueId:guid}")]
    [ProducesResponseType<BloqueResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BloqueResponse>> Obtener(Guid bloqueId, CancellationToken ct)
    {
        BloqueContenido bloque = await bloques.ObtenerAsync(bloqueId, ct);
        if (!await PuedeConsultarAsync(bloque, ct)) return Forbid();
        return Ok(BloqueResponse.FromDomain(bloque));
    }

    [HttpPut("{bloqueId:guid}")]
    [ProducesResponseType<BloqueResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BloqueResponse>> Actualizar(
        Guid bloqueId,
        ActualizarBloqueRequest request,
        CancellationToken ct)
    {
        if (!await EsCreadorAsync(bloqueId, ct)) return Forbid();
        return Ok(BloqueResponse.FromDomain(await bloques.ActualizarAsync(
            bloqueId, BloquesRequestMapper.ToCommand(request), ct)));
    }

    [HttpPut("{bloqueId:guid}/programas/{programaId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AsociarPrograma(
        Guid bloqueId,
        Guid programaId,
        CancellationToken ct)
    {
        if (!await EsCreadorAsync(bloqueId, ct) || !await actor.AtiendeProgramaAsync(programaId, ct))
            return Forbid();
        await bloques.AsociarProgramaAsync(bloqueId, programaId, ct);
        return NoContent();
    }
    [HttpPut("{bloqueId:guid}/estado")]
    [ProducesResponseType<BloqueResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BloqueResponse>> CambiarEstado(Guid bloqueId, ActualizarEstadoRequest request, CancellationToken ct)
    {
        if (!await EsCreadorAsync(bloqueId, ct)) return Forbid();
        return Ok(BloqueResponse.FromDomain(await bloques.CambiarEstadoAsync(bloqueId, request.Activo, ct)));
    }

    [HttpDelete("{bloqueId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Eliminar(Guid bloqueId, CancellationToken ct)
    {
        if (!await EsCreadorAsync(bloqueId, ct)) return Forbid();
        await bloques.EliminarAsync(bloqueId, ct);
        return NoContent();
    }

    [HttpDelete("{bloqueId:guid}/programas/{programaId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DesasociarPrograma(Guid bloqueId, Guid programaId, CancellationToken ct)
    {
        if (!await EsCreadorAsync(bloqueId, ct) || !await actor.AtiendeProgramaAsync(programaId, ct))
            return Forbid();
        await bloques.DesasociarProgramaAsync(bloqueId, programaId, ct);
        return NoContent();
    }

    private async Task<bool> EsCreadorAsync(Guid bloqueId, CancellationToken ct) =>
        (await bloques.ObtenerAsync(bloqueId, ct)).CoordinadorCreadorId == actor.PersonaId;

    private async Task<bool> PuedeConsultarAsync(BloqueContenido bloque, CancellationToken ct)
    {
        if (bloque.CoordinadorCreadorId == actor.PersonaId) return true;
        foreach (var programa in bloque.Programas)
        {
            if (await actor.AtiendeProgramaAsync(programa.ProgramaId, ct)) return true;
        }
        return false;
    }
}
