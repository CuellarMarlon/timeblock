using Timeblock.Domain.Common;

namespace Timeblock.Domain.Personas;

/// <summary>
/// Cambios que deben guardarse juntos al actualizar una autorización.
/// La autorización original no se modifica al calcular el plan.
/// </summary>
public sealed record PlanCambioAutorizacion(
    DateOnly? FechaFinOriginal,
    bool PuedeGenerarOriginal,
    bool PuedeValidarOriginal,
    AutorizacionCoordinador? NuevaAutorizacion)
{
    public static PlanCambioAutorizacion Calcular(
        AutorizacionCoordinador actual,
        DateOnly hoy,
        DateOnly? fechaFin,
        bool puedeGenerar,
        bool puedeValidar)
    {
        ArgumentNullException.ThrowIfNull(actual);

        if (fechaFin < actual.FechaInicio)
        {
            throw new DomainException("La fecha de fin no puede ser anterior a la fecha de inicio.");
        }

        if (actual.FechaFin is { } finActual && finActual < hoy)
        {
            throw new DomainException(
                "No se puede modificar una autorización que ya venció.", TipoErrorDominio.Conflicto);
        }

        // Una autorización todavía no vigente puede corregirse antes de que empiece.
        if (actual.FechaInicio > hoy)
        {
            return new(fechaFin, puedeGenerar, puedeValidar, null);
        }

        if (fechaFin < hoy)
        {
            throw new DomainException(
                "No se puede terminar retroactivamente una autorización vigente.", TipoErrorDominio.Conflicto);
        }

        bool cambiaronPermisos = actual.PuedeGenerar != puedeGenerar || actual.PuedeValidar != puedeValidar;
        if (!cambiaronPermisos)
        {
            return new(fechaFin, actual.PuedeGenerar, actual.PuedeValidar, null);
        }

        // No afirmar que se cambiaron permisos que no llegarían a aplicarse.
        if (fechaFin == hoy)
        {
            throw new DomainException(
                "La autorización termina hoy. Para cambiar los permisos desde mañana, crea o edita el período correspondiente.",
                TipoErrorDominio.Conflicto);
        }

        if (hoy == DateOnly.MaxValue)
        {
            throw new DomainException(
                "Los nuevos permisos deben poder entrar en vigor después de hoy.", TipoErrorDominio.Conflicto);
        }

        var nueva = new AutorizacionCoordinador(
            actual.CoordinadorId,
            actual.ProgramaId,
            hoy.AddDays(1),
            fechaFin,
            puedeGenerar,
            puedeValidar);

        return new(hoy, actual.PuedeGenerar, actual.PuedeValidar, nueva);
    }
}
