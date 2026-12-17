using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Cuentas;

/// <summary>Comprueba credenciales y el estado actual de las cuentas.</summary>
public sealed class SesionesService(
    ICuentaRepository cuentas,
    IPersonaRepository personas,
    IContrasenas contrasenas) : ICasoDeUso
{
    public async Task<SesionActual?> IniciarAsync(string? usuario, string? contrasena, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(usuario) || string.IsNullOrEmpty(contrasena))
        {
            throw new InvalidRequestException("El usuario y la contraseña son obligatorios.");
        }

        Cuenta? cuenta = await cuentas.ObtenerPorUsuarioAsync(usuario.Trim(), ct);
        if (cuenta is null || !cuenta.Activa)
        {
            return null;
        }

        ResultadoVerificacionContrasena resultado = contrasenas.Verificar(cuenta.HashContrasena, contrasena);
        if (resultado == ResultadoVerificacionContrasena.Incorrecta)
        {
            return null;
        }

        SesionActual? sesion = await CrearSesionAsync(cuenta, ct);
        if (sesion is null)
        {
            return null;
        }

        if (resultado == ResultadoVerificacionContrasena.CorrectaRequiereActualizacion)
        {
            cuenta.CambiarHashContrasena(contrasenas.GenerarHash(contrasena));
            await cuentas.GuardarCambiosAsync(ct);
            sesion = sesion with { VersionSeguridad = cuenta.VersionSeguridad };
        }

        return sesion;
    }

    public async Task<SesionActual?> ObtenerActualAsync(Guid cuentaId, Guid versionSeguridad, CancellationToken ct)
    {
        Cuenta? cuenta = await cuentas.ObtenerPorIdAsync(cuentaId, ct);
        if (cuenta is null || !cuenta.Activa || cuenta.VersionSeguridad != versionSeguridad)
        {
            return null;
        }

        return await CrearSesionAsync(cuenta, ct);
    }

    public async Task<bool> CambiarContrasenaAsync(
        Guid cuentaId,
        Guid versionSeguridad,
        string? actual,
        string? nueva,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(actual) || string.IsNullOrEmpty(nueva))
        {
            throw new InvalidRequestException("Las contraseñas actual y nueva son obligatorias.");
        }

        Cuenta? cuenta = await cuentas.ObtenerPorIdAsync(cuentaId, ct);
        if (cuenta is null || !cuenta.Activa || cuenta.VersionSeguridad != versionSeguridad ||
            contrasenas.Verificar(cuenta.HashContrasena, actual) == ResultadoVerificacionContrasena.Incorrecta)
        {
            return false;
        }

        cuenta.CambiarHashContrasena(contrasenas.GenerarHash(nueva));
        await cuentas.GuardarCambiosAsync(ct);
        return true;
    }

    private async Task<SesionActual?> CrearSesionAsync(Cuenta cuenta, CancellationToken ct)
    {
        if (cuenta.EsAdministradora)
        {
            return new(cuenta.Id, cuenta.Usuario, "administrador", null, null, cuenta.VersionSeguridad);
        }

        Persona? persona = await personas.ObtenerAsync(cuenta.PersonaId!.Value, ct);
        if (persona is null || !persona.Activo)
        {
            return null;
        }

        string rol = persona.Perfil.Tipo switch
        {
            TipoPerfil.Estudiante => "estudiante",
            TipoPerfil.Coordinador => "coordinador",
            TipoPerfil.JefeDepartamento => "jefeDepartamento",
            _ => throw new InvalidOperationException("El perfil de la persona no está soportado.")
        };
        return new(cuenta.Id, cuenta.Usuario, rol, persona.Id, persona.Nombre, cuenta.VersionSeguridad);
    }
}

/// <summary>Datos internos de la sesión; la versión no se devuelve al cliente.</summary>
public sealed record SesionActual(
    Guid CuentaId,
    string Usuario,
    string Rol,
    Guid? PersonaId,
    string? Nombre,
    Guid VersionSeguridad);
