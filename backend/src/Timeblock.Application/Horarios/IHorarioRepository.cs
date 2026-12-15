using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Horarios;

public interface IHorarioRepository
{
    Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken cancellationToken);

    Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<AutorizacionCoordinador>> ObtenerAutorizacionesAsync(
        Guid coordinadorId,
        Guid programaId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<BloqueContenido>> ObtenerBloquesAsync(
        IReadOnlyCollection<Guid> bloquesIds,
        CancellationToken cancellationToken);

    /// <summary>Devuelve los identificadores indicados que existen en AULA.</summary>
    Task<IReadOnlySet<Guid>> ObtenerAulasExistentesAsync(
        IReadOnlyCollection<Guid> aulasIds,
        CancellationToken cancellationToken);

    /// <summary>Identificadores de todas las aulas, entre las que elige el generador.</summary>
    Task<IReadOnlyList<Guid>> ObtenerAulasAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Imparticiones completas de otros horarios en el rango de fechas, que ocupan
    /// aulas. <paramref name="excluirHorarioId"/> omite las de un horario que se está regenerando.
    /// </summary>
    Task<IReadOnlyList<ImparticionOcupada>> ObtenerImparticionesOcupadasAsync(
        DateOnly desde,
        DateOnly hasta,
        Guid? excluirHorarioId,
        CancellationToken cancellationToken);

    /// <summary>Guarda el horario con todas sus imparticiones en una sola transacción.</summary>
    Task AgregarAsync(Horario horario, CancellationToken cancellationToken);

    /// <summary>
    /// Sustituye atómicamente período, criterios e imparticiones del horario. Si
    /// falla, conserva la versión anterior.
    /// </summary>
    Task ReemplazarProgramacionAsync(
        Horario versionEsperada,
        PeriodoAcademico periodo,
        ParametrosGeneracion parametros,
        IReadOnlyList<ClaseProgramada> clases,
        CancellationToken cancellationToken);

    Task<Horario?> ObtenerAsync(Guid horarioId, CancellationToken cancellationToken);

    Task<PagedResult<Horario>> ListarAsync(
        HorarioFilter filter,
        PageRequest page,
        CancellationToken cancellationToken);
}
