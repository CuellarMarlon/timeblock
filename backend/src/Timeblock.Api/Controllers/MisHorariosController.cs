using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Aulas;
using Timeblock.Application.Catalogo;
using Timeblock.Application.Horarios;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "estudiante")]
[Route("api/mis-horarios")]
public sealed class MisHorariosController(
    IActorActual actor,
    AsignacionesService asignaciones,
    HorariosService horarios,
    CatalogoService catalogo,
    AulasService aulas) : ControllerBase
{
    [HttpGet("{horarioId:guid}")]
    public async Task<ActionResult<MiHorarioResponse>> Obtener(Guid horarioId, CancellationToken ct)
    {
        // Comprobar antes de leer detalles evita revelar horarios no asignados.
        if (!await asignaciones.TieneAsignacionAsync(actor.PersonaId, horarioId, ct)) return Forbid();

        HorarioDetalle detalle = await horarios.ObtenerAsync(horarioId, ct);
        string programa = (await catalogo.ObtenerProgramaAsync(detalle.Horario.ProgramaId, ct)).Nombre;
        var asignaturas = new Dictionary<Guid, string>();
        var edificios = new Dictionary<Guid, string>();
        var clases = new List<MiImparticionResponse>();
        foreach (var bloque in detalle.Bloques)
        {
            Guid asignaturaId = bloque.Bloque.AsignaturaId;
            if (!asignaturas.TryGetValue(asignaturaId, out string? asignatura))
            {
                asignatura = (await catalogo.ObtenerAsignaturaAsync(asignaturaId, ct)).Nombre;
                asignaturas.Add(asignaturaId, asignatura);
            }
            Guid? aulaId = bloque.Asociacion.AulaId;
            string? edificio = null;
            if (aulaId is { } id && !edificios.TryGetValue(id, out edificio))
            {
                edificio = (await aulas.ObtenerAsync(id, ct)).Edificio;
                edificios.Add(id, edificio);
            }
            clases.Add(new MiImparticionResponse(
                bloque.Bloque.Descripcion, asignatura, bloque.Asociacion.Fecha,
                bloque.Asociacion.HoraInicio, bloque.Asociacion.HoraFin, aulaId, edificio));
        }

        return Ok(new MiHorarioResponse(detalle.Horario.Id, programa, detalle.Horario.PeriodoAcademico, clases));
    }
}

public sealed record MiHorarioResponse(
    Guid Id, string ProgramaNombre, string PeriodoAcademico, IReadOnlyList<MiImparticionResponse> Clases);

public sealed record MiImparticionResponse(
    string Bloque, string Asignatura, DateOnly Fecha, TimeOnly? HoraInicio, TimeOnly? HoraFin,
    Guid? AulaId, string? Edificio);
