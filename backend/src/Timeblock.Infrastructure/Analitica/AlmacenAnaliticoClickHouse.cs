using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Timeblock.Application.Analitica;

namespace Timeblock.Infrastructure.Analitica;

public sealed class ClickHouseOptions
{
    public string Endpoint { get; set; } = "http://localhost:8123";
    public string Database { get; set; } = "timeblock_analytics";
    public string Username { get; set; } = "default";
    public string Password { get; set; } = string.Empty;
    public int MaxReintentos { get; set; } = 3;
}

/// <summary>Writer HTTP/JSONEachRow para ClickHouse, con reintentos de fallos transitorios.</summary>
public sealed class AlmacenAnaliticoClickHouse(HttpClient http, ClickHouseOptions options) : IAlmacenAnalitico
{
    private const string Tabla = "fact_asistencia_ocupacion";
    private const string TablaStaging = "fact_asistencia_ocupacion_staging";
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };
    private static readonly string Columnas = string.Join(',',
    [
        "id_programa", "id_horario", "id_bloque", "id_asignatura", "id_coordinador_creador",
        "fecha", "periodo_inicio", "periodo_fin", "id_aula", "edificio", "capacidad_aula",
        "hora_inicio_minuto", "hora_fin_minuto", "tipo_actividad", "nivel_complejidad",
        "estudiantes_asignados", "presentes", "ausentes", "tardanzas",
        "ausencias_justificadas", "sin_registro", "version_snapshot"
    ]);

    public Task InsertarAsync(IReadOnlyList<RegistroAsistenciaOcupacion> lote, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lote);
        if (lote.Count == 0) return Task.CompletedTask;
        var json = new StringBuilder(lote.Count * 320);
        foreach (RegistroAsistenciaOcupacion fila in lote)
        {
            Validar(fila);
            json.Append(JsonSerializer.Serialize(fila, Json)).Append('\n');
        }

        string consulta = $"INSERT INTO {TablaStaging} ({Columnas}) FORMAT JSONEachRow";
        return EnviarConReintentosAsync(consulta, json.ToString(), ct);
    }

    public Task PrepararCargaAsync(CancellationToken ct) =>
        EnviarConReintentosAsync($"TRUNCATE TABLE {TablaStaging}", string.Empty, ct);

    public Task PublicarCargaAsync(CancellationToken ct)
    {
        // EXCHANGE is not idempotent: if ClickHouse applies it but the response
        // is lost, blindly retrying would swap the old snapshot back into view.
        return EnviarConReintentosAsync(
            $"EXCHANGE TABLES {Tabla} AND {TablaStaging}", string.Empty, ct, maxAttempts: 1);
    }

    private async Task EnviarConReintentosAsync(
        string query, string body, CancellationToken ct, int? maxAttempts = null)
    {
        if (!Uri.TryCreate(options.Endpoint, UriKind.Absolute, out Uri? endpoint) ||
            (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("ClickHouse:Endpoint debe ser una URL HTTP(S) absoluta.");
        if (string.IsNullOrWhiteSpace(options.Database))
            throw new InvalidOperationException("ClickHouse:Database es obligatorio.");

        int intentos = Math.Max(1, maxAttempts ?? options.MaxReintentos);
        for (int intento = 1; intento <= intentos; intento++)
        {
            HttpResponseMessage response;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    CrearUri(endpoint, options.Database, query))
                {
                    Content = new StringContent(body, Encoding.UTF8, "text/plain")
                };
                string credenciales = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.Username}:{options.Password}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credenciales);
                response = await http.SendAsync(request, ct);
            }
            catch (HttpRequestException) when (intento < intentos)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(intento, 5)), ct);
                continue;
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested && intento < intentos)
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Min(intento, 5)), ct);
                continue;
            }

            using (response)
            {
                if (response.IsSuccessStatusCode) return;

                string detalle = await response.Content.ReadAsStringAsync(ct);
                if (!DebeReintentar(response.StatusCode) || intento == intentos)
                {
                    throw new HttpRequestException(
                        $"ClickHouse respondió {(int)response.StatusCode}: {Recortar(detalle)}",
                        null, response.StatusCode);
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(intento, 5)), ct);
        }
    }

    private static Uri CrearUri(Uri endpoint, string database, string query)
    {
        string baseUrl = endpoint.ToString().TrimEnd('/');
        return new Uri($"{baseUrl}/?database={Uri.EscapeDataString(database)}&query={Uri.EscapeDataString(query)}");
    }

    private static bool DebeReintentar(HttpStatusCode status) =>
        (int)status >= 500 || status is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout;

    private static string Recortar(string texto) =>
        texto.Length <= 2000 ? texto : texto[..2000];

    private static void Validar(RegistroAsistenciaOcupacion fila)
    {
        if (fila.IdPrograma == Guid.Empty || fila.IdHorario == Guid.Empty || fila.IdBloque == Guid.Empty ||
            fila.IdAsignatura == Guid.Empty || fila.IdCoordinadorCreador == Guid.Empty || fila.IdAula == Guid.Empty)
            throw new InvalidDataException("El snapshot analítico contiene claves fuente vacías.");
        if (fila.PeriodoInicio > fila.PeriodoFin || fila.CapacidadAula <= 0 ||
            fila.HoraInicioMinuto < 0 || fila.HoraFinMinuto > 1440 ||
            fila.HoraInicioMinuto >= fila.HoraFinMinuto)
            throw new InvalidDataException("El snapshot analítico contiene dimensiones de horario inválidas.");
        if (fila.TipoActividad is not ("teoria" or "practica" or "laboratorio") ||
            fila.NivelComplejidad is not ("bajo" or "medio" or "alto"))
            throw new InvalidDataException("El snapshot analítico contiene una clasificación de bloque inválida.");
        if (fila.EstudiantesAsignados != fila.Presentes + fila.Ausentes + fila.Tardanzas +
            fila.AusenciasJustificadas + fila.SinRegistro)
            throw new InvalidDataException("Los conteos de asistencia no suman el total de estudiantes asignados.");
    }
}
