using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asistencias;

namespace Timeblock.Application.Asistencias;

public sealed record AsistenciaFilter(Guid? EstudianteId, Guid? HorarioId, Guid? BloqueId,
    DateOnly? Fecha, DateOnly? Desde, DateOnly? Hasta, EstadoAsistencia? Estado,
    Guid? CoordinadorConAcceso, DateOnly FechaAutorizacion);

public sealed record ResultadoAsistencia(Asistencia Asistencia, bool Creada);
public sealed record AsistenciaEstudiante(Guid EstudianteId, string NombreEstudiante, EstadoAsistencia? Estado);
public sealed record AsistenciaConsulta(Guid HorarioId, Guid BloqueId, DateOnly Fecha, Guid EstudianteId, EstadoAsistencia? Estado);

public interface IAsistenciaRepository
{
    Task<Guid?> ObtenerProgramaAsync(Guid horarioId, CancellationToken ct);
    Task<ResultadoAsistencia> RegistrarAsync(Guid actorId, Guid estudianteId, Guid horarioId, Guid bloqueId,
        DateOnly fecha, EstadoAsistencia estado, DateTimeOffset ahora, CancellationToken ct);
    Task<AsistenciaConsulta?> ObtenerAsync(Guid estudianteId, Guid horarioId, Guid bloqueId, DateOnly fecha, CancellationToken ct);
    Task<PagedResult<AsistenciaEstudiante>> ListarPorImparticionAsync(Guid horarioId, Guid bloqueId, DateOnly fecha, PageRequest page, CancellationToken ct);
    Task<PagedResult<Asistencia>> ListarAsync(AsistenciaFilter filtro, PageRequest page, CancellationToken ct);
}
