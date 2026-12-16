using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timeblock.Api.Authentication;
using Timeblock.Api.Tests.Support;
using Timeblock.Application.Solicitudes;
using Timeblock.Application.Tests.Solicitudes;
using Timeblock.Domain.Solicitudes;

namespace Timeblock.Api.Tests;

public sealed class SolicitudesCambioEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeSolicitudCambioRepository _repositorio = new();
    private readonly Guid _programa = Guid.NewGuid();
    private readonly Guid _asignado;
    private readonly Guid _apoyo;
    private readonly Guid _estudiante;
    private readonly HorarioSolicitable _horario;

    public SolicitudesCambioEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _asignado = _repositorio.AgregarCoordinador("Asignado", _programa);
        _apoyo = _repositorio.AgregarCoordinador("Apoyo", _programa);
        _estudiante = _repositorio.AgregarEstudiante(_asignado);
        _horario = _repositorio.AgregarHorario(_programa);
        _repositorio.Asignar(_estudiante, _horario.Id, Ahora.AddDays(-10));
    }

    /// <summary>Cliente autenticado solo con el rol de estudiante.</summary>
    private HttpClient CrearClienteEstudiante(Guid? estudianteId = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                Configurar(services, estudianteId ?? _estudiante);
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

    /// <summary>Cliente con los roles de administrador, coordinador y jefe, pero no de estudiante.</summary>
    private HttpClient CrearClienteSinRolEstudiante(Guid? personaId = null) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                Configurar(services, personaId ?? _asignado)))
            .CreateClient();

    private void Configurar(IServiceCollection services, Guid personaId)
    {
        services.Replace(ServiceDescriptor.Scoped<ISolicitudCambioRepository>(_ => _repositorio));
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
        services.Replace(ServiceDescriptor.Scoped<IActorActual>(_ => new ActorDePrueba(personaId)));
    }

    private static Task<HttpResponseMessage> Crear(HttpClient cliente, object cuerpo) =>
        cliente.PostAsync("/api/solicitudes-cambio", RespuestaExtensions.Json(JsonSerializer.Serialize(cuerpo)));

    private Task<HttpResponseMessage> CrearValida(HttpClient cliente, Guid? apoyo = null) =>
        Crear(cliente, new { horarioOriginalId = _horario.Id, motivo = "Choque con el trabajo", coordinadorApoyoId = apoyo });

    private static Task<HttpResponseMessage> CambiarApoyo(HttpClient cliente, Guid solicitudId, string cuerpo) =>
        cliente.PutAsync($"/api/solicitudes-cambio/{solicitudId}/apoyo", RespuestaExtensions.Json(cuerpo));

    private SolicitudCambio SolicitudDe(Guid estudiante, Guid horarioId)
    {
        var solicitud = SolicitudCambio.Crear(Guid.NewGuid(), estudiante, horarioId, Ahora, "Motivo", null);
        _repositorio.Solicitudes.Add(solicitud);
        return solicitud;
    }

    // ---------------------------------------------------------------- Crear

    [Fact]
    public async Task Crear_Responde201ConLaSolicitudPendienteYSuUbicacion()
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await CrearValida(cliente, _apoyo);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        SolicitudCambio guardada = Assert.Single(_repositorio.Solicitudes);
        Assert.EndsWith($"/api/solicitudes-cambio/{guardada.Id}", respuesta.Headers.Location!.ToString());
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(guardada.Id, json.GetProperty("id").GetGuid());
        Assert.Equal(_estudiante, json.GetProperty("estudianteId").GetGuid());
        Assert.Equal(_horario.Id, json.GetProperty("horarioOriginalId").GetGuid());
        Assert.Equal(_programa, json.GetProperty("programaId").GetGuid());
        Assert.Equal("2026-2027", json.GetProperty("periodoAcademico").GetString());
        Assert.Equal("2026-11-02T09:30:00Z", json.GetProperty("fechaSolicitud").GetString());
        Assert.Equal("pendiente", json.GetProperty("estado").GetString());
        Assert.Equal("Choque con el trabajo", json.GetProperty("motivo").GetString());
        Assert.Equal(_apoyo, json.GetProperty("coordinadorApoyo").GetProperty("id").GetGuid());
        Assert.Equal("Apoyo", json.GetProperty("coordinadorApoyo").GetProperty("nombre").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("fechaResolucion").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("resultado").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("horarioNuevoId").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("coordinadorResolutorId").ValueKind);
    }

    [Fact]
    public async Task Crear_SinApoyo_DevuelveApoyoNulo()
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await CrearValida(cliente);

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await respuesta.LeerJsonAsync()).GetProperty("coordinadorApoyo").ValueKind);
    }

    [Fact]
    public async Task Crear_ElEstudianteEsElDeLaSesion()
    {
        Guid otro = _repositorio.AgregarEstudiante(_asignado);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await Crear(cliente, new
        {
            estudianteId = otro,
            horarioOriginalId = _horario.Id,
            motivo = "Intento de suplantación",
        });

        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        Assert.Equal(_estudiante, Assert.Single(_repositorio.Solicitudes).EstudianteId);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"horarioOriginalId":"{horario}"}""")]
    [InlineData("""{"horarioOriginalId":"{horario}","motivo":"   "}""")]
    [InlineData("""{"horarioOriginalId":"00000000-0000-0000-0000-000000000000","motivo":"m"}""")]
    [InlineData("""{"horarioOriginalId":"no-es-uuid","motivo":"m"}""")]
    public async Task Crear_SolicitudInvalida_Responde400(string cuerpo)
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.PostAsync(
            "/api/solicitudes-cambio",
            RespuestaExtensions.Json(cuerpo.Replace("{horario}", _horario.Id.ToString())));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Empty(_repositorio.Solicitudes);
    }

    [Fact]
    public async Task Crear_SinAsignacionVigente_Responde409PorRII06()
    {
        HorarioSolicitable ajeno = _repositorio.AgregarHorario(_programa);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await Crear(cliente, new { horarioOriginalId = ajeno.Id, motivo = "m" });

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
        Assert.Equal(
            SolicitudesCambioService.MensajeSinAsignacion,
            (await respuesta.LeerJsonAsync()).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Crear_ConSolicitudActivaParaElMismoHorario_Responde409()
    {
        using HttpClient cliente = CrearClienteEstudiante();
        using HttpResponseMessage primera = await CrearValida(cliente);

        using HttpResponseMessage segunda = await CrearValida(cliente);

        Assert.Equal(HttpStatusCode.Created, primera.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, segunda.StatusCode);
        Assert.Single(_repositorio.Solicitudes);
    }

    [Fact]
    public async Task Crear_ConApoyoNoValido_Responde409O404()
    {
        Guid ajeno = _repositorio.AgregarCoordinador("Ajeno", Guid.NewGuid());
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage asignado = await CrearValida(cliente, _asignado);
        using HttpResponseMessage sinPrograma = await CrearValida(cliente, ajeno);
        using HttpResponseMessage inexistente = await CrearValida(cliente, Guid.NewGuid());

        Assert.Equal(HttpStatusCode.Conflict, asignado.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, sinPrograma.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
        Assert.Empty(_repositorio.Solicitudes);
    }

    [Fact]
    public async Task Crear_HorarioInexistente_Responde404()
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await Crear(cliente, new { horarioOriginalId = Guid.NewGuid(), motivo = "m" });

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    // ---------------------------------------------------------------- Consultar

    [Fact]
    public async Task Obtener_LaPropia_Responde200()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/solicitudes-cambio/{solicitud.Id}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(solicitud.Id, (await respuesta.LeerJsonAsync()).GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Obtener_DeOtroEstudiante_Responde403YNoMuestraDatos()
    {
        Guid otro = _repositorio.AgregarEstudiante(_asignado);
        SolicitudCambio ajena = SolicitudDe(otro, _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/solicitudes-cambio/{ajena.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.DoesNotContain("Motivo", await respuesta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Obtener_Inexistente_Responde404()
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/solicitudes-cambio/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
    }

    [Fact]
    public async Task Listar_DevuelveSoloLasPropiasYFiltraPorEstado()
    {
        SolicitudCambio propia = SolicitudDe(_estudiante, _horario.Id);
        HorarioSolicitable otroHorario = _repositorio.AgregarHorario(_programa);
        SolicitudCambio rechazada = SolicitudDe(_estudiante, otroHorario.Id);
        FakeSolicitudCambioRepository.FijarEstado(rechazada, EstadoSolicitud.Rechazada);
        SolicitudDe(_repositorio.AgregarEstudiante(_asignado), _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        JsonElement todas = await (await cliente.GetAsync("/api/solicitudes-cambio")).LeerJsonAsync();
        JsonElement pendientes = await (await cliente.GetAsync("/api/solicitudes-cambio?estado=pendiente")).LeerJsonAsync();
        JsonElement porHorario = await (await cliente.GetAsync(
            $"/api/solicitudes-cambio?horarioOriginalId={otroHorario.Id}&pageSize=5")).LeerJsonAsync();

        Assert.Equal(2, todas.GetProperty("totalItems").GetInt32());
        JsonElement pendiente = Assert.Single(pendientes.GetProperty("items").EnumerateArray());
        Assert.Equal(propia.Id, pendiente.GetProperty("id").GetGuid());
        JsonElement delHorario = Assert.Single(porHorario.GetProperty("items").EnumerateArray());
        Assert.Equal("rechazada", delHorario.GetProperty("estado").GetString());
        Assert.Equal(5, porHorario.GetProperty("pageSize").GetInt32());
    }

    [Theory]
    [InlineData("?estado=desconocido")]
    [InlineData("?page=0")]
    public async Task Listar_FiltroInvalido_Responde400(string consulta)
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/solicitudes-cambio{consulta}");

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    // ---------------------------------------------------------------- Apoyo

    [Fact]
    public async Task CambiarApoyo_Responde200ConElNuevoCoordinador()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await CambiarApoyo(
            cliente, solicitud.Id, JsonSerializer.Serialize(new { coordinadorApoyoId = _apoyo }));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal(_apoyo, solicitud.CoordinadorApoyoId);
        Assert.Equal("Apoyo", (await respuesta.LeerJsonAsync())
            .GetProperty("coordinadorApoyo").GetProperty("nombre").GetString());
    }

    [Fact]
    public async Task CambiarApoyo_DeOtroEstudiante_Responde403()
    {
        SolicitudCambio ajena = SolicitudDe(_repositorio.AgregarEstudiante(_asignado), _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await CambiarApoyo(
            cliente, ajena.Id, JsonSerializer.Serialize(new { coordinadorApoyoId = _apoyo }));

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Null(ajena.CoordinadorApoyoId);
    }

    [Fact]
    public async Task CambiarApoyo_EnSolicitudConcluida_Responde409()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        FakeSolicitudCambioRepository.FijarEstado(solicitud, EstadoSolicitud.Cancelada);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await CambiarApoyo(
            cliente, solicitud.Id, JsonSerializer.Serialize(new { coordinadorApoyoId = _apoyo }));

        Assert.Equal(HttpStatusCode.Conflict, respuesta.StatusCode);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"coordinadorApoyoId":null}""")]
    public async Task CambiarApoyo_SinCoordinador_Responde400(string cuerpo)
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await CambiarApoyo(cliente, solicitud.Id, cuerpo);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    // ---------------------------------------------------------------- Coordinadores de apoyo

    [Fact]
    public async Task CoordinadoresApoyo_DevuelveSoloDatosDeIdentificacion()
    {
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios/{_horario.Id}/coordinadores-apoyo");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement coordinador = Assert.Single((await respuesta.LeerJsonAsync()).EnumerateArray());
        Assert.Equal(_apoyo, coordinador.GetProperty("id").GetGuid());
        Assert.Equal("Apoyo", coordinador.GetProperty("nombre").GetString());
        Assert.Equal("Matemática", coordinador.GetProperty("especialidad").GetString());
        Assert.Equal(["id", "nombre", "especialidad"], coordinador.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task CoordinadoresApoyo_DeUnHorarioNoAsignado_Responde403()
    {
        HorarioSolicitable ajeno = _repositorio.AgregarHorario(_programa);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/horarios/{ajeno.Id}/coordinadores-apoyo");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    // ---------------------------------------------------------------- Permisos

    [Fact]
    public async Task OtrosPerfiles_Responden403()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteSinRolEstudiante();

        using HttpResponseMessage crear = await CrearValida(cliente);
        using HttpResponseMessage listar = await cliente.GetAsync("/api/solicitudes-cambio");
        using HttpResponseMessage apoyo = await CambiarApoyo(
            cliente, solicitud.Id, JsonSerializer.Serialize(new { coordinadorApoyoId = _apoyo }));
        using HttpResponseMessage coordinadores =
            await cliente.GetAsync($"/api/horarios/{_horario.Id}/coordinadores-apoyo");

        Assert.All(
            [crear, listar, apoyo, coordinadores],
            r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Single(_repositorio.Solicitudes);
        Assert.Null(solicitud.CoordinadorApoyoId);
    }

    [Fact]
    public async Task RutasDeCoordinador_ElEstudianteRecibe403()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        HorarioSolicitable nuevo = _repositorio.AgregarHorario(_programa);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage bandeja = await cliente.GetAsync("/api/solicitudes-cambio/bandeja");
        using HttpResponseMessage revision = await Post(cliente, solicitud.Id, "revision", null);
        using HttpResponseMessage aprobar = await Post(cliente, solicitud.Id, "aprobacion", new { horarioNuevoId = nuevo.Id });
        using HttpResponseMessage rechazar = await Post(cliente, solicitud.Id, "rechazo", new { resultado = "No" });

        Assert.All(
            [bandeja, revision, aprobar, rechazar],
            r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(EstadoSolicitud.Pendiente, solicitud.Estado);
    }

    // ---------------------------------------------------------------- Gestión (M6-20)

    private static Task<HttpResponseMessage> Post(HttpClient cliente, Guid solicitudId, string accion, object? cuerpo) =>
        cliente.PostAsync(
            $"/api/solicitudes-cambio/{solicitudId}/{accion}",
            cuerpo is null ? null : RespuestaExtensions.Json(JsonSerializer.Serialize(cuerpo)));

    [Fact]
    public async Task Obtener_ComoCoordinadorHabilitado_IncluyeElNombreDelEstudiante()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/solicitudes-cambio/{solicitud.Id}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(solicitud.Id, json.GetProperty("id").GetGuid());
        Assert.Equal(FakeSolicitudCambioRepository.NombreEstudiante, json.GetProperty("nombreEstudiante").GetString());
    }

    [Fact]
    public async Task Obtener_ComoCoordinadorNoHabilitado_Responde403()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        Guid ajeno = _repositorio.AgregarCoordinador("Ajeno", _programa);
        using HttpClient cliente = CrearClienteSinRolEstudiante(ajeno);

        using HttpResponseMessage respuesta = await cliente.GetAsync($"/api/solicitudes-cambio/{solicitud.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    [Fact]
    public async Task Bandeja_DevuelveLasQueGestionaElCoordinadorYFiltraPorEstado()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage todas = await cliente.GetAsync("/api/solicitudes-cambio/bandeja");
        using HttpResponseMessage aprobadas = await cliente.GetAsync("/api/solicitudes-cambio/bandeja?estado=aprobada");

        Assert.Equal(HttpStatusCode.OK, todas.StatusCode);
        JsonElement items = (await todas.LeerJsonAsync()).GetProperty("items");
        Assert.Equal(solicitud.Id, Assert.Single(items.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty((await aprobadas.LeerJsonAsync()).GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task PonerEnRevision_Responde200EnRevisionY409SiSeRepite()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage primera = await Post(cliente, solicitud.Id, "revision", null);
        using HttpResponseMessage segunda = await Post(cliente, solicitud.Id, "revision", null);

        Assert.Equal(HttpStatusCode.OK, primera.StatusCode);
        Assert.Equal("enRevision", (await primera.LeerJsonAsync()).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, segunda.StatusCode);
    }

    [Fact]
    public async Task Aprobar_Responde200ConElHorarioNuevoYElResolutor()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        HorarioSolicitable nuevo = _repositorio.AgregarHorario(_programa);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage respuesta = await Post(
            cliente, solicitud.Id, "aprobacion", new { horarioNuevoId = nuevo.Id, resultado = "Grupo de la tarde" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal("aprobada", json.GetProperty("estado").GetString());
        Assert.Equal(nuevo.Id, json.GetProperty("horarioNuevoId").GetGuid());
        Assert.Equal(_asignado, json.GetProperty("coordinadorResolutorId").GetGuid());
        Assert.Equal("Grupo de la tarde", json.GetProperty("resultado").GetString());
        Assert.Equal("2026-11-02T09:30:00Z", json.GetProperty("fechaResolucion").GetString());
        Assert.Contains(_repositorio.Asignaciones, a => a.HorarioId == nuevo.Id && a.EstaAbierta);
    }

    [Fact]
    public async Task Aprobar_SinHorarioNuevo_Responde400YConcluida409()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        HorarioSolicitable nuevo = _repositorio.AgregarHorario(_programa);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage sinHorario = await Post(cliente, solicitud.Id, "aprobacion", new { resultado = "Sí" });
        Assert.Equal(HttpStatusCode.BadRequest, sinHorario.StatusCode);

        FakeSolicitudCambioRepository.FijarEstado(solicitud, EstadoSolicitud.Cancelada);
        using HttpResponseMessage concluida = await Post(
            cliente, solicitud.Id, "aprobacion", new { horarioNuevoId = nuevo.Id });
        Assert.Equal(HttpStatusCode.Conflict, concluida.StatusCode);
    }

    [Fact]
    public async Task Rechazar_SinResultadoResponde400YConResultado200()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage sinResultado = await Post(cliente, solicitud.Id, "rechazo", new { });
        using HttpResponseMessage rechazada = await Post(cliente, solicitud.Id, "rechazo", new { resultado = "No hay plazas" });

        Assert.Equal(HttpStatusCode.BadRequest, sinResultado.StatusCode);
        Assert.Equal(HttpStatusCode.OK, rechazada.StatusCode);
        Assert.Equal("rechazada", (await rechazada.LeerJsonAsync()).GetProperty("estado").GetString());
    }

    [Fact]
    public async Task Cancelar_ElEstudianteSinCuerpo_Responde200SinResolutor()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante();

        using HttpResponseMessage respuesta = await Post(cliente, solicitud.Id, "cancelacion", null);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal("cancelada", json.GetProperty("estado").GetString());
        Assert.Equal(JsonValueKind.Null, json.GetProperty("resultado").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.GetProperty("coordinadorResolutorId").ValueKind);
    }

    [Fact]
    public async Task Cancelar_OtroEstudiante_Responde403()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteEstudiante(Guid.NewGuid());

        using HttpResponseMessage respuesta = await Post(cliente, solicitud.Id, "cancelacion", new { motivo = "m" });

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.Equal(EstadoSolicitud.Pendiente, solicitud.Estado);
    }

    [Fact]
    public async Task Cancelar_ElCoordinadorSinMotivoResponde400YConMotivoQuedaComoResolutor()
    {
        SolicitudCambio solicitud = SolicitudDe(_estudiante, _horario.Id);
        using HttpClient cliente = CrearClienteSinRolEstudiante(_asignado);

        using HttpResponseMessage sinMotivo = await Post(cliente, solicitud.Id, "cancelacion", null);
        using HttpResponseMessage conMotivo = await Post(
            cliente, solicitud.Id, "cancelacion", new { motivo = "Se dio de baja del grupo" });

        Assert.Equal(HttpStatusCode.BadRequest, sinMotivo.StatusCode);
        Assert.Equal(HttpStatusCode.OK, conMotivo.StatusCode);
        JsonElement json = await conMotivo.LeerJsonAsync();
        Assert.Equal(_asignado, json.GetProperty("coordinadorResolutorId").GetGuid());
        Assert.Equal("Se dio de baja del grupo", json.GetProperty("resultado").GetString());
    }

    [Fact]
    public async Task SinSesion_Responde401()
    {
        using var factory = TimeblockApiFactory.ConSesionReal();
        using HttpClient cliente = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false
        });

        using HttpResponseMessage crear = await CrearValida(cliente);
        using HttpResponseMessage listar = await cliente.GetAsync("/api/solicitudes-cambio");
        using HttpResponseMessage obtener = await cliente.GetAsync($"/api/solicitudes-cambio/{Guid.NewGuid()}");
        using HttpResponseMessage apoyo = await CambiarApoyo(
            cliente, Guid.NewGuid(), JsonSerializer.Serialize(new { coordinadorApoyoId = _apoyo }));
        using HttpResponseMessage coordinadores =
            await cliente.GetAsync($"/api/horarios/{_horario.Id}/coordinadores-apoyo");
        using HttpResponseMessage bandeja = await cliente.GetAsync("/api/solicitudes-cambio/bandeja");
        using HttpResponseMessage revision = await Post(cliente, Guid.NewGuid(), "revision", null);
        using HttpResponseMessage aprobar = await Post(cliente, Guid.NewGuid(), "aprobacion", new { horarioNuevoId = Guid.NewGuid() });
        using HttpResponseMessage rechazar = await Post(cliente, Guid.NewGuid(), "rechazo", new { resultado = "No" });
        using HttpResponseMessage cancelar = await Post(cliente, Guid.NewGuid(), "cancelacion", null);

        Assert.All(
            [crear, listar, obtener, apoyo, coordinadores, bandeja, revision, aprobar, rechazar, cancelar],
            r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }
}
