using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Api.Contracts.Horarios;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "coordinador,jefeDepartamento")]
[Route("api/horarios")]
public sealed class HorariosController(HorariosService horarios, IActorActual actor) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<HorarioResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<HorarioResponse>> Crear(
        CrearHorarioRequest request,
        CancellationToken ct)
    {
        if (request.CoordinadorId != actor.PersonaId) return Forbid();
        HorarioResponse creado = HorarioResponse.FromDetalle(
            await horarios.CrearAsync(HorariosRequestMapper.ToCommand(request), ct));

        return CreatedAtAction(nameof(Obtener), new { horarioId = creado.Id }, creado);
    }

    [HttpGet]
    [ProducesResponseType<PagedResult<HorarioResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<HorarioResponse>>> Listar(
        [FromQuery] Guid? programaId,
        [FromQuery] string? periodoAcademico,
        [FromQuery] EstadoHorario? estado,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        bool coordinador = User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento");
        if (coordinador && programaId is { } programa && !await actor.AtiendeProgramaAsync(programa, ct))
            return Forbid();
        PagedResult<HorarioDetalle> resultado = await horarios.ListarAsync(
            new HorarioFilter(programaId, periodoAcademico, estado,
                coordinador ? actor.PersonaId : null, coordinador ? actor.FechaUtc : null),
            page,
            pageSize,
            ct);

        return Ok(resultado.Map(HorarioResponse.FromDetalle));
    }

    [HttpGet("{horarioId:guid}")]
    [ProducesResponseType<HorarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<HorarioResponse>> Obtener(Guid horarioId, CancellationToken ct)
    {
        HorarioDetalle detalle = await horarios.ObtenerAsync(horarioId, ct);
        if (User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento") &&
            !await actor.AtiendeProgramaAsync(detalle.Horario.ProgramaId, ct))
            return Forbid();
        return Ok(HorarioResponse.FromDetalle(detalle));
    }
}
