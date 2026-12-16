using System.Security.Claims;
using Timeblock.Application.Reportes;

namespace Timeblock.Api.Authentication;

/// <summary>
/// Reglas de alcance de los reportes (M6-23), compartidas por la consulta JSON,
/// los gráficos y la exportación a PDF para que ninguna de ellas pueda dar más
/// acceso que otra. El jefe consulta todos los programas; el coordinador solo los
/// que atiende con una autorización vigente.
/// </summary>
public sealed class AccesoReportes(IActorActual actor)
{
    public bool EsSoloCoordinador(ClaimsPrincipal usuario) =>
        usuario.IsInRole("coordinador") && !usuario.IsInRole("jefeDepartamento");

    public AlcanceReporte Alcance(ClaimsPrincipal usuario) =>
        EsSoloCoordinador(usuario)
            ? new AlcanceReporte(actor.PersonaId, actor.FechaUtc)
            : AlcanceReporte.Global;

    /// <summary>
    /// <c>false</c> si el usuario es coordinador y alguno de los programas no lo
    /// atiende. Se comprueba antes de comprobar que el programa exista.
    /// </summary>
    public async Task<bool> PuedeConsultarAsync(
        ClaimsPrincipal usuario, IEnumerable<Guid> programas, CancellationToken ct)
    {
        if (!EsSoloCoordinador(usuario)) return true;

        foreach (Guid programa in programas.Where(programa => programa != Guid.Empty))
        {
            if (!await actor.AtiendeProgramaAsync(programa, ct)) return false;
        }
        return true;
    }
}
