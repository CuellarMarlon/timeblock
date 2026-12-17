namespace Timeblock.Application.Analitica;

public sealed class OpcionesSincronizacionAnalitica
{
    public bool Habilitada { get; set; }

    public int IntervaloMinutos { get; set; } = 1440;

    public int FilasPorLote { get; set; } = 500;
}

public sealed class SincronizacionAnaliticaService(
    IFuenteAnalitica fuente,
    IAlmacenAnalitico almacen,
    IEstadoSincronizacionAnalitica estado,
    OpcionesSincronizacionAnalitica opciones)
{
    public async Task<ResultadoSincronizacionAnalitica?> SincronizarAsync(CancellationToken ct)
    {
        if (opciones.FilasPorLote < 1)
            throw new InvalidOperationException("Analitica:Sincronizacion:FilasPorLote debe ser positivo.");

        long? version = await estado.IntentarIniciarAsync(ct);
        if (version is null) return null;

        long total = 0;
        try
        {
            await almacen.PrepararCargaAsync(ct);
            var lote = new List<RegistroAsistenciaOcupacion>(opciones.FilasPorLote);
            await foreach (RegistroAsistenciaOcupacion registro in fuente.LeerImparticionesAsync(ct))
            {
                lote.Add(registro with { VersionSnapshot = version.Value });
                if (lote.Count == opciones.FilasPorLote)
                {
                    await almacen.InsertarAsync(lote, ct);
                    total += lote.Count;
                    lote.Clear();
                }
            }

            if (lote.Count > 0)
            {
                await almacen.InsertarAsync(lote, ct);
                total += lote.Count;
            }

            // Se publica la foto completa con un intercambio atómico de tablas. Un
            // fallo de lectura/escritura deja visible la foto anterior.
            await almacen.PublicarCargaAsync(ct);
            await estado.CompletarAsync(version.Value, total, ct);
            return new ResultadoSincronizacionAnalitica(version.Value, total);
        }
        catch (Exception ex)
        {
            try
            {
                await estado.FallarAsync(version.Value, DescribirError(ex), CancellationToken.None);
            }
            catch
            {
                // La excepción original conserva el error visible; la implementación
                // de control y el HostedService también lo registran en el log.
            }
            throw;
        }
        finally
        {
            await estado.LiberarAsync(CancellationToken.None);
        }
    }

    private static string DescribirError(Exception error)
    {
        string mensaje = $"{error.GetType().Name}: {error.Message}";
        return mensaje.Length <= 4000 ? mensaje : mensaje[..4000];
    }
}
