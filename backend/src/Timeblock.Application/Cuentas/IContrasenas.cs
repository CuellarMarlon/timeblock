namespace Timeblock.Application.Cuentas;

/// <summary>
/// Permite guardar y comprobar contraseñas sin que los casos de uso dependan
/// de una implementación concreta del algoritmo.
/// </summary>
public interface IContrasenas
{
    string GenerarHash(string contrasena);

    ResultadoVerificacionContrasena Verificar(string? hash, string? contrasena);
}

public enum ResultadoVerificacionContrasena
{
    Incorrecta,
    Correcta,
    CorrectaRequiereActualizacion
}
