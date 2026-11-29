using Timeblock.Domain.Cuentas;

namespace Timeblock.Application.Cuentas;

/// <summary>
/// Operaciones de persistencia que necesitarán los casos de uso de cuentas.
/// Las cuentas consultadas quedan disponibles para modificar y guardar.
/// </summary>
public interface ICuentaRepository
{
    Task<Cuenta?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken);

    Task<Cuenta?> ObtenerPorUsuarioAsync(string usuario, CancellationToken cancellationToken);

    Task<Cuenta?> ObtenerPorPersonaAsync(Guid personaId, CancellationToken cancellationToken);

    Task<Cuenta?> ObtenerAdministradoraAsync(CancellationToken cancellationToken);

    Task AgregarAsync(Cuenta cuenta, CancellationToken cancellationToken);

    Task GuardarCambiosAsync(CancellationToken cancellationToken);
}
