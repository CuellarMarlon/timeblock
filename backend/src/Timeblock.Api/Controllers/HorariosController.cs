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
    /// <summary>Genera un horario nuevo para el semestre con los criterios indicados.</summary>
    [HttpPost("generar")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<HorarioResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HorarioResponse>> Generar(
        GenerarHorarioRequest request,
        CancellationToken ct)
    {
        if (request.CoordinadorId != actor.PersonaId) return Forbid();
        HorarioResponse creado = HorarioResponse.FromDetalle(
            await horarios.GenerarAsync(HorariosRequestMapper.ToCommand(request), ct));

        return CreatedAtAction(nameof(Obtener), new { horarioId = creado.Id }, creado);
    }

    /// <summary>Vuelve a generar el mismo horario con nuevos criterios y candidatos.</summary>
    [HttpPost("{horarioId:guid}/regenerar")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<HorarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<HorarioResponse>> Regenerar(
        Guid horarioId,
        DatosGeneracionRequest request,
        CancellationToken ct)
    {
        if (request.CoordinadorId != actor.PersonaId) return Forbid();
        return Ok(HorarioResponse.FromDetalle(
            await horarios.RegenerarAsync(HorariosRequestMapper.ToCommand(horarioId, request), ct)));
    }

    /// <summary>Sustituye la programación de un horario generado si cumple las reglas de edición.</summary>
    [HttpPut("{horarioId:guid}/imparticiones")]
    [Authorize(Roles = "coordinador")]
    [ProducesResponseType<HorarioResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<HorarioResponse>> Corregir(
        Guid horarioId,
        CorregirProgramacionRequest request,
        CancellationToken ct) =>
        Ok(HorarioResponse.FromDetalle(await horarios.CorregirAsync(
            HorariosRequestMapper.ToCommand(horarioId, actor.PersonaId, request), ct)));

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
