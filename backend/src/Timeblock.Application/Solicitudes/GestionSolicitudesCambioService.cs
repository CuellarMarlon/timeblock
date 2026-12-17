using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Solicitudes;

/// <summary>
/// Gestión, resolución y cancelación de solicitudes de cambio (RF32, RF33,
/// RI30, RI31, RII07, RII08).
/// </summary>
/// <remarks>
/// Puede actuar el coordinador asignado al estudiante o el de apoyo, siempre
/// que atienda hoy el programa del horario original. Cada operación bloquea
/// la solicitud en una transacción, así que la cancelación, la resolución y el
/// cambio de apoyo simultáneos se aplican de uno en uno y el segundo ve el
/// estado que dejó el primero. PostgreSQL vuelve a comprobar el resolutor y
/// RII07 al guardar.
/// </remarks>
public sealed class GestionSolicitudesCambioService(ISolicitudCambioRepository solicitudes, TimeProvider reloj)
    : ICasoDeUso
{
    public const string MensajeNoHabilitado =
        "Solo el coordinador asignado al estudiante o el de apoyo, si atienden el programa del horario original, pueden gestionar la solicitud.";

    public const string MensajeConcluida = "La solicitud ya está concluida y no puede resolverse ni cancelarse.";

    public const string MensajeOtroProgramaOPeriodo =
        "El horario nuevo debe ser del mismo programa y período académico que el horario original.";

    public const string MensajeHorarioNoAprobado = "Solo pueden asignarse horarios aprobados.";

    public const string MensajeSinAsignacionAbierta =
        "El estudiante ya no tiene asignado el horario original, así que no puede aprobarse el cambio.";

    /// <summary>
    /// Solicitudes que el coordinador puede gestionar: las de sus estudiantes
    /// asignados y aquellas en las que es el apoyo, de los programas que
    /// atiende hoy.
    /// </summary>
    public async Task<PagedResult<SolicitudCambioDetalle>> ListarBandejaAsync(
        Guid coordinadorId,
        EstadoSolicitud? estado,
        Guid? horarioOriginalId,
        int? page,
        int? pageSize,
        CancellationToken ct)
    {
        ValidarId(coordinadorId, "coordinadorId");
        if (horarioOriginalId is { } horario)
        {
            ValidarId(horario, "horarioOriginalId");
        }

        PageRequest pagina = CrearPagina(page, pageSize);
        return await solicitudes.ListarAsync(
            new SolicitudCambioFilter(null, estado, horarioOriginalId, coordinadorId, Hoy(reloj.GetUtcNow())),
            pagina,
            ct);
    }

    /// <summary>
    /// La solicitud, si la persona es el estudiante dueño o un coordinador
    /// habilitado para gestionarla (<c>403</c> en otro caso).
    /// </summary>
    public async Task<SolicitudCambioDetalle> ObtenerAsync(
        Guid solicitudId,
        Guid personaId,
        bool comoEstudiante,
        bool comoCoordinador,
        CancellationToken ct)
    {
        ValidarId(solicitudId, "solicitudId");
        ValidarId(personaId, "personaId");

        SolicitudCambioDetalle detalle = await ObtenerDetalleAsync(solicitudId, ct);
        SolicitudCambio solicitud = detalle.Solicitud;
        if (comoEstudiante && solicitud.EstudianteId == personaId)
        {
            return detalle;
        }

        if (comoCoordinador
            && await EstaHabilitadoAsync(solicitud, personaId, detalle.ProgramaId, reloj.GetUtcNow(), ct))
        {
            return detalle;
        }

        throw new DomainException(MensajeNoHabilitado, TipoErrorDominio.AutorizacionNegocio);
    }

    /// <summary>Un coordinador habilitado empieza a gestionar una solicitud pendiente.</summary>
    public Task<SolicitudCambioDetalle> PonerEnRevisionAsync(
        Guid solicitudId,
        Guid coordinadorId,
        CancellationToken ct)
    {
        ValidarId(solicitudId, "solicitudId");
        ValidarId(coordinadorId, "coordinadorId");

        return solicitudes.EnTransaccionAsync(async () =>
        {
            (SolicitudCambio solicitud, _) = await BloquearComoCoordinadorAsync(solicitudId, coordinadorId, ct);
            if (solicitud.Estado != EstadoSolicitud.Pendiente)
            {
                throw new ResourceConflictException(solicitud.Estado == EstadoSolicitud.EnRevision
                    ? "La solicitud ya está en revisión."
                    : MensajeConcluida);
            }

            solicitud.PonerEnRevision();
            await solicitudes.GuardarCambiosAsync(ct);
            return await ObtenerDetalleAsync(solicitud.Id, ct);
        }, ct);
    }

    /// <summary>
    /// Aprueba el cambio: cierra la asignación al horario original y crea la
    /// del horario nuevo en el mismo instante y en la misma transacción que la
    /// resolución (RII07). PostgreSQL comprueba RII08, la matrícula y el estado
    /// del horario nuevo; si algo falla no cambia nada.
    /// </summary>
    public Task<SolicitudCambioDetalle> AprobarAsync(
        Guid solicitudId,
        AprobarSolicitudCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(solicitudId, "solicitudId");
        ValidarId(command.CoordinadorId, "coordinadorId");
        ValidarId(command.HorarioNuevoId, "horarioNuevoId");
        if (!string.IsNullOrWhiteSpace(command.Resultado))
        {
            ValidarLongitud(command.Resultado, "resultado");
        }

        return solicitudes.EnTransaccionAsync(async () =>
        {
            (SolicitudCambio solicitud, HorarioSolicitable original) =
                await BloquearComoCoordinadorAsync(solicitudId, command.CoordinadorId, ct);
            AsegurarActiva(solicitud);

            if (command.HorarioNuevoId == solicitud.HorarioOriginalId)
            {
                throw new InvalidRequestException("El horario nuevo debe ser distinto del horario original.");
            }

            HorarioSolicitable nuevo = await ObtenerHorarioAsync(command.HorarioNuevoId, ct);
            if (nuevo.ProgramaId != original.ProgramaId || nuevo.PeriodoAcademico != original.PeriodoAcademico)
            {
                throw new ResourceConflictException(MensajeOtroProgramaOPeriodo);
            }

            if (nuevo.Estado != EstadoHorario.Aprobado)
            {
                throw new ResourceConflictException(MensajeHorarioNoAprobado);
            }

            AsignacionHorario anterior = await solicitudes.ObtenerAsignacionAbiertaAsync(
                    solicitud.EstudianteId, solicitud.HorarioOriginalId, ct)
                ?? throw new ResourceConflictException(MensajeSinAsignacionAbierta);

            // La asignación anterior se cierra antes de crear la nueva: así la
            // nueva no se solapa con ella (RII08), y la solicitud se resuelve
            // al final porque PostgreSQL exige que ambas existan (RII07).
            DateTimeOffset ahora = reloj.GetUtcNow();
            anterior.Cerrar(ahora);
            await solicitudes.GuardarCambiosAsync(ct);

            await solicitudes.AgregarAsignacionAsync(
                AsignacionHorario.Crear(solicitud.EstudianteId, nuevo.Id, ahora), ct);

            solicitud.Aprobar(command.CoordinadorId, nuevo.Id, ahora, command.Resultado);
            await solicitudes.GuardarCambiosAsync(ct);
            return await ObtenerDetalleAsync(solicitud.Id, ct);
        }, ct);
    }

    /// <summary>Rechaza la solicitud sin tocar las asignaciones; el resultado es obligatorio.</summary>
    public Task<SolicitudCambioDetalle> RechazarAsync(
        Guid solicitudId,
        RechazarSolicitudCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(solicitudId, "solicitudId");
        ValidarId(command.CoordinadorId, "coordinadorId");
        ValidarTextoObligatorio(command.Resultado, "resultado");

        return solicitudes.EnTransaccionAsync(async () =>
        {
            (SolicitudCambio solicitud, _) =
                await BloquearComoCoordinadorAsync(solicitudId, command.CoordinadorId, ct);
            AsegurarActiva(solicitud);

            solicitud.Rechazar(command.CoordinadorId, reloj.GetUtcNow(), command.Resultado);
            await solicitudes.GuardarCambiosAsync(ct);
            return await ObtenerDetalleAsync(solicitud.Id, ct);
        }, ct);
    }

    /// <summary>
    /// Cancela una solicitud pendiente o en revisión sin modificar las
    /// asignaciones. Puede hacerlo el estudiante dueño, con motivo opcional, o
    /// un coordinador habilitado, que debe indicarlo y queda como resolutor.
    /// </summary>
    public Task<SolicitudCambioDetalle> CancelarAsync(
        Guid solicitudId,
        CancelarSolicitudCommand command,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidarId(solicitudId, "solicitudId");
        ValidarId(command.PersonaId, "personaId");
        if (!string.IsNullOrWhiteSpace(command.Motivo))
        {
            ValidarLongitud(command.Motivo, "motivo");
        }

        return solicitudes.EnTransaccionAsync(async () =>
        {
            SolicitudCambio solicitud = await BloquearAsync(solicitudId, ct);
            Guid? coordinador;
            if (command.ComoEstudiante && solicitud.EstudianteId == command.PersonaId)
            {
                coordinador = null;
            }
            else if (command.ComoCoordinador && await EstaHabilitadoAsync(
                         solicitud,
                         command.PersonaId,
                         (await ObtenerHorarioAsync(solicitud.HorarioOriginalId, ct)).ProgramaId,
                         reloj.GetUtcNow(),
                         ct))
            {
                coordinador = command.PersonaId;
            }
            else
            {
                throw new DomainException(MensajeNoHabilitado, TipoErrorDominio.AutorizacionNegocio);
            }

            AsegurarActiva(solicitud);
            if (coordinador is not null)
            {
                ValidarTextoObligatorio(command.Motivo, "motivo");
            }

            solicitud.Cancelar(coordinador, reloj.GetUtcNow(), command.Motivo);
            await solicitudes.GuardarCambiosAsync(ct);
            return await ObtenerDetalleAsync(solicitud.Id, ct);
        }, ct);
    }

    private async Task<(SolicitudCambio Solicitud, HorarioSolicitable Original)> BloquearComoCoordinadorAsync(
        Guid solicitudId,
        Guid coordinadorId,
        CancellationToken ct)
    {
        SolicitudCambio solicitud = await BloquearAsync(solicitudId, ct);
        HorarioSolicitable original = await ObtenerHorarioAsync(solicitud.HorarioOriginalId, ct);
        if (!await EstaHabilitadoAsync(solicitud, coordinadorId, original.ProgramaId, reloj.GetUtcNow(), ct))
        {
            throw new DomainException(MensajeNoHabilitado, TipoErrorDominio.AutorizacionNegocio);
        }

        return (solicitud, original);
    }

    /// <summary>
    /// El coordinador asignado al estudiante o el de apoyo, con una
    /// autorización vigente hoy para el programa del horario original.
    /// </summary>
    private async Task<bool> EstaHabilitadoAsync(
        SolicitudCambio solicitud,
        Guid coordinadorId,
        Guid programaId,
        DateTimeOffset ahora,
        CancellationToken ct)
    {
        bool interviene = solicitud.CoordinadorApoyoId == coordinadorId
            || await solicitudes.ObtenerCoordinadorAsignadoAsync(solicitud.EstudianteId, ct) == coordinadorId;
        return interviene
            && await solicitudes.ExisteCoordinadorAsync(coordinadorId, ct)
            && await solicitudes.AtiendeProgramaAsync(coordinadorId, programaId, Hoy(ahora), ct);
    }

    private async Task<SolicitudCambio> BloquearAsync(Guid solicitudId, CancellationToken ct) =>
        await solicitudes.BloquearAsync(solicitudId, ct)
            ?? throw new ResourceNotFoundException($"No existe la solicitud '{solicitudId}'.");

    private async Task<HorarioSolicitable> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        await solicitudes.ObtenerHorarioAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{horarioId}'.");

    private async Task<SolicitudCambioDetalle> ObtenerDetalleAsync(Guid solicitudId, CancellationToken ct) =>
        await solicitudes.ObtenerDetalleAsync(solicitudId, ct)
            ?? throw new ResourceNotFoundException($"No existe la solicitud '{solicitudId}'.");

    private static void AsegurarActiva(SolicitudCambio solicitud)
    {
        if (!solicitud.EstaActiva)
        {
            throw new ResourceConflictException(MensajeConcluida);
        }
    }

    private static void ValidarTextoObligatorio(string? texto, string nombre)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            throw new InvalidRequestException($"El campo {nombre} es obligatorio.");
        }

        ValidarLongitud(texto, nombre);
    }

    private static void ValidarLongitud(string texto, string nombre)
    {
        if (texto.Trim().Length > SolicitudCambio.LongitudMaximaResultado)
        {
            throw new InvalidRequestException(
                $"El {nombre} no puede superar {SolicitudCambio.LongitudMaximaResultado} caracteres.");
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
