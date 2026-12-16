using System.Reflection;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Solicitudes;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Personas;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Application.Tests.Solicitudes;

/// <summary>Repositorio en memoria de solicitudes de cambio, compartido con las pruebas de Api.</summary>
public sealed class FakeSolicitudCambioRepository : ISolicitudCambioRepository
{
    public Dictionary<Guid, HorarioSolicitable> Horarios { get; } = [];

    /// <summary>Estudiante y su coordinador asignado.</summary>
    public Dictionary<Guid, Guid> Estudiantes { get; } = [];

    /// <summary>Coordinadores activos, con su nombre y especialidad.</summary>
    public Dictionary<Guid, CoordinadorApoyo> Coordinadores { get; } = [];

    public List<AutorizacionCoordinador> Autorizaciones { get; } = [];

    public List<AsignacionHorario> Asignaciones { get; } = [];

    public List<SolicitudCambio> Solicitudes { get; } = [];

    /// <summary>Si se indica, el alta falla como si PostgreSQL la rechazara con ese motivo.</summary>
    public string? RechazoAlGuardar { get; set; }

    public int Guardados { get; private set; }

    public HorarioSolicitable AgregarHorario(Guid programaId, string periodo = "2026-2027")
    {
        var horario = new HorarioSolicitable(Guid.NewGuid(), programaId, periodo);
        Horarios.Add(horario.Id, horario);
        return horario;
    }

    public Guid AgregarCoordinador(string nombre, Guid? programaAtendido = null, DateOnly? desde = null)
    {
        Guid id = Guid.NewGuid();
        Coordinadores.Add(id, new CoordinadorApoyo(id, nombre, "Matemática"));
        if (programaAtendido is { } programa)
        {
            Autorizaciones.Add(new AutorizacionCoordinador(
                id, programa, desde ?? new DateOnly(2026, 9, 1), null, false, false));
        }

        return id;
    }

    public Guid AgregarEstudiante(Guid coordinadorAsignado)
    {
        Guid id = Guid.NewGuid();
        Estudiantes.Add(id, coordinadorAsignado);
        return id;
    }

    public void Asignar(Guid estudianteId, Guid horarioId, DateTimeOffset desde, DateTimeOffset? hasta = null)
    {
        var asignacion = AsignacionHorario.Crear(estudianteId, horarioId, desde);
        if (hasta is { } fin)
        {
            asignacion.Cerrar(fin);
        }

        Asignaciones.Add(asignacion);
    }

    /// <summary>Lleva la solicitud a otro estado, como haría la gestión de M6-20.</summary>
    public static void FijarEstado(SolicitudCambio solicitud, EstadoSolicitud estado) =>
        typeof(SolicitudCambio)
            .GetProperty(nameof(SolicitudCambio.Estado), BindingFlags.Instance | BindingFlags.Public)!
            .SetValue(solicitud, estado);

    public Task<HorarioSolicitable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        Task.FromResult(Horarios.GetValueOrDefault(horarioId));

    public Task<Guid?> ObtenerCoordinadorAsignadoAsync(Guid estudianteId, CancellationToken ct) =>
        Task.FromResult(Estudiantes.TryGetValue(estudianteId, out Guid coordinador) ? coordinador : (Guid?)null);

    public Task<bool> TieneAsignacionVigenteAsync(
        Guid estudianteId,
        Guid horarioId,
        DateTimeOffset instante,
        CancellationToken ct) =>
        Task.FromResult(Asignaciones.Any(asignacion => asignacion.EstudianteId == estudianteId
            && asignacion.HorarioId == horarioId
            && asignacion.EstaVigenteEn(instante)));

    public Task<bool> ExisteSolicitudActivaAsync(Guid estudianteId, Guid horarioOriginalId, CancellationToken ct) =>
        Task.FromResult(Solicitudes.Any(solicitud => solicitud.EstudianteId == estudianteId
            && solicitud.HorarioOriginalId == horarioOriginalId
            && solicitud.EstaActiva));

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct) =>
        Task.FromResult(Coordinadores.ContainsKey(coordinadorId));

    public Task<bool> AtiendeProgramaAsync(Guid coordinadorId, Guid programaId, DateOnly fecha, CancellationToken ct) =>
        Task.FromResult(Atiende(coordinadorId, programaId, fecha));

    public Task<IReadOnlyList<CoordinadorApoyo>> ListarCoordinadoresDelProgramaAsync(
        Guid programaId,
        DateOnly fecha,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CoordinadorApoyo>>(Coordinadores.Values
            .Where(coordinador => Atiende(coordinador.Id, programaId, fecha))
            .OrderBy(coordinador => coordinador.Nombre, StringComparer.Ordinal)
            .ToList());

    public Task AgregarAsync(SolicitudCambio solicitud, CancellationToken ct)
    {
        if (RechazoAlGuardar is { } motivo)
        {
            throw new ResourceConflictException(motivo);
        }

        Solicitudes.Add(solicitud);
        Guardados++;
        return Task.CompletedTask;
    }

    public Task<SolicitudCambio?> ObtenerAsync(Guid solicitudId, CancellationToken ct) =>
        Task.FromResult(Solicitudes.SingleOrDefault(solicitud => solicitud.Id == solicitudId));

    public Task<SolicitudCambioDetalle?> ObtenerDetalleAsync(Guid solicitudId, CancellationToken ct) =>
        Task.FromResult(Solicitudes
            .Where(solicitud => solicitud.Id == solicitudId)
            .Select(Detalle)
            .SingleOrDefault());

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        Guardados++;
        return Task.CompletedTask;
    }

    public Task<PagedResult<SolicitudCambioDetalle>> ListarAsync(
        SolicitudCambioFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        List<SolicitudCambioDetalle> filtradas = Solicitudes
            .Where(solicitud => solicitud.EstudianteId == filter.EstudianteId
                && (filter.Estado is null || solicitud.Estado == filter.Estado)
                && (filter.HorarioOriginalId is null || solicitud.HorarioOriginalId == filter.HorarioOriginalId))
            .OrderByDescending(solicitud => solicitud.FechaSolicitud)
            .ThenBy(solicitud => solicitud.Id)
            .Select(Detalle)
            .ToList();

        return Task.FromResult(new PagedResult<SolicitudCambioDetalle>(
            filtradas.Skip((page.Page - 1) * page.PageSize).Take(page.PageSize).ToList(),
            page.Page,
            page.PageSize,
            filtradas.Count));
    }

    private SolicitudCambioDetalle Detalle(SolicitudCambio solicitud)
    {
        HorarioSolicitable horario = Horarios[solicitud.HorarioOriginalId];
        string? nombreApoyo = solicitud.CoordinadorApoyoId is { } apoyo
            ? Coordinadores.GetValueOrDefault(apoyo)?.Nombre
            : null;
        return new SolicitudCambioDetalle(solicitud, horario.ProgramaId, horario.PeriodoAcademico, nombreApoyo);
    }

    private bool Atiende(Guid coordinadorId, Guid programaId, DateOnly fecha) =>
        Autorizaciones.Any(autorizacion => autorizacion.CoordinadorId == coordinadorId
            && autorizacion.ProgramaId == programaId
            && autorizacion.EstaVigenteEn(fecha));
}
