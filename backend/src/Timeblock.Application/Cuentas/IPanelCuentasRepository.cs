using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Cuentas;

public interface IPanelCuentasRepository
{
    Task<PagedResult<CuentaResumen>> ListarAsync(Guid? personaId, int page, int pageSize, CancellationToken ct);

    /// <summary>Persiste persona, perfil y cuenta de forma atómica.</summary>
    Task AgregarPersonaYCuentaAsync(Persona persona, Cuenta cuenta, CancellationToken ct);
}
