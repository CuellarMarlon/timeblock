using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Disponibilidad;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/disponibilidad")]
public sealed class DisponibilidadController(DisponibilidadService disponibilidad) : ControllerBase
{
    [HttpGet("aulas")]
    public async Task<ActionResult<PagedResult<AulaDisponible>>> Aulas(
        [FromQuery] DateOnly? fecha, [FromQuery] TimeOnly? horaInicio, [FromQuery] TimeOnly? horaFin,
        [FromQuery] string? edificio, [FromQuery] string? estado, [FromQuery] int? page, [FromQuery] int? pageSize,
        CancellationToken ct) => Ok(await disponibilidad.AulasAsync(fecha, horaInicio, horaFin, edificio, estado, page, pageSize, ct));

    [HttpGet("horarios")]
    public async Task<ActionResult<PagedResult<HorarioDisponible>>> Horarios(
        [FromQuery] DateOnly? fecha, [FromQuery] TimeOnly? horaInicio, [FromQuery] TimeOnly? horaFin,
        [FromQuery] Guid? programaId, [FromQuery] int? page, [FromQuery] int? pageSize,
        CancellationToken ct) => Ok(await disponibilidad.HorariosAsync(fecha, horaInicio, horaFin, programaId, page, pageSize, ct));
}
