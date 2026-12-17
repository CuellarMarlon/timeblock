using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Timeblock.Api.Authentication;
using Timeblock.Api.Tests.Support;
using Timeblock.Application.Asignaciones;
using Timeblock.Application.Horarios;
using Timeblock.Application.Tests.Asignaciones;
using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Api.Tests;

public sealed class AsignacionesEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeAsignacionRepository _repositorio = new();
    private readonly Guid _programa = Guid.NewGuid();
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly HorarioAsignable _horario;

    public AsignacionesEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _repositorio.Coordinadores.Add(_coordinador);
        _repositorio.Autorizaciones.Add(new AutorizacionCoordinador(
            _coordinador, _programa, new DateOnly(2026, 9, 1), null, false, true));
        _horario = _repositorio.AgregarHorario(_programa);
    }

    private HttpClient CrearCliente(DateTimeOffset? ahora = null, IActorActual? actor = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IAsignacionRepository>(_ => _repositorio));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(ahora ?? Ahora)));
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(
                    _ => actor ?? new ActorDePrueba(_coordinador)));
            }))
            .CreateClient();

    /// <summary>Cliente autenticado solo con el rol de estudiante.</summary>
    private HttpClient CrearClienteEstudiante(Guid estudianteId, FakeHorarioRepository? horarios = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IAsignacionRepository>(_ => _repositorio));
                if (horarios is not null)
                    services.Replace(ServiceDescriptor.Scoped<IHorarioRepository>(_ => horarios));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(_ => new ActorDePrueba(estudianteId)));
                services.AddAuthentication()
                    .AddScheme<AuthenticationSchemeOptions, AutenticacionEstudianteDePrueba>("estudiante", _ => { });
                services.PostConfigure<AuthenticationOptions>(options =>
                {
                    options.DefaultAuthenticateScheme = "estudiante";
                    options.DefaultChallengeScheme = "estudiante";
                    options.DefaultForbidScheme = "estudiante";
                });
            }))
            .CreateClient();

    [Fact]
    public async Task MiHorario_DeniegaHorariosAjenosAntesDeConsultarSuDetalle()
    {
        Guid propietario = await AsignarAlHorario(_repositorio.AgregarEstudianteMatriculado(_programa), _horario);
        var horarios = new FakeHorarioRepository();
        using HttpClient ajeno = CrearClienteEstudiante(Guid.NewGuid(), horarios);
        using HttpResponseMessage denegado = await ajeno.GetAsync($"/api/mis-horarios/{_horario.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, denegado.StatusCode);
        Assert.Equal(0, horarios.Consultas);

        using HttpClient propio = CrearClienteEstudiante(propietario, horarios);
        using HttpResponseMessage inexistente = await propio.GetAsync($"/api/mis-horarios/{_horario.Id}");
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.True(horarios.Consultas > 0);
    }

    private async Task<Guid> AsignarAlHorario(Guid estudiante, HorarioAsignable horario)
    {
        using HttpClient cliente = CrearCliente();
        using HttpResponseMessage respuesta = await Asignar(cliente, horario.Id, CuerpoAsignar(estudiante));
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(1, (await respuesta.LeerJsonAsync()).GetProperty("asignados").GetInt32());
        return estudiante;
    }

    private string CuerpoAsignar(params Guid[] estudiantes) =>
        JsonSerializer.Serialize(new { coordinadorId = _coordinador, estudiantesIds = estudiantes });

    private Task<HttpResponseMessage> Asignar(HttpClient cliente, Guid horarioId, string cuerpo) =>
        cliente.PostAsync($"/api/horarios/{horarioId}/asignaciones", RespuestaExtensions.Json(cuerpo));

    [Fact]
    public async Task Asignar_Responde200ConElResultadoDeCadaEstudiante()
    {
        Guid matriculado = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid inexistente = Guid.NewGuid();
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta =
            await Asignar(cliente, _horario.Id, CuerpoAsignar(matriculado, inexistente));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(1, json.GetProperty("asignados").GetInt32());
        Assert.Equal(1, json.GetProperty("rechazados").GetInt32());
        JsonElement[] resultados = json.GetProperty("resultados").EnumerateArray().ToArray();
        Assert.True(resultados[0].GetProperty("asignado").GetBoolean());
        Assert.Equal("2026-11-02T09:30:00Z", resultados[0].GetProperty("fechaAsignacion").GetString());
        Assert.Equal(JsonValueKind.Null, resultados[0].GetProperty("motivo").ValueKind);
        Assert.False(resultados[1].GetProperty("asignado").GetBoolean());
        Assert.Equal(AsignacionesService.MotivoEstudianteInexistente, resultados[1].GetProperty("motivo").GetString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"coordinadorId":"{coordinador}","estudiantesIds":[]}""")]
    [InlineData("""{"coordinadorId":"{coordinador}"}""")]
    public async Task Asignar_SolicitudInvalida_Responde400(string cuerpo)
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Asignar(
            cliente, _horario.Id, cuerpo.Replace("{coordinador}", _coordinador.ToString()));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Asignar_HorarioNoAprobado_Responde409()
    {
        HorarioAsignable generado = _repositorio.AgregarHorario(_programa, estado: EstadoHorario.Generado);
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await Asignar(cliente, generado.Id, CuerpoAsignar(estudiante));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
    }

    [Fact]
    public async Task Asignar_CoordinadorSinAutorizacion_Responde403()
    {
        Guid otro = Guid.NewGuid();
        _repositorio.Coordinadores.Add(otro);
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente(actor: new ActorDePrueba(otro));

        using HttpResponseMessage respuesta = await Asignar(cliente, _horario.Id,
            JsonSerializer.Serialize(new { coordinadorId = otro, estudiantesIds = new[] { estudiante } }));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Empty(_repositorio.Asignaciones);
    }

    [Fact]
    public async Task Asignar_EnNombreDeOtroCoordinador_Responde403()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente(actor: new ActorDePrueba(Guid.NewGuid()));

        using HttpResponseMessage respuesta = await Asignar(cliente, _horario.Id, CuerpoAsignar(estudiante));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Empty(_repositorio.Asignaciones);
    }

    [Fact]
    public async Task Cerrar_EnNombreDeOtroCoordinador_Responde403YLaDejaAbierta()
    {
        Guid estudiante = await AsignarAlHorario(_repositorio.AgregarEstudianteMatriculado(_programa), _horario);
        using HttpClient cliente = CrearCliente(Ahora.AddDays(1), new ActorDePrueba(Guid.NewGuid()));

        using HttpResponseMessage respuesta = await cliente.PostAsync(
            $"/api/horarios/{_horario.Id}/asignaciones/{estudiante}/cierre",
            RespuestaExtensions.Json(JsonSerializer.Serialize(new { coordinadorId = _coordinador })));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.True(Assert.Single(_repositorio.Asignaciones).EstaAbierta);
    }

    [Fact]
    public async Task ListarPorHorario_ProgramaNoAtendido_Responde403()
    {
        using HttpClient cliente = CrearCliente(actor: new ActorSinAlcance(_coordinador));

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios/{_horario.Id}/asignaciones");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task ListarPorHorario_HorarioInexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios/{Guid.NewGuid()}/asignaciones");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task ListarPorEstudiante_EstudianteNoAtendido_Responde403()
    {
        Guid estudiante = await AsignarAlHorario(_repositorio.AgregarEstudianteMatriculado(_programa), _horario);
        using HttpClient cliente = CrearCliente(actor: new ActorSinAlcance(_coordinador));

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/estudiantes/{estudiante}/asignaciones");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task ListarPorEstudiante_ComoCoordinador_SoloVeLosProgramasQueAtiende()
    {
        Guid otroPrograma = Guid.NewGuid();
        HorarioAsignable ajeno = _repositorio.AgregarHorario(otroPrograma);
        Guid estudiante = await AsignarAlHorario(_repositorio.AgregarEstudianteMatriculado(_programa), _horario);
        _repositorio.Matriculas.Add((estudiante, otroPrograma));
        _repositorio.Asignaciones.Add(AsignacionHorario.Crear(estudiante, ajeno.Id, Ahora));
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/estudiantes/{estudiante}/asignaciones");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement pagina = await respuesta.LeerJsonAsync();
        Assert.Equal(1, pagina.GetProperty("totalItems").GetInt32());
        Assert.Equal(_programa, pagina.GetProperty("items")[0].GetProperty("programaId").GetGuid());
    }

    [Fact]
    public async Task ListarPorEstudiante_ElPropioEstudianteVeTodoSuHistorial()
    {
        Guid otroPrograma = Guid.NewGuid();
        HorarioAsignable ajeno = _repositorio.AgregarHorario(otroPrograma);
        Guid estudiante = await AsignarAlHorario(_repositorio.AgregarEstudianteMatriculado(_programa), _horario);
        _repositorio.Asignaciones.Add(AsignacionHorario.Crear(estudiante, ajeno.Id, Ahora));
        using HttpClient cliente = CrearClienteEstudiante(estudiante);

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/estudiantes/{estudiante}/asignaciones");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(2, (await respuesta.LeerJsonAsync()).GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task Estudiante_NoConsultaOtrosNiAsigna_Responde403()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid otro = await AsignarAlHorario(_repositorio.AgregarEstudianteMatriculado(_programa), _horario);
        using HttpClient cliente = CrearClienteEstudiante(estudiante);

        using HttpResponseMessage ajeno = await cliente.GetAsync($"/api/estudiantes/{otro}/asignaciones");
        using HttpResponseMessage porHorario = await cliente.GetAsync($"/api/horarios/{_horario.Id}/asignaciones");
        using HttpResponseMessage asignar = await Asignar(cliente, _horario.Id, JsonSerializer.Serialize(
            new { coordinadorId = estudiante, estudiantesIds = new[] { estudiante } }));

        Assert.Equal(HttpStatusCode.Forbidden, ajeno.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, porHorario.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, asignar.StatusCode);
        Assert.Single(_repositorio.Asignaciones);
    }

    [Fact]
    public async Task SinSesion_Responde401()
    {
        using var factory = TimeblockApiFactory.ConSesionReal();
        using HttpClient cliente = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

        using HttpResponseMessage porHorario = await cliente.GetAsync($"/api/horarios/{_horario.Id}/asignaciones");
        using HttpResponseMessage porEstudiante =
            await cliente.GetAsync($"/api/estudiantes/{Guid.NewGuid()}/asignaciones");
        using HttpResponseMessage asignar = await Asignar(cliente, _horario.Id, CuerpoAsignar(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.Unauthorized, porHorario.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, porEstudiante.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, asignar.StatusCode);
    }

    [Fact]
    public async Task Asignar_HorarioInexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta =
            await Asignar(cliente, Guid.NewGuid(), CuerpoAsignar(Guid.NewGuid()));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task CerrarYListar_DevuelveLaAsignacionCerradaYFiltraVigentes()
    {
        Guid ana = _repositorio.AgregarEstudianteMatriculado(_programa);
        Guid luis = _repositorio.AgregarEstudianteMatriculado(_programa);
        using (HttpClient cliente = CrearCliente())
        {
            using HttpResponseMessage asignada = await Asignar(cliente, _horario.Id, CuerpoAsignar(ana, luis));
            Assert.Equal(HttpStatusCode.OK, asignada.StatusCode);
        }

        using HttpClient despues = CrearCliente(Ahora.AddDays(3));
        using HttpResponseMessage cierre = await despues.PostAsync(
            $"/api/horarios/{_horario.Id}/asignaciones/{luis}/cierre",
            RespuestaExtensions.Json(JsonSerializer.Serialize(new { coordinadorId = _coordinador })));
        using HttpResponseMessage vigentes =
            await despues.GetAsync($"/api/horarios/{_horario.Id}/asignaciones?vigentes=true");
        using HttpResponseMessage historial = await despues.GetAsync($"/api/estudiantes/{luis}/asignaciones");

        Assert.Equal(HttpStatusCode.OK, cierre.StatusCode);
        JsonElement cerrada = await cierre.LeerJsonAsync();
        Assert.Equal("2026-11-05T09:30:00Z", cerrada.GetProperty("fechaFinAsignacion").GetString());
        Assert.False(cerrada.GetProperty("vigente").GetBoolean());
        Assert.Equal(_programa, cerrada.GetProperty("programaId").GetGuid());
        Assert.Equal("2026-2027", cerrada.GetProperty("periodoAcademico").GetString());

        JsonElement pagina = await vigentes.LeerJsonAsync();
        Assert.Equal(1, pagina.GetProperty("totalItems").GetInt32());
        Assert.Equal(ana, pagina.GetProperty("items")[0].GetProperty("estudianteId").GetGuid());

        JsonElement propio = await historial.LeerJsonAsync();
        Assert.Equal(1, propio.GetProperty("totalItems").GetInt32());
        Assert.False(propio.GetProperty("items")[0].GetProperty("vigente").GetBoolean());
    }

    [Fact]
    public async Task Cerrar_SinAsignacionAbierta_Responde404()
    {
        Guid estudiante = _repositorio.AgregarEstudianteMatriculado(_programa);
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.PostAsync(
            $"/api/horarios/{_horario.Id}/asignaciones/{estudiante}/cierre",
            RespuestaExtensions.Json(JsonSerializer.Serialize(new { coordinadorId = _coordinador })));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Listar_EstudianteInexistente_Responde404()
    {
        using HttpClient cliente = CrearCliente();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/estudiantes/{Guid.NewGuid()}/asignaciones");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }
}

/// <summary>Coordinador autenticado que no atiende ningún programa ni estudiante.</summary>
internal sealed class ActorSinAlcance(Guid personaId) : IActorActual
{
    public Guid PersonaId => personaId;
    public DateOnly FechaUtc => new(2026, 11, 2);
    public Task<bool> AtiendeProgramaAsync(Guid programaId, CancellationToken ct) => Task.FromResult(false);
    public Task<bool> AtiendeEstudianteAsync(Guid estudianteId, CancellationToken ct) => Task.FromResult(false);
    public Task<bool> ComparteProgramaAsync(Guid coordinadorId, CancellationToken ct) => Task.FromResult(false);
}

/// <summary>Identidad sintética con el rol de estudiante y ningún otro.</summary>
internal sealed class AutenticacionEstudianteDePrueba(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identidad = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, "estudiante")],
            Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
    }
}
