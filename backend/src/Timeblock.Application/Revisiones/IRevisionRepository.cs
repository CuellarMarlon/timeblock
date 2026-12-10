using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Revisiones;

public interface IRevisionRepository
{
    /// <summary>La persona tiene perfil de jefe de departamento (JEFE_DEPTO).</summary>
    Task<bool> ExisteJefeAsync(Guid personaId, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda la revisión y mueve el horario a <c>APROBADO</c> o
    /// <c>REQUIERE_REGENERACION</c> en una sola transacción. Si el horario ya no está
    /// en <c>EN_REVISION</c> (por ejemplo, otro jefe se adelantó) no cambia nada y
    /// lanza <see cref="Common.Exceptions.ProblemaRevisionException"/>.
    /// </summary>
    Task RegistrarAsync(Revision revision, CancellationToken cancellationToken);

    /// <summary>
    /// Guarda el horario sustituto (con <see cref="Horario.RevisionOrigenId"/>) y pasa
    /// el original a <c>RECHAZADO</c> en una sola transacción. Si el original ya no está
    /// en <c>REQUIERE_REGENERACION</c> o la revisión ya tiene sustituto, no cambia nada
    /// y lanza <see cref="Common.Exceptions.ProblemaRevisionException"/>.
    /// </summary>
    Task AgregarSustitutoAsync(Horario sustituto, CancellationToken cancellationToken);

    Task<RevisionDetalle?> ObtenerAsync(Guid revisionId, CancellationToken cancellationToken);

    Task<PagedResult<RevisionDetalle>> ListarAsync(
        RevisionFilter filter, PageRequest page, CancellationToken cancellationToken);
}
