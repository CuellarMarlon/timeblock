using Timeblock.Application.Common.Pagination;

namespace Timeblock.Application.Disponibilidad;

public sealed record ConsultaDisponibilidad(DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin,
    string? Edificio, string? Estado, Guid? ProgramaId, PageRequest Pagina);

public sealed record OcupacionAula(Guid HorarioId, Guid ProgramaId, string ProgramaNombre,
    string Periodo, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin);

public sealed record AulaDisponible(Guid AulaId, string Edificio, int Capacidad, bool Ocupada,
    IReadOnlyList<OcupacionAula> Ocupaciones);

public sealed record ClaseDisponible(Guid AulaId, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin);

public sealed record HorarioDisponible(Guid HorarioId, Guid ProgramaId, string ProgramaNombre,
    string Periodo, string Estado, IReadOnlyList<ClaseDisponible> Clases);

public interface IDisponibilidadRepository
{
    Task<PagedResult<AulaDisponible>> AulasAsync(ConsultaDisponibilidad consulta, CancellationToken ct);
    Task<PagedResult<HorarioDisponible>> HorariosAsync(ConsultaDisponibilidad consulta, CancellationToken ct);
}
