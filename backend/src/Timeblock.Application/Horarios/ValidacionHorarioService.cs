using Timeblock.Application.Common.Exceptions;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Horarios;

public sealed class ValidacionHorarioService(
    IHorarioRepository horarios, IValidacionHorarioRepository validaciones, TimeProvider reloj) : ICasoDeUso
{
    public async Task<ValidacionHorario> ObtenerAsync(Guid horarioId, CancellationToken ct)
    {
        if (horarioId == Guid.Empty) throw new InvalidRequestException("El identificador del horario no es válido.");
        return await validaciones.ObtenerAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException("El horario no tiene una validación registrada.");
    }

    public async Task CambiarEstadoAsync(Guid horarioId, Guid actorId, AccionHorario accion, CancellationToken ct)
    {
        ValidarIds(horarioId, actorId);
        Horario horario = await horarios.ObtenerAsync(horarioId, ct)
            ?? throw new ResourceNotFoundException("El horario indicado no existe.");
        if (horario.CoordinadorId != actorId)
            throw new DomainException("Solo el creador puede modificar el estado del horario.", TipoErrorDominio.AutorizacionNegocio);

        if (accion == AccionHorario.Enviar)
        {
            // Comprueba integridad antes de pasar al repositorio, que vuelve a
            // comparar esta versión bajo bloqueo antes de cambiar el estado.
            if (horario.Estado != EstadoHorario.Generado || horario.Bloques.Count == 0 || horario.Bloques.Any(b => !b.EstaCompleta))
                throw new ResourceConflictException("El horario debe estar generado y tener imparticiones completas.");
            PeriodoAcademico periodo;
            try { periodo = PeriodoAcademico.Parse(horario.PeriodoAcademico); }
            catch (DomainException ex) { throw new ResourceConflictException("El período del horario no es válido.", ex); }
            if (horario.Bloques.Any(b => !periodo.Contiene(b.Fecha)))
                throw new ResourceConflictException("El horario contiene imparticiones fuera del período.");

            if (horario.CantidadImparticionesSolicitada is { } cantidad && horario.ProporcionTeoria is { } teoria &&
                horario.ProporcionPractica is { } practica && horario.ProporcionLaboratorio is { } laboratorio &&
                horario.CoberturaSolicitada is { } cobertura && horario.ComplejidadSolicitada is { } complejidad)
            {
                IReadOnlyList<BloqueContenido> bloques = await horarios.ObtenerBloquesAsync(
                    horario.Bloques.Select(b => b.BloqueId).Distinct().ToArray(), ct);
                var porId = bloques.ToDictionary(b => b.Id);
                if (horario.Bloques.Any(b => !porId.ContainsKey(b.BloqueId)))
                    throw new ResourceConflictException("El horario contiene bloques inexistentes.");
                var clases = horario.Bloques.Select(b => new ClaseProgramada(porId[b.BloqueId], b.Fecha,
                    b.HoraInicio!.Value, b.HoraFin!.Value, b.AulaId!.Value)).ToArray();
                var criterios = new ParametrosGeneracion(cantidad, teoria, practica, laboratorio, cobertura, complejidad);
                if (ValidadorProgramacion.Validar(criterios, periodo, clases).Count > 0)
                    throw new ResourceConflictException("La programación no cumple los criterios del horario.");
            }
        }

        await validaciones.CambiarEstadoAsync(horario, actorId,
            DateOnly.FromDateTime(reloj.GetUtcNow().UtcDateTime), accion, ct);
    }

    public Task<ValidacionHorario> ValidarAsync(Guid horarioId, Guid actorId, string? observaciones, CancellationToken ct)
    {
        ValidarIds(horarioId, actorId);
        return validaciones.ValidarAsync(horarioId, actorId, reloj.GetUtcNow(), observaciones, ct);
    }

    private static void ValidarIds(Guid horarioId, Guid actorId)
    {
        if (horarioId == Guid.Empty || actorId == Guid.Empty)
            throw new InvalidRequestException("Los identificadores del horario y el coordinador deben ser válidos.");
    }
}
