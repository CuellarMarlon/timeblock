using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Timeblock.Application.Cuentas;

namespace Timeblock.Infrastructure.Seguridad;

/// <summary>
/// Usa el formato y el algoritmo de hash de contraseñas de ASP.NET Core
/// Identity. No almacena ni registra la contraseña recibida.
/// </summary>
public sealed class Contrasenas : IContrasenas
{
    // PasswordHasher no utiliza el objeto de usuario para calcular el hash.
    private static readonly object UsuarioNoUtilizado = new();

    private readonly PasswordHasher<object> hasher = new(Options.Create(new PasswordHasherOptions
    {
        CompatibilityMode = PasswordHasherCompatibilityMode.IdentityV3,
        IterationCount = 210_000
    }));

    public string GenerarHash(string contrasena)
    {
        ArgumentException.ThrowIfNullOrEmpty(contrasena);

        return hasher.HashPassword(UsuarioNoUtilizado, contrasena);
    }

    public ResultadoVerificacionContrasena Verificar(string? hash, string? contrasena)
    {
        if (string.IsNullOrEmpty(hash) || string.IsNullOrEmpty(contrasena))
        {
            return ResultadoVerificacionContrasena.Incorrecta;
        }

        try
        {
            return hasher.VerifyHashedPassword(UsuarioNoUtilizado, hash, contrasena) switch
            {
                PasswordVerificationResult.Success => ResultadoVerificacionContrasena.Correcta,
                PasswordVerificationResult.SuccessRehashNeeded =>
                    ResultadoVerificacionContrasena.CorrectaRequiereActualizacion,
                _ => ResultadoVerificacionContrasena.Incorrecta
            };
        }
        catch (FormatException)
        {
            // Un hash que no tenga el formato esperado nunca autentica.
            return ResultadoVerificacionContrasena.Incorrecta;
        }
    }
}
