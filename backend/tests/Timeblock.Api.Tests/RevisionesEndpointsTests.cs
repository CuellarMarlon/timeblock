using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Timeblock.Api.Authentication;
using Timeblock.Api.Tests.Support;
using Timeblock.Application.Horarios;
using Timeblock.Application.Revisiones;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Api.Tests;

/// <summary>
/// Contrato HTTP de la revisión del jefe y la regeneración vinculada. La identidad
/// por defecto tiene todos los roles; <see cref="ClienteConRoles"/> permite comprobar
/// la exclusión por rol (un coordinador no revisa y un jefe no genera).
/// </summary>
public sealed class RevisionesEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeHorarioRepository _horarios = new();
    private readonly FakeRevisionRepository _revisiones;
    private readonly ProgramaAcademico _programa;
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly Guid _otroCoordinador = Guid.NewGuid();
    private readonly Guid _jefe = Guid.NewGuid();
    private readonly List<BloqueContenido> _bloques = [];

    public RevisionesEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _revisiones = new FakeRevisionRepository(_horarios);
        Guid asignatura = Guid.NewGuid();
        _programa = ProgramaAcademico.Crear(Guid.NewGuid(), "Informática", "Plan 2026");
        _programa.AsociarAsignatura(asignatura);
        _horarios.Programas.Add(_programa.Id);
        _horarios.Coordinadores.Add(_coordinador);
        _horarios.Coordinadores.Add(_otroCoordinador);
        _horarios.Aulas.Add(Guid.NewGuid());
        _horarios.Aulas.Add(Guid.NewGuid());
        foreach (Guid c in new[] { _coordinador, _otroCoordinador })
            _horarios.Autorizaciones.Add(new AutorizacionCoordinador(c, _programa.Id, new DateOnly(2026, 9, 7), null, true, false));
        _revisiones.Jefes.Add(_jefe);
        for (int i = 1; i <= 6; i++)
        {
            BloqueContenido bloque = BloqueContenido.Crear(
                $"Bloque {i}", i <= 4 ? TipoActividad.Teoria : TipoActividad.Practica, NivelComplejidad.Medio, asignatura, _coordinador);
            bloque.AsociarPrograma(_programa);
            _horarios.Bloques.Add(bloque.Id, bloque);
            _bloques.Add(bloque);
        }
    }

    private HttpClient Cliente(Guid actor) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IHorarioRepository>(_ => _horarios));
                services.Replace(ServiceDescriptor.Scoped<IRevisionRepository>(_ => _revisiones));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(_ => new ActorDePrueba(actor)));
            }))
            .CreateClient();

    /// <summary>
    /// Cliente con una identidad que solo tiene los roles indicados. El rol viaja en la
    /// cabecera <c>X-Roles-Prueba</c> (separados por comas), como en las pruebas de
    /// disponibilidad.
    /// </summary>
    private HttpClient ClienteConRoles(Guid actor, params string[] roles)
    {
        HttpClient cliente = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IHorarioRepository>(_ => _horarios));
                services.Replace(ServiceDescriptor.Scoped<IRevisionRepository>(_ => _revisiones));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(_ => new ActorDePrueba(actor)));
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "roles-revision";
                    options.DefaultChallengeScheme = "roles-revision";
                    options.DefaultForbidScheme = "roles-revision";
                }).AddScheme<AuthenticationSchemeOptions, RolesDePrueba>("roles-revision", _ => { });
            }))
            .CreateClient();
        cliente.DefaultRequestHeaders.Add("X-Roles-Prueba", string.Join(',', roles));
        return cliente;
    }

    private sealed class RolesDePrueba(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            string[] roles = (Request.Headers["X-Roles-Prueba"].FirstOrDefault() ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var identidad = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), .. roles.Select(r => new Claim(ClaimTypes.Role, r))],
                Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
        }
    }

    private object Generacion(Guid coordinador, int cantidad = 10, int cobertura = 100) => new
    {
        programaId = _programa.Id,
        coordinadorId = coordinador,
        fechaInicio = "2026-09-07",
        fechaFin = "2026-12-18",
        franjas = new[]
        {
            new { diaSemana = "lunes", horaInicio = "08:00", horaFin = "09:30" },
            new { diaSemana = "miercoles", horaInicio = "10:00", horaFin = "11:30" },
        },
        bloqueIds = _bloques.Select(b => b.Id).ToArray(),
        cantidadImparticiones = cantidad,
        proporciones = new { teoria = 60, practica = 40, laboratorio = 0 },
        coberturaMinima = cobertura,
        nivelComplejidad = "medio",
    };

    private async Task<Horario> HorarioEnRevision()
    {
        using HttpClient cliente = Cliente(_coordinador);
        using HttpResponseMessage respuesta = await cliente.PostAsync(
            "/api/horarios/generar",
            RespuestaExtensions.Json(JsonSerializer.Serialize(Generacion(_coordinador))));
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Horario horario = _horarios.Horarios.Single();
        horario.EnviarAValidacion();
        horario.ValidarYEnviarARevision();
        return horario;
    }

    private Task<HttpResponseMessage> Revisar(HttpClient cliente, Guid horario, object cuerpo) =>
        cliente.PostAsync($"/api/horarios/{horario}/revision", RespuestaExtensions.Json(JsonSerializer.Serialize(cuerpo)));

    private Task<HttpResponseMessage> Sustituir(HttpClient cliente, Guid revision, object cuerpo) =>
        cliente.PostAsync($"/api/revisiones/{revision}/regenerar", RespuestaExtensions.Json(JsonSerializer.Serialize(cuerpo)));

    private static void AssertProblema(HttpResponseMessage respuesta, HttpStatusCode esperado)
    {
        Assert.Equal(esperado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Revisar_Aprobar_Responde201ConLaFormaDelContratoYApruebaElHorario()
    {
        Horario horario = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);

        using HttpResponseMessage respuesta = await Revisar(jefe, horario.Id, new { decision = "aprobado", observaciones = "Cumple" });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Guid id = json.GetProperty("id").GetGuid();
        Assert.EndsWith($"/api/revisiones/{id}", respuesta.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(
            new[]
            {
                "criteriosNuevaGeneracion", "decision", "estadoHorario", "fechaRevision", "horarioId", "horarioSustitutoId",
                "id", "jefeDepartamentoId", "observaciones", "programaId",
            },
            json.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal("aprobado", json.GetProperty("decision").GetString());
        Assert.Equal("aprobado", json.GetProperty("estadoHorario").GetString());
        Assert.Equal(_jefe, json.GetProperty("jefeDepartamentoId").GetGuid());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("horarioSustitutoId").ValueKind);
        Assert.Equal(EstadoHorario.Aprobado, horario.Estado);
    }

    [Fact]
    public async Task Revisar_SolicitarNuevaGeneracion_GuardaLosCriteriosYDejaRequiereRegeneracion()
    {
        Horario horario = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);

        using HttpResponseMessage respuesta = await Revisar(jefe, horario.Id, new
        {
            decision = "solicitarNuevaGeneracion",
            observaciones = "Mucha teoría",
            criteriosNuevaGeneracion = "Más práctica",
        });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal("Más práctica", json.GetProperty("criteriosNuevaGeneracion").GetString());
        Assert.Equal("requiereRegeneracion", json.GetProperty("estadoHorario").GetString());
    }

    [Theory]
    [InlineData("{\"decision\":\"solicitarNuevaGeneracion\"}")]
    [InlineData("{\"decision\":\"aprobado\",\"criteriosNuevaGeneracion\":\"no va\"}")]
    [InlineData("{\"decision\":\"quizas\"}")]
    [InlineData("{}")]
    public async Task Revisar_ConDatosInconsistentes_Responde400SinCambiarElHorario(string cuerpo)
    {
        Horario horario = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);

        using HttpResponseMessage respuesta = await jefe.PostAsync($"/api/horarios/{horario.Id}/revision", RespuestaExtensions.Json(cuerpo));

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
        Assert.Equal(EstadoHorario.EnRevision, horario.Estado);
        Assert.Empty(_revisiones.Revisiones);
    }

    [Fact]
    public async Task Revisar_SiLaPersonaNoEsJefe_Responde403_HorarioInexistente404_YYaRevisado409()
    {
        Horario horario = await HorarioEnRevision();

        using HttpClient noJefe = Cliente(_otroCoordinador);
        AssertProblema(await Revisar(noJefe, horario.Id, new { decision = "aprobado" }), HttpStatusCode.Forbidden);

        using HttpClient jefe = Cliente(_jefe);
        AssertProblema(await Revisar(jefe, Guid.NewGuid(), new { decision = "aprobado" }), HttpStatusCode.NotFound);

        Assert.Equal(HttpStatusCode.Created, (await Revisar(jefe, horario.Id, new { decision = "aprobado" })).StatusCode);
        using HttpResponseMessage otra = await Revisar(jefe, horario.Id, new { decision = "aprobado" });
        AssertProblema(otra, HttpStatusCode.Conflict);
        Assert.Equal("revision/estado-invalido", (await otra.LeerJsonAsync()).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Regenerar_ConSolicitudDeNuevaGeneracion_Responde201ConElSustitutoVinculadoYRechazaAlOriginal()
    {
        Horario original = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);
        JsonElement revision = await (await Revisar(jefe, original.Id, new
        {
            decision = "solicitarNuevaGeneracion",
            criteriosNuevaGeneracion = "Más práctica",
        })).LeerJsonAsync();
        Guid revisionId = revision.GetProperty("id").GetGuid();

        using HttpClient coordinador = Cliente(_otroCoordinador);
        using HttpResponseMessage respuesta = await Sustituir(coordinador, revisionId, Generacion(_otroCoordinador, cantidad: 6, cobertura: 0));

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        JsonElement nuevo = await respuesta.LeerJsonAsync();
        Assert.Equal(revisionId, nuevo.GetProperty("revisionOrigenId").GetGuid());
        Assert.Equal("generado", nuevo.GetProperty("estado").GetString());
        Assert.Equal(_otroCoordinador, nuevo.GetProperty("coordinadorId").GetGuid());
        Assert.Equal(_programa.Id, nuevo.GetProperty("programaId").GetGuid());
        Assert.Equal(EstadoHorario.Rechazado, original.Estado);

        using HttpResponseMessage consulta = await coordinador.GetAsync($"/api/revisiones/{revisionId}");
        JsonElement detalle = await consulta.LeerJsonAsync();
        Assert.Equal(nuevo.GetProperty("id").GetGuid(), detalle.GetProperty("horarioSustitutoId").GetGuid());
        Assert.Equal("rechazado", detalle.GetProperty("estadoHorario").GetString());
    }

    [Fact]
    public async Task Regenerar_SinSolucion_Responde409ConTipoYElOriginalSigueEnRequiereRegeneracion()
    {
        Horario original = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);
        Guid revisionId = (await (await Revisar(jefe, original.Id, new
        {
            decision = "solicitarNuevaGeneracion",
            criteriosNuevaGeneracion = "x",
        })).LeerJsonAsync()).GetProperty("id").GetGuid();
        using HttpClient coordinador = Cliente(_otroCoordinador);

        using HttpResponseMessage respuesta = await Sustituir(coordinador, revisionId, Generacion(_otroCoordinador, cantidad: 500, cobertura: 0));

        AssertProblema(respuesta, HttpStatusCode.Conflict);
        Assert.Equal("generacion/sin-solucion", (await respuesta.LeerJsonAsync()).GetProperty("type").GetString());
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task Regenerar_ErroresDeAccesoYEstado()
    {
        Horario original = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);
        Guid aprobada = (await (await Revisar(jefe, original.Id, new { decision = "aprobado" })).LeerJsonAsync()).GetProperty("id").GetGuid();
        using HttpClient coordinador = Cliente(_otroCoordinador);

        // Suplantación: el coordinador del cuerpo debe ser el autenticado.
        AssertProblema(await Sustituir(coordinador, aprobada, Generacion(_coordinador)), HttpStatusCode.Forbidden);
        // Una revisión aprobada no pide nueva generación.
        using HttpResponseMessage noSolicita = await Sustituir(coordinador, aprobada, Generacion(_otroCoordinador));
        AssertProblema(noSolicita, HttpStatusCode.Conflict);
        Assert.Equal("revision/estado-invalido", (await noSolicita.LeerJsonAsync()).GetProperty("type").GetString());
        // Revisión inexistente.
        AssertProblema(await Sustituir(coordinador, Guid.NewGuid(), Generacion(_otroCoordinador)), HttpStatusCode.NotFound);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task Regenerar_SegundaSolicitudParaLaMismaRevision_Responde409SustitutoExistente()
    {
        Horario original = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);
        Guid revisionId = (await (await Revisar(jefe, original.Id, new
        {
            decision = "solicitarNuevaGeneracion",
            criteriosNuevaGeneracion = "x",
        })).LeerJsonAsync()).GetProperty("id").GetGuid();
        using HttpClient coordinador = Cliente(_otroCoordinador);
        Assert.Equal(HttpStatusCode.Created, (await Sustituir(coordinador, revisionId, Generacion(_otroCoordinador, 6, 0))).StatusCode);

        using HttpResponseMessage segunda = await Sustituir(coordinador, revisionId, Generacion(_otroCoordinador, 4, 0));

        AssertProblema(segunda, HttpStatusCode.Conflict);
        Assert.Equal("revision/sustituto-existente", (await segunda.LeerJsonAsync()).GetProperty("type").GetString());
        Assert.Equal(2, _horarios.Horarios.Count);
    }

    [Fact]
    public async Task Revisar_ConRolCoordinadorSinJefe_Responde403YNoCambiaElHorario()
    {
        Horario horario = await HorarioEnRevision();
        using HttpClient coordinador = ClienteConRoles(_coordinador, "coordinador");

        AssertProblema(await Revisar(coordinador, horario.Id, new { decision = "aprobado" }), HttpStatusCode.Forbidden);
        Assert.Equal(EstadoHorario.EnRevision, horario.Estado);
        Assert.Empty(_revisiones.Revisiones);
    }

    [Fact]
    public async Task Regenerar_ConRolJefeSinCoordinador_Responde403YSinSustituto()
    {
        Horario original = await HorarioEnRevision();
        using HttpClient jefeCompleto = Cliente(_jefe);
        Guid revisionId = (await (await Revisar(jefeCompleto, original.Id, new
        {
            decision = "solicitarNuevaGeneracion",
            criteriosNuevaGeneracion = "x",
        })).LeerJsonAsync()).GetProperty("id").GetGuid();
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");

        AssertProblema(await Sustituir(jefe, revisionId, Generacion(_jefe)), HttpStatusCode.Forbidden);
        Assert.Equal(EstadoHorario.RequiereRegeneracion, original.Estado);
        Assert.Single(_horarios.Horarios);
    }

    [Fact]
    public async Task Consultar_ConRolAdministrador_Responde403()
    {
        using HttpClient administrador = ClienteConRoles(Guid.NewGuid(), "administrador");

        AssertProblema(await administrador.GetAsync("/api/revisiones"), HttpStatusCode.Forbidden);
        AssertProblema(await administrador.GetAsync($"/api/revisiones/{Guid.NewGuid()}"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Consultar_Listar_FiltraPorPendientesYObtenerInexistenteResponde404()
    {
        Horario original = await HorarioEnRevision();
        using HttpClient jefe = Cliente(_jefe);
        await Revisar(jefe, original.Id, new { decision = "solicitarNuevaGeneracion", criteriosNuevaGeneracion = "x" });

        using HttpResponseMessage lista = await jefe.GetAsync("/api/revisiones?pendienteRegeneracion=true&decision=solicitarNuevaGeneracion");
        JsonElement json = await lista.LeerJsonAsync();
        Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
        Assert.Equal(1, json.GetProperty("totalItems").GetInt32());
        Assert.Equal(original.Id, json.GetProperty("items")[0].GetProperty("horarioId").GetGuid());

        AssertProblema(await jefe.GetAsync($"/api/revisiones/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
        AssertProblema(await jefe.GetAsync("/api/revisiones?decision=quizas"), HttpStatusCode.BadRequest);
        AssertProblema(await jefe.GetAsync("/api/revisiones?pageSize=101"), HttpStatusCode.BadRequest);
    }
}
