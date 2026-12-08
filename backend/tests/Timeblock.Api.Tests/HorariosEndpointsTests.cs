using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timeblock.Api.Tests.Support;
using Timeblock.Api.Authentication;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Api.Tests;

public sealed class HorariosEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeHorarioRepository _repositorio = new();
    private readonly ProgramaAcademico _programa;
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly Guid _asignatura = Guid.NewGuid();
    private readonly List<BloqueContenido> _bloques = [];

    public HorariosEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _programa = ProgramaAcademico.Crear(Guid.NewGuid(), "Informática", "Plan 2026");
        _programa.AsociarAsignatura(_asignatura);
        _repositorio.Programas.Add(_programa.Id);
        _repositorio.Coordinadores.Add(_coordinador);
        _repositorio.Aulas.Add(Guid.NewGuid());
        _repositorio.Aulas.Add(Guid.NewGuid());
        _repositorio.Autorizaciones.Add(new AutorizacionCoordinador(
            _coordinador, _programa.Id, new DateOnly(2026, 9, 7), null, true, false));

        for (int i = 1; i <= 4; i++) Sembrar($"Teoría {i}", TipoActividad.Teoria);
        for (int i = 1; i <= 2; i++) Sembrar($"Práctica {i}", TipoActividad.Practica);
    }

    private HttpClient CrearCliente(Guid? actor = null, LimitesBusqueda? limites = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IHorarioRepository>(_ => _repositorio));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(_ => new ActorDePrueba(actor ?? _coordinador)));
                if (limites is not null) services.AddSingleton(limites);
            }))
            .CreateClient();

    private BloqueContenido Sembrar(string descripcion, TipoActividad tipo, bool asociarAlPrograma = true)
    {
        BloqueContenido bloque = BloqueContenido.Crear(descripcion, tipo, NivelComplejidad.Medio, _asignatura, _coordinador);
        if (asociarAlPrograma) bloque.AsociarPrograma(_programa);
        _repositorio.Bloques.Add(bloque.Id, bloque);
        if (asociarAlPrograma) _bloques.Add(bloque);
        return bloque;
    }

    /// <summary>Por defecto: 10 imparticiones (6 de teoría y 4 de práctica) con los 6 candidatos.</summary>
    private Dictionary<string, object?> Cuerpo(int cantidad = 10, int cobertura = 100, bool conPrograma = true) => new()
    {
        ["programaId"] = conPrograma ? _programa.Id : null,
        ["coordinadorId"] = _coordinador,
        ["fechaInicio"] = "2026-09-07",
        ["fechaFin"] = "2026-12-18",
        ["franjas"] = new object[]
        {
            new { diaSemana = "lunes", horaInicio = "08:00", horaFin = "09:30" },
            new { diaSemana = "miercoles", horaInicio = "10:00", horaFin = "11:30" },
        },
        ["bloqueIds"] = _bloques.Select(b => b.Id).ToArray(),
        ["cantidadImparticiones"] = cantidad,
        ["proporciones"] = new { teoria = 60, practica = 40, laboratorio = 0 },
        ["coberturaMinima"] = cobertura,
        ["nivelComplejidad"] = "medio",
    };

    private static StringContent Json(Dictionary<string, object?> cuerpo)
    {
        cuerpo = cuerpo.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value);
        return RespuestaExtensions.Json(JsonSerializer.Serialize(cuerpo));
    }

    private Task<HttpResponseMessage> Generar(HttpClient cliente, Dictionary<string, object?>? cuerpo = null) =>
        cliente.PostAsync("/api/horarios/generar", Json(cuerpo ?? Cuerpo()));

    private static void AssertProblema(HttpResponseMessage respuesta, HttpStatusCode esperado)
    {
        Assert.Equal(esperado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
    }

    private async Task<(Guid Id, JsonElement Json)> GenerarValido(HttpClient cliente, int cantidad = 10, int cobertura = 100)
    {
        using HttpResponseMessage respuesta = await Generar(cliente, Cuerpo(cantidad, cobertura));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        return (json.GetProperty("id").GetGuid(), json);
    }

    // -------------------------------------------------------------- Generar

    [Fact]
    public async Task Generar_Valido_Responde201ConLaFormaDelContrato()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Generar(cliente);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Guid id = json.GetProperty("id").GetGuid();
        Assert.EndsWith($"/api/horarios/{id}", respuesta.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            new[]
            {
                "bloques", "cantTotalBloques", "coordinadorId", "estado", "fechaCreacion", "fechaInicioAutorizacion",
                "id", "parametros", "periodoAcademico", "programaId", "resumen", "revisionOrigenId",
            },
            json.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal("07-09-2026 - 18-12-2026", json.GetProperty("periodoAcademico").GetString());
        Assert.Equal("generado", json.GetProperty("estado").GetString());
        Assert.Equal(10, json.GetProperty("cantTotalBloques").GetInt32());
        Assert.Equal(10, json.GetProperty("bloques").GetArrayLength());

        JsonElement parametros = json.GetProperty("parametros");
        Assert.Equal(10, parametros.GetProperty("cantidadImparticiones").GetInt32());
        Assert.Equal(60, parametros.GetProperty("proporciones").GetProperty("teoria").GetInt32());
        Assert.Equal(100, parametros.GetProperty("coberturaMinima").GetInt32());
        Assert.Equal("medio", parametros.GetProperty("nivelComplejidad").GetString());

        JsonElement resumen = json.GetProperty("resumen");
        Assert.Equal(6, resumen.GetProperty("bloquesDistintos").GetInt32());
        Assert.Equal(4, resumen.GetProperty("porTipo").GetProperty("practica").GetInt32());
        Assert.Equal(1, resumen.GetProperty("cobertura").GetArrayLength());
        Assert.True(resumen.TryGetProperty("optimizacionCompleta", out _));
        Assert.Single(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_YaNoExisteLaCreacionManual()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.PostAsync("/api/horarios", RespuestaExtensions.Json("{}"));

        Assert.True(respuesta.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound);
        Assert.Empty(_repositorio.Horarios);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"programaId\":\"no-es-uuid\"}")]
    public async Task Generar_ConCuerpoIncompletoOMalFormado_Responde400(string cuerpo)
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.PostAsync("/api/horarios/generar", RespuestaExtensions.Json(cuerpo));

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Generar_ConDatosInvalidos_Responde400ConErroresPorCampo()
    {
        using HttpClient cliente = CrearCliente();
        Dictionary<string, object?> cuerpo = Cuerpo();
        cuerpo["franjas"] = new object[] { new { diaSemana = "domingo", horaInicio = "25:00", horaFin = "09:30" } };
        cuerpo["cantidadImparticiones"] = 0;

        using HttpResponseMessage respuesta = await Generar(cliente, cuerpo);

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
        JsonElement errores = (await respuesta.LeerJsonAsync()).GetProperty("errors");
        Assert.True(errores.TryGetProperty("franjas[0].diaSemana", out _));
        Assert.True(errores.TryGetProperty("franjas[0].horaInicio", out _));
    }

    [Fact]
    public async Task Generar_ComoOtroCoordinador_Responde403()
    {
        using HttpClient cliente = CrearCliente(actor: Guid.NewGuid());

        using HttpResponseMessage respuesta = await Generar(cliente);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_SinAutorizacionVigente_Responde403()
    {
        _repositorio.Autorizaciones.Clear();
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Generar(cliente);

        AssertProblema(respuesta, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Generar_ProgramaOBloqueInexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();
        Dictionary<string, object?> sinPrograma = Cuerpo();
        sinPrograma["programaId"] = Guid.NewGuid();
        AssertProblema(await Generar(cliente, sinPrograma), HttpStatusCode.NotFound);

        Dictionary<string, object?> sinBloque = Cuerpo();
        sinBloque["bloqueIds"] = new[] { Guid.NewGuid() };
        AssertProblema(await Generar(cliente, sinBloque), HttpStatusCode.NotFound);
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_BloqueNoAsociado_Responde409ConTipoYCampo()
    {
        BloqueContenido ajeno = Sembrar("Ajeno", TipoActividad.Teoria, asociarAlPrograma: false);
        using HttpClient cliente = CrearCliente();
        Dictionary<string, object?> cuerpo = Cuerpo();
        cuerpo["bloqueIds"] = new[] { _bloques[0].Id, ajeno.Id };

        using HttpResponseMessage respuesta = await Generar(cliente, cuerpo);

        AssertProblema(respuesta, HttpStatusCode.Conflict);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal("generacion/bloque-no-asociado", json.GetProperty("type").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty("bloqueIds[1]", out _));
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_SinSolucionComprobada_Responde409ConTipoYNoGuardaNada()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Generar(cliente, Cuerpo(cantidad: 500, cobertura: 0));

        AssertProblema(respuesta, HttpStatusCode.Conflict);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal("generacion/sin-solucion", json.GetProperty("type").GetString());
        Assert.True(json.GetProperty("errors").TryGetProperty("cantidadImparticiones", out _));
        Assert.Empty(_repositorio.Horarios);
    }

    [Fact]
    public async Task Generar_BusquedaInterrumpida_Responde503DistintoDeSinSolucion()
    {
        using HttpClient cliente = CrearCliente(limites: new LimitesBusqueda(0, TimeSpan.FromSeconds(1)));

        using HttpResponseMessage respuesta = await Generar(cliente);

        AssertProblema(respuesta, HttpStatusCode.ServiceUnavailable);
        Assert.Equal("generacion/busqueda-interrumpida", (await respuesta.LeerJsonAsync()).GetProperty("type").GetString());
        Assert.Empty(_repositorio.Horarios);
    }

    // ------------------------------------------------------------ Regenerar

    [Fact]
    public async Task Regenerar_Responde200ConElMismoIdYNuevosCriterios()
    {
        using HttpClient cliente = CrearCliente();
        (Guid id, _) = await GenerarValido(cliente);

        using HttpResponseMessage respuesta = await cliente.PostAsync(
            $"/api/horarios/{id}/regenerar", Json(Cuerpo(cantidad: 5, cobertura: 0)));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(id, json.GetProperty("id").GetGuid());
        Assert.Equal(5, json.GetProperty("bloques").GetArrayLength());
        Assert.Equal(5, json.GetProperty("parametros").GetProperty("cantidadImparticiones").GetInt32());
        Assert.Single(_repositorio.Horarios);
    }

    [Fact]
    public async Task Regenerar_SinSolucion_Responde409YConservaLaProgramacion()
    {
        using HttpClient cliente = CrearCliente();
        (Guid id, _) = await GenerarValido(cliente);

        using HttpResponseMessage respuesta = await cliente.PostAsync(
            $"/api/horarios/{id}/regenerar", Json(Cuerpo(cantidad: 500, cobertura: 0)));

        AssertProblema(respuesta, HttpStatusCode.Conflict);
        Assert.Equal(10, _repositorio.Horarios.Single().Bloques.Count);
    }

    [Fact]
    public async Task Regenerar_InexistenteOAjeno_Responde404Y403()
    {
        using HttpClient cliente = CrearCliente();
        using HttpResponseMessage noExiste = await cliente.PostAsync($"/api/horarios/{Guid.NewGuid()}/regenerar", Json(Cuerpo()));
        AssertProblema(noExiste, HttpStatusCode.NotFound);

        (Guid id, _) = await GenerarValido(cliente);
        using HttpClient otro = CrearCliente(actor: Guid.NewGuid());
        using HttpResponseMessage ajeno = await otro.PostAsync($"/api/horarios/{id}/regenerar", Json(Cuerpo()));
        Assert.Equal(HttpStatusCode.Forbidden, ajeno.StatusCode);
    }

    // ------------------------------------------------------------- Corregir

    [Fact]
    public async Task Corregir_ConProgramacionValida_Responde200YConUnaInvalida409()
    {
        using HttpClient cliente = CrearCliente();
        (Guid id, JsonElement creado) = await GenerarValido(cliente, cantidad: 5, cobertura: 0);
        var clases = creado.GetProperty("bloques").EnumerateArray().Select(b => new Dictionary<string, object?>
        {
            ["bloqueId"] = b.GetProperty("bloqueId").GetGuid(),
            ["fecha"] = b.GetProperty("fecha").GetString(),
            ["horaInicio"] = b.GetProperty("horaInicio").GetString(),
            ["horaFin"] = b.GetProperty("horaFin").GetString(),
            ["aulaId"] = b.GetProperty("aulaId").GetGuid(),
        }).ToList();

        using HttpResponseMessage igual = await cliente.PutAsync(
            $"/api/horarios/{id}/imparticiones", RespuestaExtensions.Json(JsonSerializer.Serialize(new { imparticiones = clases })));
        Assert.Equal(HttpStatusCode.OK, igual.StatusCode);

        clases[1]["bloqueId"] = clases[0]["bloqueId"];
        using HttpResponseMessage invalida = await cliente.PutAsync(
            $"/api/horarios/{id}/imparticiones", RespuestaExtensions.Json(JsonSerializer.Serialize(new { imparticiones = clases })));
        AssertProblema(invalida, HttpStatusCode.Conflict);
        Assert.Equal("generacion/correccion-invalida", (await invalida.LeerJsonAsync()).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Corregir_SinImparticiones_Responde400()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.PutAsync(
            $"/api/horarios/{Guid.NewGuid()}/imparticiones", RespuestaExtensions.Json("{\"imparticiones\":[]}"));

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
    }

    // ------------------------------------------------------------- Consultar

    [Fact]
    public async Task Obtener_Existente_Responde200ConParametrosYResumenSinCobertura()
    {
        using HttpClient cliente = CrearCliente();
        (Guid id, _) = await GenerarValido(cliente);

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios/{id}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(10, json.GetProperty("bloques").GetArrayLength());
        Assert.Equal(10, json.GetProperty("parametros").GetProperty("cantidadImparticiones").GetInt32());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("resumen").GetProperty("cobertura").ValueKind);
    }

    [Fact]
    public async Task Obtener_Inexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();

        AssertProblema(await cliente.GetAsync($"/api/horarios/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Listar_UsaLaPaginacionComunEIncluyeLosBloques()
    {
        using HttpClient cliente = CrearCliente();
        await GenerarValido(cliente, cantidad: 4, cobertura: 0);
        await GenerarValido(cliente, cantidad: 4, cobertura: 0);

        using HttpResponseMessage respuesta = await cliente.GetAsync("/api/horarios");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(
            new[] { "items", "page", "pageSize", "totalItems" },
            json.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(2, json.GetProperty("totalItems").GetInt32());
        Assert.Equal(4, json.GetProperty("items")[0].GetProperty("bloques").GetArrayLength());
    }

    [Fact]
    public async Task Listar_FiltraPorProgramaYEstado()
    {
        using HttpClient cliente = CrearCliente();
        await GenerarValido(cliente, cantidad: 4, cobertura: 0);

        await AssertTotalAsync(cliente, $"programaId={_programa.Id}", 1);
        await AssertTotalAsync(cliente, $"programaId={Guid.NewGuid()}", 0);
        await AssertTotalAsync(cliente, "estado=generado", 1);
        await AssertTotalAsync(cliente, "periodoAcademico=2030-2031", 0);
    }

    private static async Task AssertTotalAsync(HttpClient cliente, string consulta, int esperado)
    {
        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios?{consulta}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(esperado, (await respuesta.LeerJsonAsync()).GetProperty("totalItems").GetInt32());
    }

    [Theory]
    [InlineData("estado=estado-inexistente")]
    [InlineData("estado=99")]
    [InlineData("programaId=no-es-uuid")]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    public async Task Listar_ConParametrosInvalidos_Responde400(string consulta)
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios?{consulta}");

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
    }
}
