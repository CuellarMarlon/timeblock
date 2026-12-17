using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Application.Asistencias;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Common;

namespace Timeblock.Api.Controllers;

[ApiController]
[Authorize(Roles = "coordinador,estudiante,jefeDepartamento")]
public sealed class AsistenciasController(AsistenciaService asistencias, IActorActual actor) : ControllerBase
{
    [HttpPut("api/horarios/{horarioId:guid}/imparticiones/{bloqueId:guid}/{fecha}/asistencias/{estudianteId:guid}")]
    [Authorize(Roles = "coordinador")]
    public async Task<ActionResult<AsistenciaResponse>> Registrar(Guid estudianteId, Guid horarioId, Guid bloqueId,
        DateOnly fecha, RegistrarAsistenciaRequest request, CancellationToken ct)
    {
        EstadoAsistencia estado = ParseEstado(request.Estado, obligatorio: true)!.Value;
        Guid programaId = await asistencias.ObtenerProgramaAsync(horarioId, ct);
        if (!await actor.AtiendeProgramaAsync(programaId, ct)) return Forbid();
        ResultadoAsistencia resultado = await asistencias.RegistrarAsync(actor.PersonaId, estudianteId, horarioId, bloqueId,
            fecha, estado, ct);
        AsistenciaResponse respuesta = AsistenciaResponse.Desde(resultado.Asistencia);
        return resultado.Creada
            ? CreatedAtAction(nameof(Obtener), new { estudianteId, horarioId, bloqueId, fecha = fecha.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }, respuesta)
            : Ok(respuesta);
    }

    [HttpGet("api/horarios/{horarioId:guid}/imparticiones/{bloqueId:guid}/{fecha}/asistencias/{estudianteId:guid}")]
    public async Task<ActionResult<AsistenciaResponse>> Obtener(Guid estudianteId, Guid horarioId, Guid bloqueId,
        DateOnly fecha, CancellationToken ct)
    {
        if (User.IsInRole("estudiante") && actor.PersonaId != estudianteId) return Forbid();
        if (User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento"))
        {
            Guid programa = await asistencias.ObtenerProgramaAsync(horarioId, ct);
            if (!await actor.AtiendeProgramaAsync(programa, ct)) return Forbid();
        }
        AsistenciaConsulta resultado = await asistencias.ObtenerAsync(estudianteId, horarioId, bloqueId, fecha, ct);
        return Ok(new AsistenciaResponse(resultado.HorarioId, resultado.BloqueId, resultado.Fecha,
            resultado.EstudianteId, EstadoTexto(resultado.Estado)));
    }

    [HttpGet("api/horarios/{horarioId:guid}/imparticiones/{bloqueId:guid}/{fecha}/asistencias")]
    [Authorize(Roles = "coordinador,jefeDepartamento")]
    public async Task<ActionResult<PagedResult<AsistenciaEstudianteResponse>>> PorImparticion(
        Guid horarioId, Guid bloqueId, DateOnly fecha, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        if (User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento"))
        {
            Guid programa = await asistencias.ObtenerProgramaAsync(horarioId, ct);
            if (!await actor.AtiendeProgramaAsync(programa, ct)) return Forbid();
        }
        var resultado = await asistencias.ListarPorImparticionAsync(horarioId, bloqueId, fecha, page, pageSize, ct);
        return Ok(resultado.Map(a => new AsistenciaEstudianteResponse(a.EstudianteId, a.NombreEstudiante, EstadoTexto(a.Estado))));
    }

    [HttpGet("api/asistencias")]
    public async Task<ActionResult<PagedResult<AsistenciaResponse>>> Listar(
        [FromQuery] Guid? estudianteId, [FromQuery] Guid? horarioId, [FromQuery] Guid? bloqueId,
        [FromQuery] DateOnly? fecha, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta,
        [FromQuery] string? estado, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        bool estudiante = User.IsInRole("estudiante") && !User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento");
        bool coordinador = User.IsInRole("coordinador") && !User.IsInRole("jefeDepartamento");
        if (estudiante && estudianteId.HasValue && estudianteId != actor.PersonaId) return Forbid();
        if (coordinador && horarioId.HasValue && !await actor.AtiendeProgramaAsync(await asistencias.ObtenerProgramaAsync(horarioId.Value, ct), ct)) return Forbid();
        var filtro = new AsistenciaFilter(estudiante ? actor.PersonaId : estudianteId, horarioId, bloqueId, fecha, desde, hasta,
            ParseEstado(estado, obligatorio: false),
            coordinador ? actor.PersonaId : null, actor.FechaUtc);
        var resultado = await asistencias.ListarAsync(filtro, page, pageSize, ct);
        return Ok(resultado.Map(AsistenciaResponse.Desde));
    }

    private static EstadoAsistencia? ParseEstado(string? estado, bool obligatorio) => estado switch
    {
        null when !obligatorio => null,
        "presente" => EstadoAsistencia.Presente,
        "ausente" => EstadoAsistencia.Ausente,
        "tardanza" => EstadoAsistencia.Tardanza,
        "justificada" => EstadoAsistencia.AusenciaJustificada,
        _ => throw new ValidacionCamposException(new Dictionary<string, string[]>
        {
            ["estado"] = ["El estado debe ser presente, ausente, tardanza o justificada."]
        })
    };

    private static string? EstadoTexto(EstadoAsistencia? estado) => estado switch
    {
        EstadoAsistencia.Presente => "presente",
        EstadoAsistencia.Ausente => "ausente",
        EstadoAsistencia.Tardanza => "tardanza",
        EstadoAsistencia.AusenciaJustificada => "justificada",
        null => null,
        _ => throw new ArgumentOutOfRangeException(nameof(estado))
    };

    public sealed record AsistenciaResponse(Guid HorarioId, Guid BloqueId, DateOnly Fecha, Guid EstudianteId, string? Estado)
    {
        public static AsistenciaResponse Desde(Asistencia asistencia) => new(asistencia.HorarioId, asistencia.BloqueId,
            asistencia.Fecha, asistencia.EstudianteId, EstadoTexto(asistencia.Estado));
    }

    public sealed record AsistenciaEstudianteResponse(Guid EstudianteId, string NombreEstudiante, string? Estado);
}

public sealed record RegistrarAsistenciaRequest(string? Estado);
