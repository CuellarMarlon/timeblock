using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Asignaciones;

/// <summary>
/// Asignación de horarios aprobados a estudiantes matriculados y cierre de
/// asignaciones conservando el historial (RF23, RF24, RI21, RII08).
/// </summary>
/// <remarks>
/// Las comprobaciones previas permiten explicar a cada estudiante por qué no se
/// asignó. PostgreSQL vuelve a aplicar las reglas al guardar, también ante
/// solicitudes simultáneas.
/// </remarks>
public sealed class AsignacionesService(IAsignacionRepository asignaciones, TimeProvider reloj)
    : ICasoDeUso
{
    public const string MotivoEstudianteInexistente = "No existe el estudiante.";
    public const string MotivoNoMatriculado = "El estudiante no está matriculado en el programa del horario.";
    public const string MotivoYaAsignado = "El estudiante ya tiene asignado este horario.";
    public const string MotivoOtroHorarioVigente =
        "El estudiante ya tiene asignado otro horario del mismo programa y período académico (RII08).";

    /// <summary>
    /// Asigna el horario a cada estudiante por separado: los que cumplen las
    /// reglas quedan asignados aunque otros no, y el resultado indica el motivo
    /// de cada rechazo. Los estudiantes repetidos se tratan una vez.
    /// </summary>
    public async Task<IReadOnlyList<ResultadoAsignacion>> AsignarAsync(
        Guid horarioId,
        AsignarHorarioCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(horarioId, "horarioId");
        ValidarId(command.CoordinadorId, "coordinadorId");
        Guid[] estudiantesIds = (command.EstudiantesIds ?? []).Distinct().ToArray();
        if (estudiantesIds.Length == 0)
        {
            throw new InvalidRequestException("estudiantesIds debe contener al menos un elemento.");
        }

        if (estudiantesIds.Contains(Guid.Empty))
        {
            throw new InvalidRequestException("estudiantesIds contiene un identificador no válido.");
        }

        DateTimeOffset ahora = reloj.GetUtcNow();
        HorarioAsignable horario = await ObtenerHorarioAsync(horarioId, ct);
        await AsegurarCoordinadorDelProgramaAsync(command.CoordinadorId, horario.ProgramaId, ahora, ct);

        if (horario.Estado != EstadoHorario.Aprobado)
        {
            throw new ResourceConflictException("Solo pueden asignarse horarios aprobados.");
        }

        IReadOnlySet<Guid> existentes =
            await asignaciones.ObtenerEstudiantesExistentesAsync(estudiantesIds, ct);
        IReadOnlySet<Guid> matriculados =
            await asignaciones.ObtenerMatriculadosAsync(horario.ProgramaId, estudiantesIds, ct);
        ILookup<Guid, AsignacionHorario> previas = (await asignaciones.ObtenerAsignacionesAsync(
                estudiantesIds, horario.ProgramaId, horario.PeriodoAcademico, ct))
            .ToLookup(asignacion => asignacion.EstudianteId);

        var resultados = new List<ResultadoAsignacion>(estudiantesIds.Length);
        foreach (Guid estudianteId in estudiantesIds)
        {
            AsignacionHorario nueva = AsignacionHorario.Crear(estudianteId, horario.Id, ahora);
            string? motivo = MotivoDeRechazo(estudianteId, nueva, existentes, matriculados, previas);
            if (motivo is not null)
            {
                resultados.Add(new ResultadoAsignacion(estudianteId, null, motivo));
                continue;
            }

            try
            {
                await asignaciones.AgregarAsync(nueva, ct);
                resultados.Add(new ResultadoAsignacion(estudianteId, nueva, null));
            }
            catch (ResourceConflictException conflicto)
            {
                resultados.Add(new ResultadoAsignacion(estudianteId, null, conflicto.Message));
            }
        }

        return resultados;
    }

    /// <summary>
    /// Cierra la asignación abierta del estudiante a ese horario en el instante
    /// actual. La asignación se conserva en el historial.
    /// </summary>
    public async Task<AsignacionDetalle> CerrarAsync(
        Guid horarioId,
        Guid estudianteId,
        CerrarAsignacionCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(horarioId, "horarioId");
        ValidarId(estudianteId, "estudianteId");
        ValidarId(command.CoordinadorId, "coordinadorId");

        DateTimeOffset ahora = reloj.GetUtcNow();
        HorarioAsignable horario = await ObtenerHorarioAsync(horarioId, ct);
        await AsegurarCoordinadorDelProgramaAsync(command.CoordinadorId, horario.ProgramaId, ahora, ct);

        AsignacionHorario asignacion = await asignaciones.ObtenerAbiertaAsync(horarioId, estudianteId, ct)
            ?? throw new ResourceNotFoundException(
                "El estudiante no tiene una asignación abierta a ese horario.");

        asignacion.Cerrar(ahora);
        await asignaciones.GuardarCambiosAsync(ct);
        return new AsignacionDetalle(asignacion, horario.ProgramaId, horario.PeriodoAcademico);
    }

    public async Task<PagedResult<AsignacionDetalle>> ListarPorHorarioAsync(
        Guid horarioId,
        bool? vigentes,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ValidarId(horarioId, "horarioId");
        PageRequest pagina = CrearPagina(page, pageSize);
        await ObtenerHorarioAsync(horarioId, ct);

        return await asignaciones.ListarAsync(
            new AsignacionFilter(horarioId, null, vigentes, reloj.GetUtcNow()), pagina, ct);
    }

    /// <summary>Programa del horario, para comprobar quién puede consultarlo.</summary>
    public async Task<Guid> ObtenerProgramaDelHorarioAsync(Guid horarioId, CancellationToken ct)
    {
        ValidarId(horarioId, "horarioId");
        return (await ObtenerHorarioAsync(horarioId, ct)).ProgramaId;
    }

    /// <summary>Comprueba la propiedad incluyendo asignaciones históricas cerradas.</summary>
    public async Task<bool> TieneAsignacionAsync(Guid estudianteId, Guid horarioId, CancellationToken ct)
    {
        ValidarId(estudianteId, "estudianteId");
        ValidarId(horarioId, "horarioId");
        var resultado = await asignaciones.ListarAsync(
            new AsignacionFilter(horarioId, estudianteId, null, reloj.GetUtcNow()),
            PageRequest.Create(1, 1), ct);
        return resultado.Items.Count > 0;
    }

    /// <summary>
    /// Historial de asignaciones del estudiante. Con
    /// <paramref name="coordinadorConAcceso"/> se limita a los programas que
    /// ese coordinador atiende en <paramref name="accesoEn"/>.
    /// </summary>
    public async Task<PagedResult<AsignacionDetalle>> ListarPorEstudianteAsync(
        Guid estudianteId,
        bool? vigentes,
        int? page,
        int? pageSize,
        CancellationToken ct,
        Guid? coordinadorConAcceso = null,
        DateOnly? accesoEn = null)
    {
        ValidarId(estudianteId, "estudianteId");
        PageRequest pagina = CrearPagina(page, pageSize);
        if (!await asignaciones.ExisteEstudianteAsync(estudianteId, ct))
        {
            throw new ResourceNotFoundException($"No existe el estudiante '{estudianteId}'.");
        }

        return await asignaciones.ListarAsync(
            new AsignacionFilter(
                null, estudianteId, vigentes, reloj.GetUtcNow(), coordinadorConAcceso, accesoEn),
            pagina,
            ct);
    }

    private static string? MotivoDeRechazo(
        Guid estudianteId,
        AsignacionHorario nueva,
        IReadOnlySet<Guid> existentes,
        IReadOnlySet<Guid> matriculados,
        ILookup<Guid, AsignacionHorario> previas)
    {
        if (!existentes.Contains(estudianteId))
        {
            return MotivoEstudianteInexistente;
        }

        if (!matriculados.Contains(estudianteId))
        {
            return MotivoNoMatriculado;
        }

        AsignacionHorario? solapada = previas[estudianteId].FirstOrDefault(nueva.SeSolapaCon);
        if (solapada is null)
        {
            return null;
        }

        return solapada.HorarioId == nueva.HorarioId ? MotivoYaAsignado : MotivoOtroHorarioVigente;
    }

    private async Task<HorarioAsignable> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        await asignaciones.ObtenerHorarioAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{horarioId}'.");

    /// <summary>
    /// Atender el programa significa tener hoy una autorización vigente para
    /// él, con cualquier permiso. La API comprueba además que el coordinador
    /// sea la persona autenticada.
    /// </summary>
    private async Task AsegurarCoordinadorDelProgramaAsync(
        Guid coordinadorId,
        Guid programaId,
        DateTimeOffset ahora,
        CancellationToken ct)
    {
        if (!await asignaciones.ExisteCoordinadorAsync(coordinadorId, ct))
        {
            throw new ResourceNotFoundException($"No existe el coordinador '{coordinadorId}'.");
        }

        DateOnly hoy = DateOnly.FromDateTime(ahora.UtcDateTime);
        IReadOnlyList<AutorizacionCoordinador> autorizaciones =
            await asignaciones.ObtenerAutorizacionesAsync(coordinadorId, programaId, ct);
        if (!autorizaciones.Any(autorizacion => autorizacion.EstaVigenteEn(hoy)))
        {
            throw new DomainException(
                "El coordinador no tiene una autorización vigente para el programa del horario.",
                TipoErrorDominio.AutorizacionNegocio);
        }
    }

    private static void ValidarId(Guid id, string nombre)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidRequestException($"{nombre} no es válido.");
        }
    }

    private static PageRequest CrearPagina(int? page, int? pageSize)
    {
        try
        {
            return PageRequest.Create(page, pageSize);
        }
        catch (DomainException ex)
        {
            throw new InvalidRequestException(ex.Message, ex);
        }
    }
}
