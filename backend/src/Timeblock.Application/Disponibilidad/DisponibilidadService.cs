using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;

namespace Timeblock.Application.Disponibilidad;

public sealed class DisponibilidadService(IDisponibilidadRepository disponibilidad) : ICasoDeUso
{
    public Task<PagedResult<AulaDisponible>> AulasAsync(DateOnly? fecha, TimeOnly? inicio, TimeOnly? fin,
        string? edificio, string? estado, int? page, int? pageSize, CancellationToken ct)
    {
        ConsultaDisponibilidad consulta = Validar(fecha, inicio, fin, page, pageSize) with
        {
            Edificio = string.IsNullOrWhiteSpace(edificio) ? null : edificio.Trim(),
            Estado = string.IsNullOrWhiteSpace(estado) ? null : estado.Trim().ToLowerInvariant()
        };
        if (consulta.Estado is not (null or "libre" or "ocupada"))
            throw new InvalidRequestException("estado debe ser libre u ocupada.");
        return disponibilidad.AulasAsync(consulta, ct);
    }

    public Task<PagedResult<HorarioDisponible>> HorariosAsync(DateOnly? fecha, TimeOnly? inicio, TimeOnly? fin,
        Guid? programaId, int? page, int? pageSize, CancellationToken ct)
    {
        if (programaId == Guid.Empty) throw new InvalidRequestException("programaId no es válido.");
        return disponibilidad.HorariosAsync(Validar(fecha, inicio, fin, page, pageSize) with { ProgramaId = programaId }, ct);
    }

    private static ConsultaDisponibilidad Validar(DateOnly? fecha, TimeOnly? inicio, TimeOnly? fin, int? page, int? pageSize)
    {
        if (!fecha.HasValue || !inicio.HasValue || !fin.HasValue)
            throw new InvalidRequestException("fecha, horaInicio y horaFin son obligatorios.");
        if (inicio.Value >= fin.Value)
            throw new InvalidRequestException("horaInicio debe ser anterior a horaFin.");
        return new ConsultaDisponibilidad(fecha.Value, inicio.Value, fin.Value, null, null, null, PageRequest.Create(page, pageSize));
    }
}
