using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Cuentas;

/// <summary>Casos de uso de cuentas vinculadas a personas existentes.</summary>
public sealed class CuentasService(
    ICuentaRepository cuentas,
    IPersonaRepository personas,
    IContrasenas contrasenas) : ICasoDeUso
{
    public async Task<CuentaCreada> CrearParaPersonaAsync(
        Guid personaId,
        string? usuario,
        string? contrasena,
        CancellationToken cancellationToken)
    {
        if (personaId == Guid.Empty)
        {
            throw new InvalidRequestException("El identificador de la persona no es válido.");
        }

        if (string.IsNullOrWhiteSpace(usuario))
        {
            throw new InvalidRequestException("El usuario es obligatorio.");
        }

        if (string.IsNullOrEmpty(contrasena))
        {
            throw new InvalidRequestException("La contraseña es obligatoria.");
        }

        string usuarioNormalizado = usuario.Trim();
        Persona persona = await personas.ObtenerAsync(personaId, cancellationToken)
            ?? throw new ResourceNotFoundException("La persona indicada no existe.");

        if (!persona.Activo)
        {
            throw new ResourceConflictException("No se puede crear una cuenta para una persona inactiva.");
        }

        if (await cuentas.ObtenerPorUsuarioAsync(usuarioNormalizado, cancellationToken) is not null)
        {
            throw new ResourceConflictException("El usuario ya está en uso.");
        }

        if (await cuentas.ObtenerPorPersonaAsync(personaId, cancellationToken) is not null)
        {
            throw new ResourceConflictException("La persona ya tiene una cuenta.");
        }

        string hash = contrasenas.GenerarHash(contrasena);
        Cuenta cuenta = Cuenta.CrearParaPersona(Guid.NewGuid(), usuarioNormalizado, hash, personaId);
        await cuentas.AgregarAsync(cuenta, cancellationToken);

        // No se entrega el hash en el resultado que podrán usar los endpoints.
        return new CuentaCreada(cuenta.Id, cuenta.Usuario, personaId, cuenta.Activa);
    }
}

public sealed record CuentaCreada(Guid Id, string Usuario, Guid PersonaId, bool Activa);
