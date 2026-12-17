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
using Timeblock.Application.Reportes;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Api.Tests;

public sealed class ReportesEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeReportesRepository _reportes = new();
    private readonly FakeReportesAsistenciaRepository _asistencia = new();
    private readonly Guid _programaA = Guid.NewGuid();
    private readonly Guid _programaB = Guid.NewGuid();
    private readonly Guid _asignatura = Guid.NewGuid();
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly Guid _otroCoordinador = Guid.NewGuid();
    private readonly Guid _jefe = Guid.NewGuid();

    public ReportesEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _reportes.Programas.Add(_programaA);
        _reportes.Programas.Add(_programaB);
        _reportes.Asignaturas.Add(_asignatura);
        _reportes.Coordinadores.Add(_coordinador);
        _reportes.Coordinadores.Add(_otroCoordinador);
    }

    private HttpClient Cliente(Guid actor, params string[] roles) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IReportesRepository>(_ => _reportes));
                services.Replace(ServiceDescriptor.Scoped<IReportesAsistenciaRepository>(_ => _asistencia));
                services.Replace(ServiceDescriptor.Scoped<IRepositorioAsistenciaAnalitica>(_ => _asistencia));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(
                    _ => new ActorDeReportes(actor, _programaA, _programaB)));
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "roles-reportes";
                    options.DefaultChallengeScheme = "roles-reportes";
                    options.DefaultForbidScheme = "roles-reportes";
                }).AddScheme<AuthenticationSchemeOptions, RolesDeReportes>("roles-reportes", _ => { });
            }))
            .CreateClient();

    private HttpClient ClienteConRoles(Guid actor, params string[] roles)
    {
        HttpClient cliente = Cliente(actor, roles);
        cliente.DefaultRequestHeaders.Add("X-Roles-Prueba", string.Join(',', roles));
        return cliente;
    }

    private sealed class RolesDeReportes(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            string[] roles = (Request.Headers["X-Roles-Prueba"].FirstOrDefault() ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var identidad = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                 .. roles.Select(rol => new Claim(ClaimTypes.Role, rol))],
                Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
        }
    }

    private sealed class ActorDeReportes(Guid personaId, params Guid[] programas) : IActorActual
    {
        public Guid PersonaId => personaId;
        public DateOnly FechaUtc => new(2026, 10, 12);

        public Task<bool> AtiendeProgramaAsync(Guid programaId, CancellationToken ct) =>
            Task.FromResult(programas.Contains(programaId));

        public Task<bool> AtiendeEstudianteAsync(Guid estudianteId, CancellationToken ct) =>
            Task.FromResult(false);

        public Task<bool> ComparteProgramaAsync(Guid coordinadorId, CancellationToken ct) =>
            Task.FromResult(false);
    }

    private sealed class FakeReportesAsistenciaRepository : IReportesAsistenciaRepository, IRepositorioAsistenciaAnalitica
    {
        public IReadOnlyList<CeldaAsistenciaReporte> Celdas { get; set; } = [];
        public IReadOnlyList<GrupoSolicitanteCelda> Grupos { get; set; } = [];
        public AlcanceReporte? UltimoAlcance { get; private set; }
        public Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct) => Task.FromResult(true);
        public Task<ReportesAsistenciaResultado> ObtenerReportesAsync(FiltroReporteAsistencia filtro, CancellationToken ct) =>
            new ReportesAsistenciaService(this).ObtenerAsync(filtro, ct);
        public Task<IReadOnlyList<CeldaAsistenciaReporte>> ObtenerCeldasAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
        { UltimoAlcance = filtro.Alcance; return Task.FromResult(Celdas); }
        public Task<IReadOnlyList<GrupoSolicitanteCelda>> CompararSolicitantesAsync(FiltroReporteAsistencia filtro, CancellationToken ct) => Task.FromResult(Grupos);
    }

    private static void AssertProblema(HttpResponseMessage respuesta, HttpStatusCode esperado)
    {
        Assert.Equal(esperado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
    }

    private void SembrarHorarioGenerado()
    {
        _reportes.HorariosGenerados.Add(new HorarioGeneradoReporte(
            Guid.NewGuid(), _programaA, "Informática", _coordinador, "Coordinadora",
            Ahora, "2026-1", EstadoHorario.Aprobado, 10, NivelComplejidad.Medio,
            0.6m, 0.4m, 0m, 1m));
    }

    [Fact]
    public async Task AsistenciaDesempeno_DevuelveInformesConTasasYCorrelacionCalculadas()
    {
        _asistencia.Celdas =
        [
            new(_programaA, "Informática", Guid.NewGuid(), "2026-1", new DateOnly(2026, 10, 1),
                Guid.NewGuid(), "Bloque A", NivelComplejidad.Bajo, _coordinador, "Coordinadora", 2, 1, 1, 0, 0),
            new(_programaA, "Informática", Guid.NewGuid(), "2026-1", new DateOnly(2026, 10, 2),
                Guid.NewGuid(), "Bloque B", NivelComplejidad.Alto, _coordinador, "Coordinadora", 2, 0, 2, 0, 0)
        ];
        _asistencia.Grupos = [new(_programaA, "Informática", "2026-1", "3A", 1, 1, 1, 2, 1)];
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync($"/api/reportes/asistencia-desempeno?programaId={_programaA}");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        JsonElement bloque = json.GetProperty("diezBloquesMayorInasistencia").EnumerateArray()
            .Single(x => x.GetProperty("descripcion").GetString() == "Bloque B");
        Assert.Equal(100m, bloque.GetProperty("tasaInasistencia").GetDecimal());
        JsonElement correlacion = Assert.Single(json.GetProperty("correlaciones").EnumerateArray());
        Assert.Equal(-1d, correlacion.GetProperty("correlacionPearson").GetDouble(), 10);
        Assert.Equal(2, json.GetProperty("desempenoHorarios").GetArrayLength());
        Assert.True(_asistencia.UltimoAlcance!.EsGlobal);
    }

    [Fact]
    public async Task AsistenciaDesempeno_CoordinadorFueraDeProgramaResponde403AntesDeConsultar()
    {
        using HttpClient coordinador = ClienteConRoles(_coordinador, "coordinador");
        using HttpResponseMessage respuesta = await coordinador.GetAsync(
            $"/api/reportes/asistencia-desempeno?programaId={Guid.NewGuid()}");
        AssertProblema(respuesta, HttpStatusCode.Forbidden);
        Assert.Empty(_asistencia.Celdas);
    }

    [Fact]
    public async Task HorariosGenerados_JefeVeTodosYLaFormaDelContratoEsLaAcordada()
    {
        SembrarHorarioGenerado();
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/horarios-generados?programaId={_programaA}&periodoAcademico=2026-1");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        Assert.Equal(1, json.GetProperty("totalItems").GetInt32());
        JsonElement item = Assert.Single(json.GetProperty("items").EnumerateArray());
        Assert.Equal(
            new[]
            {
                "creadorId", "creadorNombre", "estado", "fechaCreacion", "horarioId",
                "parametros", "periodoAcademico", "programaId", "programaNombre",
            },
            item.EnumerateObject().Select(propiedad => propiedad.Name).Order().ToArray());
        Assert.Equal("aprobado", item.GetProperty("estado").GetString());
        Assert.Equal("Coordinadora", item.GetProperty("creadorNombre").GetString());
        Assert.Equal(60, item.GetProperty("parametros").GetProperty("proporciones").GetProperty("teoria").GetInt32());
        Assert.Equal(100, item.GetProperty("parametros").GetProperty("coberturaMinima").GetInt32());
        Assert.True(_reportes.UltimoHorariosGenerados!.Alcance!.EsGlobal);
    }

    [Fact]
    public async Task HorariosGenerados_CoordinadorDeOtroProgramaRESPONDE403()
    {
        using HttpClient coordinador = ClienteConRoles(_coordinador, "coordinador");

        using HttpResponseMessage respuesta = await coordinador.GetAsync(
            $"/api/reportes/horarios-generados?programaId={Guid.NewGuid()}");

        AssertProblema(respuesta, HttpStatusCode.Forbidden);
        Assert.Null(_reportes.UltimoHorariosGenerados);
    }

    [Fact]
    public async Task HorariosGenerados_ProgramaInexistenteResponde404()
    {
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/horarios-generados?programaId={Guid.NewGuid()}");

        AssertProblema(respuesta, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task BloquesMasImpartidos_DevuelveLaListaYUsaElLimitePorDefecto()
    {
        _reportes.Bloques.Add(new BloqueMasImpartidoReporte(
            Guid.NewGuid(), "Índices", _asignatura, "Bases de datos",
            TipoActividad.Teoria, NivelComplejidad.Alto, 7));
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/bloques-mas-impartidos?programaId={_programaA}&complejidad=alto");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement json = await respuesta.LeerJsonAsync();
        JsonElement item = Assert.Single(json.EnumerateArray());
        Assert.Equal(7, item.GetProperty("imparticiones").GetInt32());
        Assert.Equal("alto", item.GetProperty("nivelComplejidad").GetString());
        Assert.Equal(20, _reportes.UltimoBloques!.Limite);
        Assert.Equal(NivelComplejidad.Alto, _reportes.UltimoBloques.Complejidad);
    }

    [Fact]
    public async Task HorariosValidados_CoordinadorSoloConsultaSuAlcanceYSeFiltraPorProgramaAjeno403()
    {
        _reportes.Validados.Add(new HorarioValidadoReporte(
            Guid.NewGuid(), _programaA, "Informática", Ahora, null));
        using HttpClient coordinador = ClienteConRoles(_coordinador, "coordinador");

        using HttpResponseMessage propia = await coordinador.GetAsync(
            $"/api/reportes/horarios-validados?coordinadorId={_otroCoordinador}&desde=2026-01-01&hasta=2026-12-31");
        Assert.Equal(HttpStatusCode.OK, propia.StatusCode);
        Assert.Equal(_coordinador, _reportes.UltimoValidados!.Alcance!.CoordinadorId);
        Assert.Equal(new DateOnly(2026, 10, 12), _reportes.UltimoValidados.Alcance.FechaVigencia);
        Assert.Equal(new DateOnly(2026, 1, 1), _reportes.UltimoValidados.Desde);
        Assert.Equal(new DateOnly(2026, 12, 31), _reportes.UltimoValidados.Hasta);
        Assert.Equal(_otroCoordinador, _reportes.UltimoValidados.CoordinadorId);

        using HttpResponseMessage ajena = await coordinador.GetAsync(
            $"/api/reportes/horarios-validados?coordinadorId={_otroCoordinador}&programaId={Guid.NewGuid()}");
        AssertProblema(ajena, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Comparacion_CoordinadorDebeAtenderTodosLosProgramasYJefeComparaCualquiera()
    {
        _reportes.Comparaciones.Add(new ComparacionProgramaReporte(
            _programaA, "Informática", 1, 10, [], [], 6, 4, 0, 2m, NivelComplejidad.Medio,
            new EquilibrioReporte(1, 0, 1, 1, 1, true)));
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");
        using HttpClient coordinador = ClienteConRoles(_coordinador, "coordinador");

        using HttpResponseMessage delJefe = await jefe.GetAsync(
            $"/api/reportes/comparacion-programas?programaIds={_programaA}&programaIds={_programaB}");
        Assert.Equal(HttpStatusCode.OK, delJefe.StatusCode);
        JsonElement item = Assert.Single((await delJefe.LeerJsonAsync()).EnumerateArray());
        Assert.Equal("Informática", item.GetProperty("programaNombre").GetString());
        Assert.True(item.GetProperty("equilibrio").GetProperty("equilibrado").GetBoolean());

        using HttpResponseMessage delCoordinador = await coordinador.GetAsync(
            $"/api/reportes/comparacion-programas?programaIds={_programaA}&programaIds={Guid.NewGuid()}");
        AssertProblema(delCoordinador, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Comparacion_ConMenosDeDosProgramasResponde400()
    {
        using HttpClient jefe = ClienteConRoles(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/comparacion-programas?programaIds={_programaA}");

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AdministradorYEstudianteNoTienenAcceso()
    {
        using HttpClient administrador = ClienteConRoles(Guid.NewGuid(), "administrador");
        using HttpClient estudiante = ClienteConRoles(Guid.NewGuid(), "estudiante");

        AssertProblema(await administrador.GetAsync(
            $"/api/reportes/horarios-generados?programaId={_programaA}"), HttpStatusCode.Forbidden);
        AssertProblema(await estudiante.GetAsync(
            $"/api/reportes/bloques-mas-impartidos?programaId={_programaA}"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SinSesion_Responde401()
    {
        using var factory = TimeblockApiFactory.ConSesionReal();
        using HttpClient cliente = factory.CreateClient();

        using HttpResponseMessage respuesta = await cliente.GetAsync(
            $"/api/reportes/horarios-generados?programaId={_programaA}");

        Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
    }
}
