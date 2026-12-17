using Timeblock.Application.Common.Exceptions;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Application.Cuentas;

/// <summary>
/// Inicializa y recupera la cuenta administrativa desde un comando local.
/// Estos métodos no constituyen un endpoint público de la API.
/// </summary>
public sealed class AdministradoraService(
    ICuentaRepository cuentas,
    IContrasenas contrasenas) : ICasoDeUso
{
    /// <returns>True si se creó; false si ya existía una administradora.</returns>
    public async Task<bool> InicializarAsync(
        string? usuario,
        string? contrasena,
        CancellationToken cancellationToken)
    {
        if (await cuentas.ObtenerAdministradoraAsync(cancellationToken) is not null)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(usuario))
        {
            throw new InvalidRequestException("El usuario de la administradora es obligatorio.");
        }

        ValidarContrasena(contrasena);
        string usuarioNormalizado = usuario.Trim();
        if (await cuentas.ObtenerPorUsuarioAsync(usuarioNormalizado, cancellationToken) is not null)
        {
            throw new ResourceConflictException("El usuario indicado ya está en uso.");
        }

        string hash = contrasenas.GenerarHash(contrasena!);
        Cuenta administradora = Cuenta.CrearAdministradora(Guid.NewGuid(), usuarioNormalizado, hash);
        try
        {
            await cuentas.AgregarAsync(administradora, cancellationToken);
            return true;
        }
        catch (ResourceConflictException)
        {
            // Otra inicialización pudo crear la administradora después de la consulta.
            if (await cuentas.ObtenerAdministradoraAsync(cancellationToken) is not null)
            {
                return false;
            }

            throw;
        }
    }

    /// <summary>Restablece la contraseña y reactiva la administradora si está inactiva.</summary>
    public async Task RecuperarAccesoAsync(string? contrasena, CancellationToken cancellationToken)
    {
        ValidarContrasena(contrasena);
        Cuenta cuenta = await cuentas.ObtenerAdministradoraAsync(cancellationToken)
            ?? throw new ResourceNotFoundException("No existe una cuenta administrativa para recuperar.");

        cuenta.CambiarHashContrasena(contrasenas.GenerarHash(contrasena!));
        cuenta.CambiarEstado(true);
        await cuentas.GuardarCambiosAsync(cancellationToken);
    }

    private static void ValidarContrasena(string? contrasena)
    {
        if (string.IsNullOrEmpty(contrasena))
        {
            throw new InvalidRequestException("La contraseña de la administradora es obligatoria.");
        }
    }
}
