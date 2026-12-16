using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Common;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Solicitudes;

/// <summary>
/// Creación y consulta de solicitudes de cambio por el estudiante y elección
/// del coordinador de apoyo (RF30, RF31, RF34, RI28, RI29, RII06).
/// </summary>
/// <remarks>
/// Las comprobaciones previas explican el rechazo. PostgreSQL vuelve a aplicar
/// RII06, la unicidad de la solicitud activa y las condiciones del apoyo al
/// guardar, también ante solicitudes simultáneas.
/// </remarks>
public sealed class SolicitudesCambioService(ISolicitudCambioRepository solicitudes, TimeProvider reloj)
    : ICasoDeUso
{
    public const string MensajeSinAsignacion =
        "Solo puedes solicitar el cambio de un horario que tienes asignado (RII06).";

    public const string MensajeSolicitudActiva =
        "Ya tienes una solicitud pendiente o en revisión para ese horario.";

    public const string MensajeApoyoAsignado =
        "El coordinador de apoyo debe ser distinto del coordinador que tienes asignado.";

    public const string MensajeApoyoSinPrograma =
        "El coordinador de apoyo debe atender el programa del horario original.";

    public async Task<SolicitudCambioDetalle> CrearAsync(
        CrearSolicitudCambioCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(command.EstudianteId, "estudianteId");
        ValidarId(command.HorarioOriginalId, "horarioOriginalId");
        if (command.CoordinadorApoyoId is { } apoyoIndicado)
        {
            ValidarId(apoyoIndicado, "coordinadorApoyoId");
        }

        DateTimeOffset ahora = reloj.GetUtcNow();
        SolicitudCambio solicitud = SolicitudCambio.Crear(
            Guid.NewGuid(),
            command.EstudianteId,
            command.HorarioOriginalId,
            ahora,
            command.Motivo,
            command.CoordinadorApoyoId);

        Guid coordinadorAsignado = await ObtenerCoordinadorAsignadoAsync(command.EstudianteId, ct);
        HorarioSolicitable horario = await ObtenerHorarioAsync(command.HorarioOriginalId, ct);

        if (!await solicitudes.TieneAsignacionVigenteAsync(
                command.EstudianteId, horario.Id, solicitud.FechaSolicitud, ct))
        {
            throw new ResourceConflictException(MensajeSinAsignacion);
        }

        if (await solicitudes.ExisteSolicitudActivaAsync(command.EstudianteId, horario.Id, ct))
        {
            throw new ResourceConflictException(MensajeSolicitudActiva);
        }

        if (command.CoordinadorApoyoId is { } apoyo)
        {
            await AsegurarApoyoValidoAsync(apoyo, coordinadorAsignado, horario.ProgramaId, ahora, ct);
        }

        await solicitudes.AgregarAsync(solicitud, ct);
        return await ObtenerDetalleAsync(solicitud.Id, ct);
    }

    /// <summary>La solicitud, si pertenece al estudiante (<c>403</c> en otro caso).</summary>
    public async Task<SolicitudCambioDetalle> ObtenerAsync(
        Guid solicitudId,
        Guid estudianteId,
        CancellationToken ct)
    {
        ValidarId(solicitudId, "solicitudId");
        SolicitudCambioDetalle detalle = await ObtenerDetalleAsync(solicitudId, ct);
        AsegurarPropietario(detalle.Solicitud, estudianteId);
        return detalle;
    }

    public async Task<PagedResult<SolicitudCambioDetalle>> ListarPorEstudianteAsync(
        Guid estudianteId,
        EstadoSolicitud? estado,
        Guid? horarioOriginalId,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ValidarId(estudianteId, "estudianteId");
        if (horarioOriginalId is { } horario)
        {
            ValidarId(horario, "horarioOriginalId");
        }

        PageRequest pagina = CrearPagina(page, pageSize);
        return await solicitudes.ListarAsync(
            new SolicitudCambioFilter(estudianteId, estado, horarioOriginalId), pagina, ct);
    }

    /// <summary>
    /// Elige, añade o cambia el coordinador de apoyo mientras la solicitud esté
    /// pendiente o en revisión. Solo la modifica el estudiante dueño.
    /// </summary>
    public async Task<SolicitudCambioDetalle> CambiarApoyoAsync(
        Guid solicitudId,
        CambiarApoyoCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(solicitudId, "solicitudId");
        ValidarId(command.EstudianteId, "estudianteId");
        ValidarId(command.CoordinadorApoyoId, "coordinadorApoyoId");

        SolicitudCambio solicitud = await solicitudes.ObtenerAsync(solicitudId, ct)
            ?? throw new ResourceNotFoundException($"No existe la solicitud '{solicitudId}'.");
        AsegurarPropietario(solicitud, command.EstudianteId);
        if (!solicitud.EstaActiva)
        {
            throw new ResourceConflictException(
                "Solo puede cambiarse el apoyo de una solicitud pendiente o en revisión.");
        }

        DateTimeOffset ahora = reloj.GetUtcNow();
        Guid coordinadorAsignado = await ObtenerCoordinadorAsignadoAsync(solicitud.EstudianteId, ct);
        HorarioSolicitable horario = await ObtenerHorarioAsync(solicitud.HorarioOriginalId, ct);
        await AsegurarApoyoValidoAsync(
            command.CoordinadorApoyoId, coordinadorAsignado, horario.ProgramaId, ahora, ct);

        solicitud.CambiarApoyo(command.CoordinadorApoyoId);
        await solicitudes.GuardarCambiosAsync(ct);
        return await ObtenerDetalleAsync(solicitud.Id, ct);
    }

    /// <summary>
    /// Coordinadores que pueden dar apoyo en una solicitud sobre el horario:
    /// los que atienden hoy su programa, salvo el asignado al estudiante. Solo
    /// los consulta un estudiante que tiene el horario asignado.
    /// </summary>
    public async Task<IReadOnlyList<CoordinadorApoyo>> ListarCoordinadoresApoyoAsync(
        Guid horarioId,
        Guid estudianteId,
        CancellationToken ct)
    {
        ValidarId(horarioId, "horarioId");
        ValidarId(estudianteId, "estudianteId");

        DateTimeOffset ahora = reloj.GetUtcNow();
        Guid coordinadorAsignado = await ObtenerCoordinadorAsignadoAsync(estudianteId, ct);
        HorarioSolicitable horario = await ObtenerHorarioAsync(horarioId, ct);
        if (!await solicitudes.TieneAsignacionVigenteAsync(estudianteId, horario.Id, ahora, ct))
        {
            throw new DomainException(
                "Solo puedes consultar los coordinadores de un horario que tienes asignado.",
                TipoErrorDominio.AutorizacionNegocio);
        }

        IReadOnlyList<CoordinadorApoyo> coordinadores =
            await solicitudes.ListarCoordinadoresDelProgramaAsync(horario.ProgramaId, Hoy(ahora), ct);
        return coordinadores.Where(coordinador => coordinador.Id != coordinadorAsignado).ToList();
    }

    private async Task AsegurarApoyoValidoAsync(
        Guid coordinadorApoyoId,
        Guid coordinadorAsignado,
        Guid programaId,
        DateTimeOffset ahora,
        CancellationToken ct)
    {
        if (!await solicitudes.ExisteCoordinadorAsync(coordinadorApoyoId, ct))
        {
            throw new ResourceNotFoundException($"No existe el coordinador '{coordinadorApoyoId}'.");
        }

        if (coordinadorApoyoId == coordinadorAsignado)
        {
            throw new ResourceConflictException(MensajeApoyoAsignado);
        }

        if (!await solicitudes.AtiendeProgramaAsync(coordinadorApoyoId, programaId, Hoy(ahora), ct))
        {
            throw new ResourceConflictException(MensajeApoyoSinPrograma);
        }
    }

    private async Task<Guid> ObtenerCoordinadorAsignadoAsync(Guid estudianteId, CancellationToken ct) =>
        await solicitudes.ObtenerCoordinadorAsignadoAsync(estudianteId, ct)
            ?? throw new ResourceNotFoundException($"No existe el estudiante '{estudianteId}'.");

    private async Task<HorarioSolicitable> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        await solicitudes.ObtenerHorarioAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{horarioId}'.");

    private async Task<SolicitudCambioDetalle> ObtenerDetalleAsync(Guid solicitudId, CancellationToken ct) =>
        await solicitudes.ObtenerDetalleAsync(solicitudId, ct)
            ?? throw new ResourceNotFoundException($"No existe la solicitud '{solicitudId}'.");

    private static void AsegurarPropietario(SolicitudCambio solicitud, Guid estudianteId)
    {
        if (solicitud.EstudianteId != estudianteId)
        {
            throw new DomainException(
                "La solicitud pertenece a otro estudiante.",
                TipoErrorDominio.AutorizacionNegocio);
        }
    }

    private static DateOnly Hoy(DateTimeOffset ahora) => DateOnly.FromDateTime(ahora.UtcDateTime);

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
