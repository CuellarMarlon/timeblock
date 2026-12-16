using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Domain.Asistencias;

namespace Timeblock.Application.Asistencias;

public sealed class AsistenciaService(IAsistenciaRepository asistencias, TimeProvider reloj) : ICasoDeUso
{
    public async Task<Guid> ObtenerProgramaAsync(Guid horarioId, CancellationToken ct)
    {
        ValidarId(horarioId, "horarioId");
        return await asistencias.ObtenerProgramaAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException("El horario indicado no existe.");
    }

    public Task<ResultadoAsistencia> RegistrarAsync(Guid actorId, Guid estudianteId, Guid horarioId, Guid bloqueId,
        DateOnly fecha, EstadoAsistencia? estado, CancellationToken ct)
    {
        ValidarId(actorId, "coordinadorId");
        ValidarId(estudianteId, "estudianteId");
        ValidarId(horarioId, "horarioId");
        ValidarId(bloqueId, "bloqueId");
        if (estado is null || !Enum.IsDefined(estado.Value))
            throw new InvalidRequestException("El estado de asistencia es obligatorio y debe ser válido.");
        return asistencias.RegistrarAsync(actorId, estudianteId, horarioId, bloqueId, fecha, estado.Value, reloj.GetUtcNow(), ct);
    }

    public async Task<AsistenciaConsulta> ObtenerAsync(Guid estudianteId, Guid horarioId, Guid bloqueId, DateOnly fecha, CancellationToken ct)
    {
        ValidarId(estudianteId, "estudianteId"); ValidarId(horarioId, "horarioId"); ValidarId(bloqueId, "bloqueId");
        return await asistencias.ObtenerAsync(estudianteId, horarioId, bloqueId, fecha, ct)
            ?? throw new ResourceNotFoundException("No existe la impartición o una asignación vigente para el estudiante.");
    }

    public Task<PagedResult<AsistenciaEstudiante>> ListarPorImparticionAsync(
        Guid horarioId, Guid bloqueId, DateOnly fecha, int? page, int? pageSize, CancellationToken ct)
    {
        ValidarId(horarioId, "horarioId"); ValidarId(bloqueId, "bloqueId");
        return asistencias.ListarPorImparticionAsync(horarioId, bloqueId, fecha, PageRequest.Create(page, pageSize), ct);
    }

    public Task<PagedResult<Asistencia>> ListarAsync(AsistenciaFilter filtro, int? page, int? pageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (filtro.EstudianteId == Guid.Empty || filtro.HorarioId == Guid.Empty || filtro.BloqueId == Guid.Empty)
            throw new InvalidRequestException("Los identificadores de filtro deben ser válidos.");
        if (filtro.Fecha.HasValue && (filtro.Desde.HasValue || filtro.Hasta.HasValue))
            throw new InvalidRequestException("fecha no puede combinarse con desde ni hasta.");
        if (filtro.Desde > filtro.Hasta) throw new InvalidRequestException("desde no puede ser posterior a hasta.");
        return asistencias.ListarAsync(filtro, PageRequest.Create(page, pageSize), ct);
    }

    private static void ValidarId(Guid id, string nombre)
    {
        if (id == Guid.Empty) throw new InvalidRequestException($"{nombre} no es válido.");
    }
}
