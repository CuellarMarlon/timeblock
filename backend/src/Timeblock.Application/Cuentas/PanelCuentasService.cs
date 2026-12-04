using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Cuentas;

public sealed class PanelCuentasService(
    IPanelCuentasRepository panel,
    ICuentaRepository cuentas,
    PersonasService personas,
    IContrasenas contrasenas) : ICasoDeUso
{
    public Task<PagedResult<CuentaResumen>> ListarAsync(Guid? personaId, int page, int pageSize, CancellationToken ct)
    {
        if (page < 1 || pageSize < 1 || pageSize > 100 || page - 1 > int.MaxValue / pageSize)
            throw new InvalidRequestException("page debe ser >= 1 y pageSize debe estar entre 1 y 100.");
        if (personaId == Guid.Empty)
            throw new InvalidRequestException("El identificador de la persona no es válido.");
        return panel.ListarAsync(personaId, page, pageSize, ct);
    }

    public async Task<PersonaYCuentaCreada> CrearAsync(
        CrearPersonaCommand personaCommand, string? usuario, string? contrasena, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(usuario))
            throw new InvalidRequestException("El usuario es obligatorio.");
        if (string.IsNullOrEmpty(contrasena))
            throw new InvalidRequestException("La contraseña es obligatoria.");

        string usuarioNormalizado = usuario.Trim();
        Persona persona = await personas.PrepararAsync(personaCommand, ct);
        if (await cuentas.ObtenerPorUsuarioAsync(usuarioNormalizado, ct) is not null)
            throw new ResourceConflictException("El usuario ya está en uso.");

        Cuenta cuenta = Cuenta.CrearParaPersona(Guid.NewGuid(), usuarioNormalizado,
            contrasenas.GenerarHash(contrasena), persona.Id);
        await panel.AgregarPersonaYCuentaAsync(persona, cuenta, ct);
        return new PersonaYCuentaCreada(persona,
            new CuentaCreada(cuenta.Id, cuenta.Usuario, persona.Id, cuenta.Activa));
    }
}

public sealed record PersonaYCuentaCreada(Persona Persona, CuentaCreada Cuenta);
