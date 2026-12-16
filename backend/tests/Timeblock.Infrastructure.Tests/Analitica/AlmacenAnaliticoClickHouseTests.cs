using System.Net;
using System.Text;
using System.Text.Json;
using Timeblock.Application.Analitica;
using Timeblock.Infrastructure.Analitica;

namespace Timeblock.Infrastructure.Tests.Analitica;

public sealed class AlmacenAnaliticoClickHouseTests
{
    private static RegistroAsistenciaOcupacion Fila() => new(
        Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        new DateOnly(2026, 9, 7), new DateOnly(2026, 9, 1), new DateOnly(2026, 12, 31),
        Guid.NewGuid(), "Edificio A", 30, 480, 570, "teoria", "medio",
        3, 1, 1, 0, 0, 1, 42);

    [Fact]
    public async Task Insertar_EnvíaJsonEachRowConClavesYVersion()
    {
        var handler = new Handler([HttpStatusCode.OK]);
        using var client = new HttpClient(handler);
        var almacen = Crear(client);

        await almacen.InsertarAsync([Fila()], CancellationToken.None);

        HttpRequestMessage request = Assert.Single(handler.Requests);
        Assert.Contains("INSERT INTO fact_asistencia_ocupacion_staging", Uri.UnescapeDataString(request.RequestUri!.Query));
        using JsonDocument body = JsonDocument.Parse(handler.Bodies[0].Trim());
        JsonElement fila = body.RootElement;
        Assert.Equal(42, fila.GetProperty("version_snapshot").GetInt64());
        Assert.Equal("2026-09-07", fila.GetProperty("fecha").GetString());
        Assert.Equal("teoria", fila.GetProperty("tipo_actividad").GetString());
        Assert.Equal(1, fila.GetProperty("sin_registro").GetInt32());
        Assert.False(fila.TryGetProperty("dia_semana", out _));
    }

    [Fact]
    public async Task Insertar_ReintentaUn503AntesDeAceptarElLote()
    {
        var handler = new Handler([HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK]);
        using var client = new HttpClient(handler);
        var almacen = Crear(client, reintentos: 2);

        await almacen.InsertarAsync([Fila()], CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Publicar_IntercambiaLaTablaStagingConLaFotoVigente()
    {
        var handler = new Handler([HttpStatusCode.OK]);
        using var client = new HttpClient(handler);
        var almacen = Crear(client);

        await almacen.PrepararCargaAsync(CancellationToken.None);
        await almacen.PublicarCargaAsync(CancellationToken.None);

        Assert.Contains("TRUNCATE TABLE fact_asistencia_ocupacion_staging",
            Uri.UnescapeDataString(handler.Requests[0].RequestUri!.Query));
        Assert.Contains("EXCHANGE TABLES fact_asistencia_ocupacion AND fact_asistencia_ocupacion_staging",
            Uri.UnescapeDataString(handler.Requests[1].RequestUri!.Query));
    }

    [Fact]
    public async Task Publicar_NoReintentaExchangePorqueUnRetryPodriaRevertirElIntercambio()
    {
        var handler = new Handler([HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK]);
        using var client = new HttpClient(handler);
        var almacen = Crear(client, reintentos: 3);

        await Assert.ThrowsAsync<HttpRequestException>(() => almacen.PublicarCargaAsync(CancellationToken.None));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Insertar_RechazaConteosInconsistentesAntesDeEnviar()
    {
        var handler = new Handler([HttpStatusCode.OK]);
        using var client = new HttpClient(handler);
        var almacen = Crear(client);
        RegistroAsistenciaOcupacion invalida = Fila() with { EstudiantesAsignados = 99 };

        await Assert.ThrowsAsync<InvalidDataException>(
            () => almacen.InsertarAsync([invalida], CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    private static AlmacenAnaliticoClickHouse Crear(HttpClient http, int reintentos = 1) =>
        new(http, new ClickHouseOptions
        {
            Endpoint = "http://localhost:8123",
            Database = "analytics_test",
            Username = "test",
            Password = "test",
            MaxReintentos = reintentos
        });

    private sealed class Handler(IReadOnlyList<HttpStatusCode> respuestas) : HttpMessageHandler
    {
        private int _llamada;
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            HttpStatusCode status = respuestas[Math.Min(_llamada++, respuestas.Count - 1)];
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(status == HttpStatusCode.OK ? "" : "transitorio", Encoding.UTF8)
            };
        }
    }
}
