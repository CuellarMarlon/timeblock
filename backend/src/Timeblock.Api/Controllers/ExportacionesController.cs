using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Timeblock.Api.Authentication;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Asistencias;
using Timeblock.Application.Aulas;
using Timeblock.Application.Catalogo;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Exportaciones;
using Timeblock.Application.Horarios;
using Timeblock.Application.Matriculas;
using Timeblock.Application.Personas;
using Timeblock.Application.Reportes;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Api.Controllers;

/// <summary>
/// Exportación a PDF (M6-24, RF45). Cada exportación aplica las mismas
/// comprobaciones de acceso que la consulta de origen: nunca entrega más de lo
/// que el usuario puede consultar. Los errores salen como Problem Details JSON,
/// no como PDF.
/// </summary>
[ApiController]
[Authorize]
[Route("api/exportaciones")]
public sealed class ExportacionesController(
    ExportacionesService exportaciones,
    AccesoReportes acceso,
    IActorActual actor,
    PersonasService personas,
    CatalogoService catalogo,
    MatriculasService matriculas,
    PanelCuentasService panelCuentas,
    AulasService aulas,
    SesionesService sesiones,
    AsignacionesService asignaciones,
    HorariosService horarios,
    AsistenciaService asistencias,
    SolicitudesCambioService solicitudes,
    TimeProvider reloj) : ControllerBase
{
    private const string TipoPdf = "application/pdf";

    private static readonly string[] Reportes =
        ["horarios-generados", "bloques-mas-impartidos", "horarios-validados", "comparacion-programas", "asistencia-desempeno"];

    private static readonly string[] Recursos =
        ["personas", "cuentas", "programas", "asignaturas", "aulas", "matriculas"];

    // ---- Reportes ---------------------------------------------------------------------

    [HttpGet("reportes/{reporte}")]
    [Authorize(Roles = "coordinador,jefeDepartamento")]
    [Produces(TipoPdf, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportarReporte(
        string reporte,
        [FromQuery] Guid? programaId,
        [FromQuery] string? periodoAcademico,
        [FromQuery] EstadoHorario? estado,
        [FromQuery] NivelComplejidad? complejidad,
        [FromQuery] Guid? asignaturaId,
        [FromQuery] int? limite,
        [FromQuery] Guid? coordinadorId,
        [FromQuery] DateOnly? desde,
        [FromQuery] DateOnly? hasta,
        [FromQuery] Guid? horarioId,
        [FromQuery] Guid[] programaIds,
        [FromQuery] string? ordenarPor,
        [FromQuery] string? direccion,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] bool incluirGraficos = true,
        CancellationToken ct = default)
    {
        AlcanceReporte alcance = acceso.Alcance(User);
        ContextoExportacion contexto = Contexto();
        ArchivoPdf archivo;

        switch (reporte)
        {
            case "horarios-generados":
            {
                Guid programa = programaId ?? Guid.Empty;
                if (!await acceso.PuedeConsultarAsync(User, [programa], ct)) return Forbid();
                ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.HorariosGenerados);
                archivo = await exportaciones.ExportarHorariosGeneradosAsync(
                    new ReporteHorariosGeneradosFilter(programa, periodoAcademico, estado, alcance, orden),
                    page, pageSize, incluirGraficos, contexto, ct);
                break;
            }
            case "bloques-mas-impartidos":
            {
                Guid programa = programaId ?? Guid.Empty;
                if (!await acceso.PuedeConsultarAsync(User, [programa], ct)) return Forbid();
                ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.BloquesMasImpartidos);
                archivo = await exportaciones.ExportarBloquesMasImpartidosAsync(
                    new ReporteBloquesMasImpartidosFilter(
                        programa, complejidad, asignaturaId, periodoAcademico,
                        limite ?? ReporteLimites.BloquesMasImpartidosPredeterminado, alcance, orden),
                    incluirGraficos, contexto, ct);
                break;
            }
            case "horarios-validados":
            {
                if (!await acceso.PuedeConsultarAsync(User, programaId is { } p ? [p] : [], ct)) return Forbid();
                ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.HorariosValidados);
                archivo = await exportaciones.ExportarHorariosValidadosAsync(
                    new ReporteHorariosValidadosFilter(
                        coordinadorId ?? Guid.Empty, programaId, desde, hasta, alcance, orden),
                    page, pageSize, incluirGraficos, contexto, ct);
                break;
            }
            case "comparacion-programas":
            {
                Guid[] solicitados = programaIds ?? [];
                if (!await acceso.PuedeConsultarAsync(User, solicitados, ct)) return Forbid();
                ReporteOrden orden = ReporteOrdenResolver.Resolver(ordenarPor, direccion, ReporteColumnas.ComparacionProgramas);
                archivo = await exportaciones.ExportarComparacionProgramasAsync(
                    new ReporteComparacionProgramasFilter(solicitados, periodoAcademico, alcance, orden),
                    incluirGraficos, contexto, ct);
                break;
            }
            case "asistencia-desempeno":
            {
                Guid programa = programaId ?? Guid.Empty;
                if (!await acceso.PuedeConsultarAsync(User, [programa], ct)) return Forbid();
                archivo = await exportaciones.ExportarAsistenciaDesempenoAsync(
                    new FiltroReporteAsistencia(programa, periodoAcademico, horarioId, desde, hasta, alcance),
                    incluirGraficos, contexto, ct);
                break;
            }
            default:
                throw new InvalidRequestException(
                    $"reporte no es válido. Valores permitidos: {string.Join(", ", Reportes)}.");
        }

        return Entregar(archivo);
    }

    // ---- Vista personal ------------------------------------------------------------------

    /// <summary>Datos de quien hace la petición. No existe forma de pedir los de otra persona.</summary>
    [HttpGet("mis-datos")]
    [Produces(TipoPdf, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ExportarMisDatos(CancellationToken ct)
    {
        if (!AutenticacionConfiguration.LeerIdentidad(User, out Guid cuentaId, out Guid version))
            return Unauthorized();

        SesionActual? sesion = await sesiones.ObtenerActualAsync(cuentaId, version, ct);
        if (sesion is null) return Unauthorized();

        var campos = new List<IReadOnlyList<string>>
        {
            new[] { "Usuario", sesion.Usuario },
            new[] { "Rol", sesion.Rol }
        };
        var secciones = new List<SeccionPdf>();

        if (sesion.PersonaId is { } personaId)
        {
            Persona persona = await personas.ObtenerAsync(personaId, ct);
            campos.Add(new[] { "Nombre", persona.Nombre });
            campos.Add(new[] { "Estado", persona.Activo ? "Activo" : "Inactivo" });
            switch (persona.Perfil)
            {
                case PerfilEstudiante estudiante:
                    campos.Add(new[] { "Edad", estudiante.Edad.ToString(CultureInfo.InvariantCulture) });
                    campos.Add(new[] { "Grupo", estudiante.Grupo });
                    break;
                case PerfilCoordinador coordinador:
                    campos.Add(new[] { "Especialidad", coordinador.Especialidad });
                    break;
            }

            secciones.Add(new TablaPdf("Datos de la cuenta",
                [new("Campo", 1), new("Valor", 3)], campos));

            if (persona.Perfil is PerfilEstudiante)
            {
                IReadOnlyList<Timeblock.Domain.Matriculas.Matricula> propias = await ExportacionesService.RecolectarAsync(
                    (p, t, token) => matriculas.ListarAsync(personaId, null, p, t, token), null, null, ct);
                var nombres = new Dictionary<Guid, string>();
                var filas = new List<IReadOnlyList<string>>();
                foreach (var matricula in propias)
                    filas.Add([await NombreProgramaAsync(matricula.ProgramaId, nombres, ct)]);
                secciones.Add(new TablaPdf("Mis matrículas", [new("Programa", 1)], filas));
                await AgregarDatosEstudianteAsync(personaId, secciones, ct);
            }
            else if (persona.Perfil is PerfilCoordinador)
            {
                IReadOnlyList<AutorizacionCoordinador> autorizaciones =
                    await personas.ListarAutorizacionesAsync(personaId, new AutorizacionFilter(null, null), ct);
                var nombres = new Dictionary<Guid, string>();
                var filas = new List<IReadOnlyList<string>>();
                foreach (AutorizacionCoordinador a in autorizaciones)
                {
                    filas.Add(
                    [
                        await NombreProgramaAsync(a.ProgramaId, nombres, ct),
                        Fecha(a.FechaInicio),
                        a.FechaFin is { } fin ? Fecha(fin) : "Sin fecha de fin",
                        a.PuedeGenerar ? "Sí" : "No",
                        a.PuedeValidar ? "Sí" : "No"
                    ]);
                }
                secciones.Add(new TablaPdf("Mis autorizaciones por programa",
                [
                    new("Programa", 2), new("Desde", 1), new("Hasta", 1),
                    new("Puede generar", 1), new("Puede validar", 1)
                ], filas));
            }
        }
        else
        {
            secciones.Add(new TablaPdf("Datos de la cuenta",
                [new("Campo", 1), new("Valor", 3)], campos));
        }

        return Entregar(exportaciones.ExportarDocumento(
            "mis-datos", "Mis datos", [], secciones, Contexto()));
    }

    // ---- Listados ---------------------------------------------------------------------------

    private async Task AgregarDatosEstudianteAsync(Guid estudianteId, List<SeccionPdf> secciones, CancellationToken ct)
    {
        var propias = await ExportacionesService.RecolectarAsync(
            (p, t, token) => asignaciones.ListarPorEstudianteAsync(estudianteId, null, p, t, token), null, null, ct);
        var clases = new List<IReadOnlyList<string>>();
        var nombresAsignaturas = new Dictionary<Guid, string>();
        var edificios = new Dictionary<Guid, string>();
        foreach (var asignacion in propias.DistinctBy(a => a.Asignacion.HorarioId))
        {
            HorarioDetalle detalle = await horarios.ObtenerAsync(asignacion.Asignacion.HorarioId, ct);
            foreach (var bloque in detalle.Bloques)
            {
                Guid asignaturaId = bloque.Bloque.AsignaturaId;
                if (!nombresAsignaturas.TryGetValue(asignaturaId, out string? nombre))
                    nombresAsignaturas[asignaturaId] = nombre = (await catalogo.ObtenerAsignaturaAsync(asignaturaId, ct)).Nombre;
                string edificio = "—";
                if (bloque.Asociacion.AulaId is { } aulaId)
                {
                    if (!edificios.TryGetValue(aulaId, out string? valor))
                        edificios[aulaId] = valor = (await aulas.ObtenerAsync(aulaId, ct)).Edificio;
                    edificio = valor;
                }
                clases.Add([asignacion.ProgramaNombre ?? asignacion.ProgramaId.ToString(), asignacion.PeriodoAcademico,
                    bloque.Bloque.Descripcion, nombre, Fecha(bloque.Asociacion.Fecha),
                    bloque.Asociacion.HoraInicio?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "—",
                    bloque.Asociacion.HoraFin?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? "—", edificio]);
                if (clases.Count > ExportacionLimites.MaxFilas)
                    throw new ValidacionCamposException(new Dictionary<string, string[]>
                    {
                        ["filtros"] = [$"Los horarios superan el máximo de {ExportacionLimites.MaxFilas} filas de un PDF."]
                    });
            }
        }
        secciones.Add(new TablaPdf("Mis horarios", [new("Programa", 2), new("Periodo", 2), new("Bloque", 2),
            new("Asignatura", 2), new("Fecha", 1), new("Inicio", 1), new("Fin", 1), new("Edificio", 1)], clases));

        var registros = await ExportacionesService.RecolectarAsync(
            (p, t, token) => asistencias.ListarAsync(new AsistenciaFilter(estudianteId, null, null, null, null, null, null, null, actor.FechaUtc), p, t, token), null, null, ct);
        secciones.Add(new TablaPdf("Mis asistencias", [new("Horario", 2), new("Bloque", 2), new("Fecha", 1), new("Estado", 1)],
            registros.Select(a => (IReadOnlyList<string>)[a.HorarioId.ToString(), a.BloqueId.ToString(), Fecha(a.Fecha), a.Estado.ToString()]).ToList()));

        var cambios = await ExportacionesService.RecolectarAsync(
            (p, t, token) => solicitudes.ListarPorEstudianteAsync(estudianteId, null, null, p, t, token), null, null, ct);
        secciones.Add(new TablaPdf("Mis solicitudes de cambio", [new("Horario original", 2), new("Fecha", 1), new("Estado", 1),
            new("Motivo", 3), new("Resultado", 3)], cambios.Select(d => (IReadOnlyList<string>)[
                d.Solicitud.HorarioOriginalId.ToString(), d.Solicitud.FechaSolicitud.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                d.Solicitud.Estado.ToString(), d.Solicitud.Motivo, d.Solicitud.Resultado ?? "—"]).ToList()));
    }

    /// <summary>
    /// Exporta un listado que el usuario ya puede consultar, con las mismas reglas
    /// de acceso y alcance que su endpoint de origen (personas, cuentas, programas,
    /// asignaturas, aulas y matrículas).
    /// </summary>
    [HttpGet("listados/{recurso}")]
    [Produces(TipoPdf, "application/problem+json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ExportarListado(
        string recurso,
        [FromQuery] string? nombre,
        [FromQuery] string? tipoPerfil,
        [FromQuery] Guid? personaId,
        [FromQuery] string? edificio,
        [FromQuery] Guid? estudianteId,
        [FromQuery] Guid? programaId,
        CancellationToken ct = default)
    {
        var filtros = new List<MetadatoPdf>();
        TablaPdf tabla;
        string titulo;

        switch (recurso)
        {
            case "personas":
            {
                if (!EnRol("administrador", "coordinador", "jefeDepartamento")) return Forbid();
                TipoPerfil? tipo = ParseTipoPerfil(tipoPerfil);
                // Misma regla que GET /api/personas: el jefe solo consulta coordinadores.
                if (User.IsInRole("jefeDepartamento") && !User.IsInRole("administrador") &&
                    !User.IsInRole("coordinador") && tipo != TipoPerfil.Coordinador)
                    return Forbid();
                bool esCoordinador = User.IsInRole("coordinador") && !User.IsInRole("administrador");

                IReadOnlyList<Persona> filas = await ExportacionesService.RecolectarAsync<Persona>(
                    (p, t, token) => personas.ListarAsync(
                        new PersonaFilter(nombre, tipo, p, t,
                            esCoordinador ? actor.PersonaId : null, esCoordinador ? actor.FechaUtc : null), token),
                    null, null, ct);

                titulo = "Personas";
                Filtro(filtros, "Nombre contiene", nombre);
                Filtro(filtros, "Tipo de perfil", tipoPerfil);
                tabla = new TablaPdf(null, [new("Nombre", 3), new("Perfil", 1.5), new("Activo", .8)],
                    filas.Select(f => (IReadOnlyList<string>)[f.Nombre, EtiquetaPerfil(f.Perfil), f.Activo ? "Sí" : "No"]).ToList());
                break;
            }
            case "cuentas":
            {
                if (!EnRol("administrador")) return Forbid();
                IReadOnlyList<CuentaResumen> filas = await ExportacionesService.RecolectarAsync<CuentaResumen>(
                    (p, t, token) => panelCuentas.ListarAsync(personaId, p, t, token), null, null, ct);

                titulo = "Cuentas";
                if (personaId is { } persona) filtros.Add(new("Persona", persona.ToString()));
                tabla = new TablaPdf(null, [new("Usuario", 3), new("Activa", 1), new("Administradora", 1.4)],
                    filas.Select(f => (IReadOnlyList<string>)[f.Usuario, f.Activa ? "Sí" : "No", f.EsAdministradora ? "Sí" : "No"]).ToList());
                break;
            }
            case "programas":
            {
                if (!EnRol("administrador", "coordinador", "jefeDepartamento")) return Forbid();
                bool coordinador = User.IsInRole("coordinador") && !User.IsInRole("administrador") && !User.IsInRole("jefeDepartamento");
                var filas = await ExportacionesService.RecolectarAsync(
                    (p, t, token) => catalogo.ListarProgramasAsync(nombre, p, t, token,
                        coordinador ? actor.PersonaId : null, coordinador ? actor.FechaUtc : null),
                    null, null, ct);

                titulo = "Programas académicos";
                Filtro(filtros, "Nombre contiene", nombre);
                tabla = new TablaPdf(null, [new("Nombre", 2), new("Plan de estudio", 3), new("Activo", .8)],
                    filas.Select(f => (IReadOnlyList<string>)[f.Nombre, f.PlanEstudio, f.Activo ? "Sí" : "No"]).ToList());
                break;
            }
            case "asignaturas":
            {
                if (!EnRol("administrador", "coordinador", "jefeDepartamento")) return Forbid();
                var filas = await ExportacionesService.RecolectarAsync(
                    (p, t, token) => catalogo.ListarAsignaturasAsync(nombre, p, t, token), null, null, ct);

                titulo = "Asignaturas";
                Filtro(filtros, "Nombre contiene", nombre);
                tabla = new TablaPdf(null, [new("Nombre", 4), new("Activa", 1)],
                    filas.Select(f => (IReadOnlyList<string>)[f.Nombre, f.Activo ? "Sí" : "No"]).ToList());
                break;
            }
            case "aulas":
            {
                var filas = await ExportacionesService.RecolectarAsync(
                    (p, t, token) => aulas.ListarAsync(edificio, p, t, token), null, null, ct);

                titulo = "Aulas";
                Filtro(filtros, "Edificio contiene", edificio);
                tabla = new TablaPdf(null, [new("Edificio", 3), new("Capacidad", 1, true)],
                    filas.Select(f => (IReadOnlyList<string>)[f.Edificio, f.Capacidad.ToString(CultureInfo.InvariantCulture)]).ToList());
                break;
            }
            case "matriculas":
            {
                if (!EnRol("administrador", "coordinador", "estudiante")) return Forbid();
                // Misma regla que GET /api/matriculas.
                bool coordinador = User.IsInRole("coordinador") && !User.IsInRole("administrador");
                Guid? estudiante = estudianteId;
                if (User.IsInRole("estudiante") && !User.IsInRole("administrador"))
                {
                    if (estudiante is { } solicitado && solicitado != actor.PersonaId) return Forbid();
                    estudiante = actor.PersonaId;
                }
                if (coordinador && programaId is { } programa && !await actor.AtiendeProgramaAsync(programa, ct))
                    return Forbid();

                var filas = await ExportacionesService.RecolectarAsync(
                    (p, t, token) => matriculas.ListarAsync(estudiante, programaId, p, t, token,
                        coordinador ? actor.PersonaId : null, coordinador ? actor.FechaUtc : null),
                    null, null, ct);

                var programas = new Dictionary<Guid, string>();
                var estudiantes = new Dictionary<Guid, string>();
                var datos = new List<IReadOnlyList<string>>();
                foreach (var matricula in filas)
                {
                    datos.Add(
                    [
                        await NombrePersonaAsync(matricula.EstudianteId, estudiantes, ct),
                        await NombreProgramaAsync(matricula.ProgramaId, programas, ct)
                    ]);
                }

                titulo = "Matrículas";
                if (estudianteId is { } e) filtros.Add(new("Estudiante", e.ToString()));
                if (programaId is { } pr) filtros.Add(new("Programa", pr.ToString()));
                tabla = new TablaPdf(null, [new("Estudiante", 2), new("Programa", 2)], datos);
                break;
            }
            default:
                throw new InvalidRequestException(
                    $"recurso no es válido. Valores permitidos: {string.Join(", ", Recursos)}.");
        }

        filtros.Add(new("Filas", tabla.Filas.Count.ToString(CultureInfo.InvariantCulture)));
        return Entregar(exportaciones.ExportarDocumento($"listado-{recurso}", titulo, filtros, [tabla], Contexto()));
    }

    // ---- Auxiliares ------------------------------------------------------------------------------

    private FileContentResult Entregar(ArchivoPdf archivo)
    {
        Response.Headers.CacheControl = "no-store";
        return File(archivo.Contenido, TipoPdf, archivo.NombreArchivo);
    }

    private ContextoExportacion Contexto() =>
        new(User.Identity?.Name ?? "desconocido", reloj.GetUtcNow());

    private bool EnRol(params string[] roles) => roles.Any(User.IsInRole);

    private static void Filtro(List<MetadatoPdf> filtros, string etiqueta, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor)) filtros.Add(new(etiqueta, valor.Trim()));
    }

    private static string Fecha(DateOnly fecha) => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string EtiquetaPerfil(Perfil perfil) => perfil switch
    {
        PerfilEstudiante => "Estudiante",
        PerfilCoordinador => "Coordinador",
        PerfilJefeDepartamento => "Jefe de departamento",
        _ => "Desconocido"
    };

    private static TipoPerfil? ParseTipoPerfil(string? value)
    {
        if (value is null) return null;
        return value switch
        {
            "estudiante" => TipoPerfil.Estudiante,
            "coordinador" => TipoPerfil.Coordinador,
            "jefeDepartamento" => TipoPerfil.JefeDepartamento,
            _ => throw new InvalidRequestException("tipoPerfil debe ser estudiante, coordinador o jefeDepartamento.")
        };
    }

    private async Task<string> NombreProgramaAsync(Guid id, Dictionary<Guid, string> cache, CancellationToken ct)
    {
        if (cache.TryGetValue(id, out string? nombre)) return nombre;
        try { nombre = (await catalogo.ObtenerProgramaAsync(id, ct)).Nombre; }
        catch (ResourceNotFoundException) { nombre = id.ToString(); }
        return cache[id] = nombre;
    }

    private async Task<string> NombrePersonaAsync(Guid id, Dictionary<Guid, string> cache, CancellationToken ct)
    {
        if (cache.TryGetValue(id, out string? nombre)) return nombre;
        try { nombre = (await personas.ObtenerAsync(id, ct)).Nombre; }
        catch (ResourceNotFoundException) { nombre = id.ToString(); }
        return cache[id] = nombre;
    }
}
