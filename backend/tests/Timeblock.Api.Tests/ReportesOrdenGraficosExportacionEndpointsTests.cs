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

/// <summary>
/// M6-24: ordenación (RF44), gráficos (RF43) y exportación a PDF (RF45) de los
/// reportes, con los repositorios sustituidos por fakes (sin PostgreSQL).
/// </summary>
public sealed class ReportesOrdenGraficosExportacionEndpointsTests : IClassFixture<TimeblockApiFactory>
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);

    private readonly TimeblockApiFactory _factory;
    private readonly FakeReportesRepository _reportes = new();
    private readonly FakeReportesAsistenciaRepository _reportesAsistencia = new();
    private readonly Guid _programaA = Guid.NewGuid();
    private readonly Guid _programaB = Guid.NewGuid();
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly Guid _jefe = Guid.NewGuid();

    public ReportesOrdenGraficosExportacionEndpointsTests(TimeblockApiFactory factory)
    {
        _factory = factory;
        _reportes.Programas.Add(_programaA);
        _reportes.Programas.Add(_programaB);
        _reportes.Coordinadores.Add(_coordinador);
        _reportes.HorariosGenerados.Add(new HorarioGeneradoReporte(
            Guid.NewGuid(), _programaA, "Informática", _coordinador, "Coordinadora", Ahora,
            "01-09-2026 - 31-01-2027", EstadoHorario.Aprobado, 10, NivelComplejidad.Medio, 0.6m, 0.4m, 0m, 1m));
        _reportes.ResumenGenerados = new ResumenHorariosGenerados(
            new Dictionary<EstadoHorario, int> { [EstadoHorario.Aprobado] = 1 },
            new Dictionary<NivelComplejidad, int> { [NivelComplejidad.Medio] = 1 });
    }

    private HttpClient Cliente(Guid actor, params string[] roles)
    {
        HttpClient cliente = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Scoped<IReportesRepository>(_ => _reportes));
                services.Replace(ServiceDescriptor.Scoped<IReportesAsistenciaRepository>(_ => _reportesAsistencia));
                services.Replace(ServiceDescriptor.Scoped<IRepositorioAsistenciaAnalitica>(_ => _reportesAsistencia));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new RelojFijo(Ahora)));
                // El coordinador de las pruebas atiende el programa A, pero no el B.
                services.Replace(ServiceDescriptor.Scoped<IActorActual>(_ => new ActorDePrueba(actor, _programaA)));
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "roles-m624";
                    options.DefaultChallengeScheme = "roles-m624";
                    options.DefaultForbidScheme = "roles-m624";
                }).AddScheme<AuthenticationSchemeOptions, RolesDePrueba>("roles-m624", _ => { });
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
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
                 .. roles.Select(rol => new Claim(ClaimTypes.Role, rol))],
                Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(
                new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
        }
    }

    private sealed class ActorDePrueba(Guid personaId, params Guid[] programas) : IActorActual
    {
        public Guid PersonaId => personaId;
        public DateOnly FechaUtc => new(2026, 10, 12);

        public Task<bool> AtiendeProgramaAsync(Guid programaId, CancellationToken ct) =>
            Task.FromResult(programas.Contains(programaId));

        public Task<bool> AtiendeEstudianteAsync(Guid estudianteId, CancellationToken ct) => Task.FromResult(false);

        public Task<bool> ComparteProgramaAsync(Guid coordinadorId, CancellationToken ct) => Task.FromResult(false);
    }

    private sealed class FakeReportesAsistenciaRepository : IReportesAsistenciaRepository, IRepositorioAsistenciaAnalitica
    {
        public FiltroReporteAsistencia? UltimoFiltro { get; private set; }
        public Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct) => Task.FromResult(true);
        public Task<ReportesAsistenciaResultado> ObtenerReportesAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
        {
            UltimoFiltro = filtro;
            return Task.FromResult(new ReportesAsistenciaResultado([], [], [], []));
        }
        public Task<IReadOnlyList<CeldaAsistenciaReporte>> ObtenerCeldasAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
        { UltimoFiltro = filtro; return Task.FromResult<IReadOnlyList<CeldaAsistenciaReporte>>([]); }
        public Task<IReadOnlyList<GrupoSolicitanteCelda>> CompararSolicitantesAsync(FiltroReporteAsistencia filtro, CancellationToken ct)
        { UltimoFiltro = filtro; return Task.FromResult<IReadOnlyList<GrupoSolicitanteCelda>>([]); }
    }

    private static void AssertProblema(HttpResponseMessage respuesta, HttpStatusCode esperado)
    {
        Assert.Equal(esperado, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
    }

    // ---- Ordenación ----------------------------------------------------------------------

    [Fact]
    public async Task Orden_ValidoLlegaAlRepositorioConLaDireccion()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/horarios-generados?programaId={_programaA}&ordenarPor=parametros.cantidadImparticiones&direccion=DESC");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("parametros.cantidadImparticiones", _reportes.UltimoHorariosGenerados!.Orden!.Columna);
        Assert.True(_reportes.UltimoHorariosGenerados.Orden.Descendente);
    }

    [Fact]
    public async Task Orden_InvalidoResponde400ConErrorPorCampoEnCadaReporte()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");
        string[] rutas =
        [
            $"/api/reportes/horarios-generados?programaId={_programaA}&ordenarPor=imparticiones",
            $"/api/reportes/bloques-mas-impartidos?programaId={_programaA}&ordenarPor=fechaCreacion",
            $"/api/reportes/horarios-validados?coordinadorId={_coordinador}&ordenarPor=estado",
            $"/api/reportes/comparacion-programas?programaIds={_programaA}&programaIds={_programaB}&ordenarPor=creadorNombre"
        ];

        foreach (string ruta in rutas)
        {
            using HttpResponseMessage respuesta = await jefe.GetAsync(ruta);
            AssertProblema(respuesta, HttpStatusCode.BadRequest);
            JsonElement problema = await respuesta.LeerJsonAsync();
            Assert.True(problema.GetProperty("errors").TryGetProperty("ordenarPor", out _), ruta);
        }
    }

    [Fact]
    public async Task Orden_DireccionInvalidaResponde400()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/horarios-generados?programaId={_programaA}&direccion=arriba");

        AssertProblema(respuesta, HttpStatusCode.BadRequest);
        Assert.True((await respuesta.LeerJsonAsync()).GetProperty("errors").TryGetProperty("direccion", out _));
    }

    // ---- Gráficos -------------------------------------------------------------------------

    [Fact]
    public async Task Graficos_DevuelvenLosGraficosDelReporteYNoDependenDeLaPaginaNiDelOrden()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/reportes/horarios-generados/graficos?programaId={_programaA}&ordenarPor=estado&page=3");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        JsonElement graficos = (await respuesta.LeerJsonAsync()).GetProperty("graficos");
        Assert.Equal(2, graficos.GetArrayLength());
        Assert.Equal("horariosPorEstado", graficos[0].GetProperty("id").GetString());
        Assert.Equal("barras", graficos[0].GetProperty("tipo").GetString());
        JsonElement aprobado = graficos[0].GetProperty("series")[0].GetProperty("puntos")[4];
        Assert.Equal("aprobado", aprobado.GetProperty("clave").GetString());
        Assert.Equal(1, aprobado.GetProperty("valor").GetInt32());
        Assert.Null(_reportes.UltimoResumenHorariosGenerados!.Orden);
    }

    [Fact]
    public async Task Graficos_DeLosCuatroReportesRespondenParaElJefe()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");
        string[] rutas =
        [
            $"/api/reportes/horarios-generados/graficos?programaId={_programaA}",
            $"/api/reportes/bloques-mas-impartidos/graficos?programaId={_programaA}",
            $"/api/reportes/horarios-validados/graficos?coordinadorId={_coordinador}",
            $"/api/reportes/comparacion-programas/graficos?programaIds={_programaA}&programaIds={_programaB}"
        ];

        foreach (string ruta in rutas)
        {
            using HttpResponseMessage respuesta = await jefe.GetAsync(ruta);
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.True((await respuesta.LeerJsonAsync()).GetProperty("graficos").GetArrayLength() >= 2, ruta);
        }
    }

    [Fact]
    public async Task Graficos_AplicanElMismoAlcanceQueLaConsulta()
    {
        using HttpClient coordinador = Cliente(_coordinador, "coordinador");
        using HttpClient administrador = Cliente(Guid.NewGuid(), "administrador");
        using HttpClient estudiante = Cliente(Guid.NewGuid(), "estudiante");

        Assert.Equal(HttpStatusCode.OK, (await coordinador.GetAsync(
            $"/api/reportes/horarios-generados/graficos?programaId={_programaA}")).StatusCode);
        AssertProblema(await coordinador.GetAsync(
            $"/api/reportes/horarios-generados/graficos?programaId={_programaB}"), HttpStatusCode.Forbidden);
        AssertProblema(await coordinador.GetAsync(
            $"/api/reportes/comparacion-programas/graficos?programaIds={_programaA}&programaIds={_programaB}"),
            HttpStatusCode.Forbidden);
        AssertProblema(await administrador.GetAsync(
            $"/api/reportes/horarios-generados/graficos?programaId={_programaA}"), HttpStatusCode.Forbidden);
        AssertProblema(await estudiante.GetAsync(
            $"/api/reportes/bloques-mas-impartidos/graficos?programaId={_programaA}"), HttpStatusCode.Forbidden);
    }

    // ---- Exportación PDF ---------------------------------------------------------------------

    [Fact]
    public async Task ExportarReporte_EntregaUnPdfConNombreYSinCache()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");

        using HttpResponseMessage respuesta = await jefe.GetAsync(
            $"/api/exportaciones/reportes/horarios-generados?programaId={_programaA}&ordenarPor=creadorNombre");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("reporte-horarios-generados-2026-10-12.pdf", respuesta.Content.Headers.ContentDisposition?.FileName);
        Assert.Contains("no-store", respuesta.Headers.CacheControl?.ToString());
        byte[] contenido = await respuesta.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(contenido, 0, 5));
        Assert.Equal("creadorNombre", _reportes.UltimoHorariosGenerados!.Orden!.Columna);
    }

    [Fact]
    public async Task ExportarReporte_ExportaCadaReporteComoPdfParaElJefe()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");
        string[] rutas =
        [
            $"horarios-generados?programaId={_programaA}",
            $"bloques-mas-impartidos?programaId={_programaA}",
            $"horarios-validados?coordinadorId={_coordinador}",
            $"comparacion-programas?programaIds={_programaA}&programaIds={_programaB}",
            $"asistencia-desempeno?programaId={_programaA}&periodoAcademico=2026-2027&desde=2026-09-01&hasta=2026-12-31"
        ];

        foreach (string ruta in rutas)
        {
            using HttpResponseMessage respuesta = await jefe.GetAsync($"/api/exportaciones/reportes/{ruta}");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task ExportarAsistencia_ConservaFiltrosYAlcanceDelPrograma()
    {
        using HttpClient coordinador = Cliente(_coordinador, "coordinador");
        using HttpResponseMessage pdf = await coordinador.GetAsync(
            $"/api/exportaciones/reportes/asistencia-desempeno?programaId={_programaA}&periodoAcademico=2026-2027&horarioId={Guid.NewGuid()}&desde=2026-09-01");
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal(_programaA, _reportesAsistencia.UltimoFiltro!.ProgramaId);
        Assert.False(_reportesAsistencia.UltimoFiltro.Alcance!.EsGlobal);
        Assert.Equal("2026-2027", _reportesAsistencia.UltimoFiltro.PeriodoAcademico);

        using HttpResponseMessage ajeno = await coordinador.GetAsync(
            $"/api/exportaciones/reportes/asistencia-desempeno?programaId={_programaB}");
        AssertProblema(ajeno, HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ExportarReporte_LosErroresSalenComoJsonYNoComoPdf()
    {
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");

        AssertProblema(await jefe.GetAsync("/api/exportaciones/reportes/inexistente"), HttpStatusCode.BadRequest);
        AssertProblema(await jefe.GetAsync(
            $"/api/exportaciones/reportes/horarios-generados?programaId={_programaA}&ordenarPor=nope"),
            HttpStatusCode.BadRequest);
        AssertProblema(await jefe.GetAsync(
            $"/api/exportaciones/reportes/horarios-generados?programaId={_programaA}&page=1"),
            HttpStatusCode.BadRequest);
        AssertProblema(await jefe.GetAsync(
            $"/api/exportaciones/reportes/horarios-generados?programaId={Guid.NewGuid()}"),
            HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task ExportarReporte_NuncaDaMasAccesoQueLaConsulta()
    {
        // Paridad: para cada perfil y programa, la exportación responde lo mismo que el reporte JSON.
        (Guid actor, string[] roles)[] perfiles =
        [
            (_jefe, ["jefeDepartamento"]),
            (_coordinador, ["coordinador"]),
            (Guid.NewGuid(), ["administrador"]),
            (Guid.NewGuid(), ["estudiante"])
        ];

        foreach ((Guid actor, string[] roles) in perfiles)
        {
            using HttpClient cliente = Cliente(actor, roles);
            foreach (Guid programa in new[] { _programaA, _programaB })
            {
                using HttpResponseMessage consulta = await cliente.GetAsync(
                    $"/api/reportes/horarios-generados?programaId={programa}");
                using HttpResponseMessage exportacion = await cliente.GetAsync(
                    $"/api/exportaciones/reportes/horarios-generados?programaId={programa}");

                Assert.Equal(consulta.StatusCode, exportacion.StatusCode);
            }
        }
    }

    [Fact]
    public async Task ExportarListado_RespetaLosPermisosDeLaConsultaDeOrigen()
    {
        using HttpClient estudiante = Cliente(Guid.NewGuid(), "estudiante");
        using HttpClient coordinador = Cliente(_coordinador, "coordinador");
        using HttpClient jefe = Cliente(_jefe, "jefeDepartamento");

        foreach (string recurso in new[] { "personas", "cuentas", "programas", "asignaturas" })
            AssertProblema(await estudiante.GetAsync($"/api/exportaciones/listados/{recurso}"), HttpStatusCode.Forbidden);

        AssertProblema(await coordinador.GetAsync("/api/exportaciones/listados/cuentas"), HttpStatusCode.Forbidden);
        AssertProblema(await jefe.GetAsync("/api/exportaciones/listados/cuentas"), HttpStatusCode.Forbidden);
        AssertProblema(await jefe.GetAsync("/api/exportaciones/listados/matriculas"), HttpStatusCode.Forbidden);
        // El jefe solo consulta coordinadores.
        AssertProblema(await jefe.GetAsync("/api/exportaciones/listados/personas"), HttpStatusCode.Forbidden);
        AssertProblema(await jefe.GetAsync("/api/exportaciones/listados/inexistente"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ExportarReporte_AdministradorYEstudianteNoTienenAcceso()
    {
        using HttpClient administrador = Cliente(Guid.NewGuid(), "administrador");
        using HttpClient estudiante = Cliente(Guid.NewGuid(), "estudiante");

        AssertProblema(await administrador.GetAsync(
            $"/api/exportaciones/reportes/horarios-generados?programaId={_programaA}"), HttpStatusCode.Forbidden);
        AssertProblema(await estudiante.GetAsync(
            $"/api/exportaciones/reportes/comparacion-programas?programaIds={_programaA}&programaIds={_programaB}"),
            HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Exportaciones_SinSesionResponden401()
    {
        using var factory = TimeblockApiFactory.ConSesionReal();
        using HttpClient cliente = factory.CreateClient();

        foreach (string ruta in new[]
                 {
                     $"/api/exportaciones/reportes/horarios-generados?programaId={_programaA}",
                     "/api/exportaciones/mis-datos",
                     "/api/exportaciones/listados/aulas",
                     $"/api/reportes/horarios-generados/graficos?programaId={_programaA}"
                 })
        {
            using HttpResponseMessage respuesta = await cliente.GetAsync(ruta);
            Assert.Equal(HttpStatusCode.Unauthorized, respuesta.StatusCode);
        }
    }
}
