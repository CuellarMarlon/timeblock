using Timeblock.Application.Analitica;

namespace Timeblock.Api.BackgroundServices;

/// <summary>Ejecuta el ETL periódico sin bloquear el arranque ni las peticiones HTTP.</summary>
public sealed class SincronizacionAnaliticaHostedService(
    IServiceScopeFactory scopes,
    OpcionesSincronizacionAnalitica configuracion,
    ILogger<SincronizacionAnaliticaHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        OpcionesSincronizacionAnalitica opciones = configuracion;
        if (!opciones.Habilitada)
        {
            logger.LogInformation("La sincronización analítica está deshabilitada por configuración.");
            return;
        }
        if (opciones.IntervaloMinutos < 1)
            throw new InvalidOperationException("Analitica:Sincronizacion:IntervaloMinutos debe ser positivo.");

        TimeSpan intervalo = TimeSpan.FromMinutes(opciones.IntervaloMinutos);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                var servicio = scope.ServiceProvider.GetRequiredService<SincronizacionAnaliticaService>();
                ResultadoSincronizacionAnalitica? resultado = await servicio.SincronizarAsync(stoppingToken);
                if (resultado is null)
                {
                    logger.LogInformation("Se omitió la sincronización analítica: otra instancia tiene el bloqueo.");
                }
                else
                {
                    logger.LogInformation(
                        "Sincronización analítica completada. Versión {Version}; filas {Filas}.",
                        resultado.Version, resultado.Filas);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Falló la sincronización analítica; el próximo ciclo volverá a intentar la carga completa.");
            }

            await Task.Delay(intervalo, stoppingToken);
        }
    }
}
