using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Asignaciones;

public interface IAsignacionRepository
{
    Task<HorarioAsignable?> ObtenerHorarioAsync(Guid horarioId, CancellationToken cancellationToken);

    Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken cancellationToken);

    Task<bool> ExisteEstudianteAsync(Guid estudianteId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AutorizacionCoordinador>> ObtenerAutorizacionesAsync(
        Guid coordinadorId,
        Guid programaId,
        CancellationToken cancellationToken);

    /// <summary>De los identificadores indicados, los que tienen perfil de estudiante.</summary>
    Task<IReadOnlySet<Guid>> ObtenerEstudiantesExistentesAsync(
        IReadOnlyCollection<Guid> estudiantesIds,
        CancellationToken cancellationToken);

    /// <summary>De los estudiantes indicados, los matriculados en el programa.</summary>
    Task<IReadOnlySet<Guid>> ObtenerMatriculadosAsync(
        Guid programaId,
        IReadOnlyCollection<Guid> estudiantesIds,
        CancellationToken cancellationToken);

    /// <summary>
    /// Asignaciones de los estudiantes indicados a horarios del programa y
    /// período académico dados, incluido el propio horario.
    /// </summary>
    Task<IReadOnlyList<AsignacionHorario>> ObtenerAsignacionesAsync(
        IReadOnlyCollection<Guid> estudiantesIds,
        Guid programaId,
        string periodoAcademico,
        CancellationToken cancellationToken);

    /// <summary>
    /// Guarda una asignación por separado de las demás. Si PostgreSQL la
    /// rechaza por una regla de integridad (RII08, matrícula o estado del
    /// horario), lanza <see cref="Common.Exceptions.ResourceConflictException"/>
    /// y la asignación no queda pendiente de guardar.
    /// </summary>
    Task AgregarAsync(AsignacionHorario asignacion, CancellationToken cancellationToken);

    /// <summary>La asignación abierta del estudiante a ese horario, para modificarla.</summary>
    Task<AsignacionHorario?> ObtenerAbiertaAsync(
        Guid horarioId,
        Guid estudianteId,
        CancellationToken cancellationToken);

    Task GuardarCambiosAsync(CancellationToken cancellationToken);

    Task<PagedResult<AsignacionDetalle>> ListarAsync(
        AsignacionFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);
}
