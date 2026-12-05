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

    public async Task CambiarEstadoAsync(Guid cuentaId, bool activa, CancellationToken ct)
    {
        Cuenta cuenta = await ObtenerCuentaAsync(cuentaId, ct);
        cuenta.CambiarEstado(activa);
        await cuentas.GuardarCambiosAsync(ct);
    }

    public async Task<CuentaResumen> ObtenerAsync(Guid cuentaId, CancellationToken ct)
    {
        Cuenta cuenta = await ObtenerCuentaAsync(cuentaId, ct);
        return new CuentaResumen(cuenta.Id, cuenta.Usuario, cuenta.PersonaId, cuenta.Activa, cuenta.EsAdministradora);
    }

    public async Task RestablecerContrasenaAsync(Guid cuentaId, string? nueva, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(nueva))
        {
            throw new InvalidRequestException("La contraseña nueva es obligatoria.");
        }

        Cuenta cuenta = await ObtenerCuentaAsync(cuentaId, ct);
        cuenta.CambiarHashContrasena(contrasenas.GenerarHash(nueva));
        await cuentas.GuardarCambiosAsync(ct);
    }

    private async Task<Cuenta> ObtenerCuentaAsync(Guid cuentaId, CancellationToken ct)
    {
        if (cuentaId == Guid.Empty)
        {
            throw new InvalidRequestException("El identificador de la cuenta no es válido.");
        }

        return await cuentas.ObtenerPorIdAsync(cuentaId, ct)
            ?? throw new ResourceNotFoundException("La cuenta indicada no existe.");
    }
}

public sealed record CuentaCreada(Guid Id, string Usuario, Guid PersonaId, bool Activa);

public sealed record CuentaResumen(Guid Id, string Usuario, Guid? PersonaId, bool Activa, bool EsAdministradora);
