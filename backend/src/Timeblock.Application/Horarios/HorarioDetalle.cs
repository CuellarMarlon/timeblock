using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Horarios;

public sealed record HorarioDetalle(
    Horario Horario,
    IReadOnlyList<BloqueEnHorarioDetalle> Bloques)
{
    /// Cantidad de imparticiones; las repeticiones en fechas distintas cuentan.
    public int CantTotalBloques => Horario.CantidadImparticionesSolicitada ?? Bloques.Count;
}

public sealed record BloqueEnHorarioDetalle(
    BloqueEnHorario Asociacion,
    BloqueContenido Bloque);
