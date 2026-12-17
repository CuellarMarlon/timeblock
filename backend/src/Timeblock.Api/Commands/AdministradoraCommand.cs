using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;

namespace Timeblock.Api.Commands;

/// <summary>Ejecuta operaciones locales de la cuenta administrativa.</summary>
public static class AdministradoraCommand
{
    public const string Inicializar = "admin-inicializar";
    public const string Recuperar = "admin-recuperar";

    public static bool EsComando(string argumento) =>
        argumento is Inicializar or Recuperar;

    public static async Task<int> EjecutarAsync(
        string comando,
        AdministradoraService administradora,
        IConfiguration configuracion,
        TextWriter salida,
        TextWriter errores,
        CancellationToken cancellationToken)
    {
        try
        {
            string? contrasena = configuracion["TIMEBLOCK_ADMIN_CONTRASENA"];
            if (comando == Inicializar)
            {
                bool creada = await administradora.InicializarAsync(
                    configuracion["TIMEBLOCK_ADMIN_USUARIO"], contrasena, cancellationToken);
                await salida.WriteLineAsync(creada
                    ? "Cuenta administrativa creada."
                    : "La cuenta administrativa ya existe; no se modificó.");
                return 0;
            }

            if (comando == Recuperar)
            {
                await administradora.RecuperarAccesoAsync(contrasena, cancellationToken);
                await salida.WriteLineAsync("Acceso administrativo recuperado; la versión de seguridad se actualizó.");
                return 0;
            }

            await errores.WriteLineAsync("Comando administrativo desconocido.");
            return 1;
        }
        catch (Exception ex) when (ex is InvalidRequestException or ResourceNotFoundException or ResourceConflictException)
        {
            await errores.WriteLineAsync(ex.Message);
            return 1;
        }
        catch (Exception)
        {
            // No imprimir excepciones inesperadas: podrían contener configuración sensible.
            await errores.WriteLineAsync("No se pudo completar el comando. Comprueba la conexión y las migraciones.");
            return 1;
        }
    }
}
