using Timeblock.Application.Asignaciones;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Asignaciones;

/// <summary>Repositorio en memoria de asignaciones, compartido con las pruebas de Api.</summary>
public sealed class FakeAsignacionRepository : IAsignacionRepository
{
    public Dictionary<Guid, HorarioAsignable> Horarios { get; } = [];

    public HashSet<Guid> Coordinadores { get; } = [];

    public HashSet<Guid> Estudiantes { get; } = [];

    public HashSet<(Guid EstudianteId, Guid ProgramaId)> Matriculas { get; } = [];

    public List<AutorizacionCoordinador> Autorizaciones { get; } = [];

    public List<AsignacionHorario> Asignaciones { get; } = [];

    /// <summary>Estudiantes cuyo guardado falla como si PostgreSQL lo rechazara.</summary>
    public Dictionary<Guid, string> RechazosAlGuardar { get; } = [];

    public int Guardados { get; private set; }

    public HorarioAsignable AgregarHorario(
        Guid programaId,
        string periodo = "2026-2027",
        EstadoHorario estado = EstadoHorario.Aprobado)
    {
        var horario = new HorarioAsignable(Guid.NewGuid(), programaId, periodo, estado);
        Horarios.Add(horario.Id, horario);
        return horario;
    }

    public Guid AgregarEstudianteMatriculado(Guid programaId)
    {
        Guid estudiante = Guid.NewGuid();
        Estudiantes.Add(estudiante);
        Matriculas.Add((estudiante, programaId));
        return estudiante;
    }

    public Task<HorarioAsignable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken ct) =>
        Task.FromResult(Horarios.GetValueOrDefault(horarioId));

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct) =>
        Task.FromResult(Coordinadores.Contains(coordinadorId));

    public Task<bool> ExisteEstudianteAsync(Guid estudianteId, CancellationToken ct) =>
        Task.FromResult(Estudiantes.Contains(estudianteId));

    public Task<IReadOnlyList<AutorizacionCoordinador>> ObtenerAutorizacionesAsync(
        Guid coordinadorId,
        Guid programaId,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AutorizacionCoordinador>>(Autorizaciones
            .Where(a => a.CoordinadorId == coordinadorId && a.ProgramaId == programaId)
            .ToList());

    public Task<IReadOnlySet<Guid>> ObtenerEstudiantesExistentesAsync(
        IReadOnlyCollection<Guid> estudiantesIds,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(estudiantesIds.Where(Estudiantes.Contains).ToHashSet());

    public Task<IReadOnlySet<Guid>> ObtenerMatriculadosAsync(
        Guid programaId,
        IReadOnlyCollection<Guid> estudiantesIds,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<Guid>>(
            estudiantesIds.Where(id => Matriculas.Contains((id, programaId))).ToHashSet());

    public Task<IReadOnlyList<AsignacionHorario>> ObtenerAsignacionesAsync(
        IReadOnlyCollection<Guid> estudiantesIds,
        Guid programaId,
        string periodoAcademico,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<AsignacionHorario>>(Asignaciones
            .Where(a => estudiantesIds.Contains(a.EstudianteId)
                && Horarios.TryGetValue(a.HorarioId, out HorarioAsignable? h)
                && h.ProgramaId == programaId
                && h.PeriodoAcademico == periodoAcademico)
            .ToList());

    public Task AgregarAsync(AsignacionHorario asignacion, CancellationToken ct)
    {
        if (RechazosAlGuardar.TryGetValue(asignacion.EstudianteId, out string? motivo))
        {
            throw new ResourceConflictException(motivo);
        }

        Asignaciones.Add(asignacion);
        Guardados++;
        return Task.CompletedTask;
    }

    public Task<AsignacionHorario?> ObtenerAbiertaAsync(Guid horarioId, Guid estudianteId, CancellationToken ct) =>
        Task.FromResult(Asignaciones.SingleOrDefault(a =>
            a.HorarioId == horarioId && a.EstudianteId == estudianteId && a.EstaAbierta));

    public Task GuardarCambiosAsync(CancellationToken ct)
    {
        Guardados++;
        return Task.CompletedTask;
    }

    public Task<PagedResult<AsignacionDetalle>> ListarAsync(
        AsignacionFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        List<AsignacionDetalle> filtradas = Asignaciones
            .Where(a => filter.HorarioId is not { } h || a.HorarioId == h)
            .Where(a => filter.EstudianteId is not { } e || a.EstudianteId == e)
            .Where(a => filter.Vigentes is not { } v || a.EstaVigenteEn(filter.Instante) == v)
            .Where(a => filter.CoordinadorConAcceso is not { } c || Autorizaciones.Any(autorizacion =>
                autorizacion.CoordinadorId == c
                && autorizacion.ProgramaId == Horarios[a.HorarioId].ProgramaId
                && autorizacion.EstaVigenteEn(filter.AccesoEn!.Value)))
            .OrderByDescending(a => a.FechaAsignacion)
            .ThenBy(a => a.EstudianteId)
            .Select(a => new AsignacionDetalle(
                a, Horarios[a.HorarioId].ProgramaId, Horarios[a.HorarioId].PeriodoAcademico))
            .ToList();

        return Task.FromResult(PagedResult<AsignacionDetalle>.Create(
            filtradas.Skip(page.Skip).Take(page.PageSize).ToList(), page, filtradas.Count));
    }
}
