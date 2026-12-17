using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Timeblock.Api.Tests.Support;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;
using Timeblock.Infrastructure.Seguridad;

namespace Timeblock.Api.Tests;

public sealed class SesionesEndpointsTests
{
    [Fact]
    public async Task PanelCuentas_RestringeAccesoYExponeListadoYAltaConjunta()
    {
        var entorno = new Entorno();
        using var factory = TimeblockApiFactory.ConSesionReal();
        using var app = CrearAplicacion(factory, entorno);
        using var cliente = CrearCliente(app);
        var solicitud = new { persona = new { nombre = "Ana", perfil = new { tipo = "jefeDepartamento" } }, usuario = "ana", contrasena = "clave" };

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/cuentas")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.PostAsJsonAsync("/api/cuentas/persona", solicitud)).StatusCode);
        string admin = await IniciarAsync(cliente, "admin", "clave-admin");
        string jefe = await IniciarAsync(cliente, "jefe", "clave-jefe");
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(cliente, HttpMethod.Get, "/api/cuentas", jefe)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", jefe, solicitud)).StatusCode);

        HttpResponseMessage creada = await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", admin, solicitud);
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        Assert.NotNull(creada.Headers.Location);
        string json = await creada.Content.ReadAsStringAsync();
        Assert.DoesNotContain("clave", json);
        Assert.DoesNotContain("hash", json, StringComparison.OrdinalIgnoreCase);
        using var datos = JsonDocument.Parse(json);
        Guid personaId = datos.RootElement.GetProperty("persona").GetProperty("id").GetGuid();
        Assert.Equal(personaId, datos.RootElement.GetProperty("cuenta").GetProperty("personaId").GetGuid());
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, creada.Headers.Location!.ToString(), admin)).StatusCode);

        HttpResponseMessage listado = await EnviarAsync(cliente, HttpMethod.Get, $"/api/cuentas?personaId={personaId}&page=1&pageSize=1", admin);
        Assert.Equal(HttpStatusCode.OK, listado.StatusCode);
        using var pagina = JsonDocument.Parse(await listado.Content.ReadAsStringAsync());
        Assert.Equal(1, pagina.RootElement.GetProperty("totalItems").GetInt32());
        Assert.Equal("ana", pagina.RootElement.GetProperty("items")[0].GetProperty("usuario").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(cliente, HttpMethod.Get, "/api/cuentas?pageSize=101", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(cliente, HttpMethod.Get, "/api/cuentas?page=2147483647&pageSize=100", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarAsync(cliente, HttpMethod.Get, $"/api/cuentas?personaId={Guid.Empty}", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", admin, new { usuario = "sin-persona", contrasena = "clave" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", admin,
            new { persona = new { nombre = "", perfil = new { tipo = "jefeDepartamento" } }, usuario = "otro", contrasena = "clave" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", admin,
            new { persona = new { nombre = "Otra", perfil = new { tipo = "jefeDepartamento" } }, usuario = " ", contrasena = "clave" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", admin,
            new { persona = new { nombre = "Estudiante", perfil = new { tipo = "estudiante", edad = 20, grupo = "C1", coordinadorId = Guid.NewGuid() } }, usuario = "estudiante", contrasena = "clave" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas/persona", admin, solicitud)).StatusCode);
        Assert.Single(entorno.Personas.Guardadas, p => p.Nombre == "Ana");
    }

    [Fact]
    public async Task Sesion_CaducaPorInactividadYSeRenuevaConUso()
    {
        var entorno = new Entorno();
        using var factory = TimeblockApiFactory.ConSesionReal();
        using var app = CrearAplicacion(factory, entorno);
        using var cliente = CrearCliente(app);
        string cookie = await IniciarAsync(cliente, "admin", "clave-admin");

        entorno.Reloj.Avanzar(TimeSpan.FromMinutes(16));
        HttpResponseMessage activa = await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", cookie);
        Assert.Equal(HttpStatusCode.OK, activa.StatusCode);
        string renovada = LeerCookie(activa);

        entorno.Reloj.Avanzar(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", renovada)).StatusCode);

        entorno.Reloj.Avanzar(TimeSpan.FromMinutes(31));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", renovada)).StatusCode);
    }

    [Fact]
    public async Task CerrarSesion_InvalidaLaCookieAnteriorYNoPermiteCambiarDeIdentidadSinCerrar()
    {
        var entorno = new Entorno();
        using var factory = TimeblockApiFactory.ConSesionReal();
        using var app = CrearAplicacion(factory, entorno);
        using var cliente = CrearCliente(app);

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync("/api/sesion")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await cliente.PostAsJsonAsync("/api/sesion", new { usuario = "admin", contrasena = "incorrecta" })).StatusCode);

        HttpResponseMessage acceso = await cliente.PostAsJsonAsync(
            "/api/sesion", new { usuario = "admin", contrasena = "clave-admin" });
        Assert.Equal(HttpStatusCode.OK, acceso.StatusCode);
        string cuerpo = await acceso.Content.ReadAsStringAsync();
        Assert.DoesNotContain("hash", cuerpo, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("versionSeguridad", cuerpo, StringComparison.OrdinalIgnoreCase);
        string cabeceraCookie = acceso.Headers.GetValues("Set-Cookie")
            .Single(valor => valor.StartsWith("timeblock.sesion=", StringComparison.Ordinal));
        Assert.Contains("httponly", cabeceraCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cabeceraCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cabeceraCookie, StringComparison.OrdinalIgnoreCase);
        string cookie = LeerCookie(acceso);

        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", cookie)).StatusCode);
        using (var cambio = new HttpRequestMessage(HttpMethod.Post, "/api/sesion"))
        {
            cambio.Headers.Add("Cookie", cookie);
            cambio.Content = JsonContent.Create(new { usuario = "jefe", contrasena = "clave-jefe" });
            Assert.Equal(HttpStatusCode.Conflict, (await cliente.SendAsync(cambio)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent,
            (await EnviarAsync(cliente, HttpMethod.Delete, "/api/sesion", cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", cookie)).StatusCode);

        // Una cookie cerrada tampoco impide iniciar una sesión nueva.
        using var reintento = new HttpRequestMessage(HttpMethod.Post, "/api/sesion");
        reintento.Headers.Add("Cookie", cookie);
        reintento.Content = JsonContent.Create(new { usuario = "jefe", contrasena = "clave-jefe" });
        HttpResponseMessage nuevoAcceso = await cliente.SendAsync(reintento);
        Assert.Equal(HttpStatusCode.OK, nuevoAcceso.StatusCode);
        Assert.NotEqual(cookie, LeerCookie(nuevoAcceso));
    }

    [Fact]
    public async Task Cuentas_ExigenAdministradorYLosCambiosInvalidanSesionesEnLaSiguientePeticion()
    {
        var entorno = new Entorno();
        using var factory = TimeblockApiFactory.ConSesionReal();
        using var app = CrearAplicacion(factory, entorno);
        using var cliente = CrearCliente(app);

        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync($"/api/cuentas/{entorno.Jefe.Id}")).StatusCode);
        string admin = await IniciarAsync(cliente, "admin", "clave-admin");
        string jefe = await IniciarAsync(cliente, "jefe", "clave-jefe");
        string jefeSinUso = await IniciarAsync(cliente, "jefe", "clave-jefe");
        Assert.Equal(HttpStatusCode.Forbidden,
            (await EnviarAsync(cliente, HttpMethod.Get, $"/api/cuentas/{entorno.Jefe.Id}", jefe)).StatusCode);

        HttpResponseMessage creada = await EnviarJsonAsync(cliente, HttpMethod.Post, "/api/cuentas", admin,
            new { personaId = entorno.PersonaSinCuenta.Id, usuario = "nueva", contrasena = "clave-nueva" });
        Assert.Equal(HttpStatusCode.Created, creada.StatusCode);
        Assert.NotNull(creada.Headers.Location);
        string creadaJson = await creada.Content.ReadAsStringAsync();
        Assert.DoesNotContain("clave-nueva", creadaJson);
        Assert.DoesNotContain("hash", creadaJson, StringComparison.OrdinalIgnoreCase);
        HttpResponseMessage consultaCreada = await EnviarAsync(cliente, HttpMethod.Get, creada.Headers.Location!.ToString(), admin);
        Assert.Equal(HttpStatusCode.OK, consultaCreada.StatusCode);
        Assert.DoesNotContain("hash", await consultaCreada.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        Assert.Equal(HttpStatusCode.NoContent,
            (await EnviarJsonAsync(cliente, HttpMethod.Put, $"/api/cuentas/{entorno.Jefe.Id}/estado", admin, new { activa = false })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefe)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await EnviarJsonAsync(cliente, HttpMethod.Put, $"/api/cuentas/{entorno.Jefe.Id}/estado", admin, new { activa = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefe)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefeSinUso)).StatusCode);

        jefe = await IniciarAsync(cliente, "jefe", "clave-jefe");
        string otraSesion = await IniciarAsync(cliente, "jefe", "clave-jefe");
        Assert.Equal(HttpStatusCode.NoContent,
            (await EnviarJsonAsync(cliente, HttpMethod.Put, $"/api/cuentas/{entorno.Jefe.Id}/contrasena", admin, new { nueva = "restablecida" })).StatusCode);
        using (var cookieDesactualizada = new HttpRequestMessage(HttpMethod.Post, "/api/sesion"))
        {
            cookieDesactualizada.Headers.Add("Cookie", jefe);
            cookieDesactualizada.Content = JsonContent.Create(new { usuario = "jefe", contrasena = "restablecida" });
            Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.SendAsync(cookieDesactualizada)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefe)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", otraSesion)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await cliente.PostAsJsonAsync("/api/sesion", new { usuario = "jefe", contrasena = "clave-jefe" })).StatusCode);

        jefe = await IniciarAsync(cliente, "jefe", "restablecida");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await EnviarJsonAsync(cliente, HttpMethod.Put, "/api/sesion/contrasena", jefe, new { actual = "incorrecta", nueva = "propia" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefe)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await EnviarJsonAsync(cliente, HttpMethod.Put, "/api/sesion/contrasena", jefe, new { actual = "restablecida", nueva = "propia" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefe)).StatusCode);
        Assert.NotEmpty(await IniciarAsync(cliente, "jefe", "propia"));
    }

    private static WebApplicationFactory<Program> CrearAplicacion(TimeblockApiFactory factory, Entorno entorno) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ICuentaRepository>();
            services.RemoveAll<IPersonaRepository>();
            services.RemoveAll<IPanelCuentasRepository>();
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<ICuentaRepository>(entorno.Cuentas);
            services.AddSingleton<IPersonaRepository>(entorno.Personas);
            services.AddSingleton<IPanelCuentasRepository>(new FakePanel(entorno.Personas, entorno.Cuentas));
            services.AddSingleton<TimeProvider>(entorno.Reloj);
            services.PostConfigure<CookieAuthenticationOptions>(
                CookieAuthenticationDefaults.AuthenticationScheme, options => options.TimeProvider = entorno.Reloj);
        }));

    private static HttpClient CrearCliente(WebApplicationFactory<Program> app) =>
        app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = false
        });

    private static async Task<string> IniciarAsync(HttpClient cliente, string usuario, string clave)
    {
        HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/sesion", new { usuario, contrasena = clave });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return LeerCookie(respuesta);
    }

    private static string LeerCookie(HttpResponseMessage respuesta) =>
        respuesta.Headers.GetValues("Set-Cookie").Single(valor => valor.StartsWith("timeblock.sesion=", StringComparison.Ordinal))
            .Split(';')[0];

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, HttpMethod metodo, string ruta, string cookie)
    {
        using var request = new HttpRequestMessage(metodo, ruta);
        request.Headers.Add("Cookie", cookie);
        return await cliente.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> EnviarJsonAsync(HttpClient cliente, HttpMethod metodo, string ruta, string cookie, object cuerpo)
    {
        using var request = new HttpRequestMessage(metodo, ruta);
        request.Headers.Add("Cookie", cookie);
        request.Content = JsonContent.Create(cuerpo);
        return await cliente.SendAsync(request);
    }

    private sealed class Entorno
    {
        public FakeCuentas Cuentas { get; } = new();
        public FakePersonas Personas { get; } = new();
        public RelojControlado Reloj { get; } = new();
        public Cuenta Jefe { get; }
        public Persona PersonaSinCuenta { get; }

        public Entorno()
        {
            var hasher = new Contrasenas();
            Persona personaJefe = Persona.Crear("Jefe", new PerfilJefeDepartamento());
            PersonaSinCuenta = Persona.Crear("Otra", new PerfilJefeDepartamento());
            Personas.Guardadas.Add(personaJefe);
            Personas.Guardadas.Add(PersonaSinCuenta);
            Cuentas.Guardadas.Add(Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", hasher.GenerarHash("clave-admin")));
            Jefe = Cuenta.CrearParaPersona(Guid.NewGuid(), "jefe", hasher.GenerarHash("clave-jefe"), personaJefe.Id);
            Cuentas.Guardadas.Add(Jefe);
        }
    }

    private sealed class RelojControlado : TimeProvider
    {
        private DateTimeOffset ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => ahora;
        public void Avanzar(TimeSpan tiempo) => ahora = ahora.Add(tiempo);
    }

    private sealed class FakeCuentas : ICuentaRepository
    {
        public List<Cuenta> Guardadas { get; } = [];
        public Task<Cuenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct) => Task.FromResult(Guardadas.SingleOrDefault(c => c.Id == id));
        public Task<Cuenta?> ObtenerPorUsuarioAsync(string usuario, CancellationToken ct) => Task.FromResult(Guardadas.SingleOrDefault(c => c.Usuario == usuario));
        public Task<Cuenta?> ObtenerPorPersonaAsync(Guid personaId, CancellationToken ct) => Task.FromResult(Guardadas.SingleOrDefault(c => c.PersonaId == personaId));
        public Task<Cuenta?> ObtenerAdministradoraAsync(CancellationToken ct) => Task.FromResult(Guardadas.SingleOrDefault(c => c.EsAdministradora));
        public Task AgregarAsync(Cuenta cuenta, CancellationToken ct) { Guardadas.Add(cuenta); return Task.CompletedTask; }
        public Task GuardarCambiosAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePanel(FakePersonas personas, FakeCuentas cuentas) : IPanelCuentasRepository
    {
        public Task<PagedResult<CuentaResumen>> ListarAsync(Guid? personaId, int page, int pageSize, CancellationToken ct)
        {
            var query = cuentas.Guardadas.Where(c => personaId is null || c.PersonaId == personaId).OrderBy(c => c.Usuario).ToList();
            var items = query.Skip((page - 1) * pageSize).Take(pageSize)
                .Select(c => new CuentaResumen(c.Id, c.Usuario, c.PersonaId, c.Activa, c.EsAdministradora)).ToList();
            return Task.FromResult(new PagedResult<CuentaResumen>(items, page, pageSize, query.Count));
        }

        public Task AgregarPersonaYCuentaAsync(Persona persona, Cuenta cuenta, CancellationToken ct)
        {
            personas.Guardadas.Add(persona);
            cuentas.Guardadas.Add(cuenta);
            return Task.CompletedTask;
        }
    }

    private sealed class FakePersonas : IPersonaRepository
    {
        public List<Persona> Guardadas { get; } = [];
        public Task<Persona?> ObtenerAsync(Guid id, CancellationToken ct) => Task.FromResult(Guardadas.SingleOrDefault(p => p.Id == id));
        public Task<bool> ExisteCoordinadorAsync(Guid id, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> ExisteProgramaAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task AgregarAsync(Persona persona, CancellationToken ct) => throw new NotSupportedException();
        public Task<PagedResult<Persona>> ListarAsync(PersonaFilter filter, CancellationToken ct) => throw new NotSupportedException();
        public Task GuardarCambiosAsync(Persona persona, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> EliminarAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<AutorizacionCoordinador>> ListarAutorizacionesAsync(Guid id, AutorizacionFilter filter, CancellationToken ct) => throw new NotSupportedException();
        public Task AgregarAutorizacionAsync(AutorizacionCoordinador autorizacion, CancellationToken ct) => throw new NotSupportedException();
        public Task<AutorizacionCoordinador> CambiarAutorizacionPorDiaAsync(Guid id, Guid programa, DateOnly inicio, DateOnly hoy, DateOnly? fin, bool generar, bool validar, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> EliminarAutorizacionAsync(Guid id, Guid programa, DateOnly inicio, DateOnly hoy, CancellationToken ct) => throw new NotSupportedException();
    }
}
