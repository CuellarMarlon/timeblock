using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Timeblock.Api.Tests.Support;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Disponibilidad;

namespace Timeblock.Api.Tests;

public sealed class DisponibilidadEndpointsTests
{
    [Theory]
    [InlineData("administrador")]
    [InlineData("estudiante")]
    [InlineData("coordinador")]
    [InlineData("jefeDepartamento")]
    public async Task Consulta_AdmiteRolesYNoDevuelveDatosPersonales(string rol)
    {
        using var factory = CrearFactory();
        using var cliente = factory.CreateClient();
        cliente.DefaultRequestHeaders.Add("X-Rol-Prueba", rol);
        using var respuesta = await cliente.GetAsync("/api/disponibilidad/aulas?fecha=2026-09-14&horaInicio=08:00&horaFin=09:30");
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        string contenido = await respuesta.Content.ReadAsStringAsync();
        Assert.Contains("programaNombre", contenido);
        Assert.DoesNotContain("persona", contenido, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("coordinador", contenido, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("estudiante", contenido, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("asistencia", contenido, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await cliente.GetAsync("/api/disponibilidad/horarios?fecha=2026-09-14&horaInicio=08:00&horaFin=09:30")).StatusCode);
    }

    [Fact]
    public async Task Consulta_ExigeSesionYValidaFranjaYFiltros()
    {
        using var factory = CrearFactory();
        using var cliente = factory.CreateClient();
        const string baseUrl = "/api/disponibilidad/aulas?fecha=2026-09-14&horaInicio=08:00&horaFin=09:30";
        Assert.Equal(HttpStatusCode.Unauthorized, (await cliente.GetAsync(baseUrl)).StatusCode);
        cliente.DefaultRequestHeaders.Add("X-Rol-Prueba", "estudiante");
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.GetAsync("/api/disponibilidad/aulas?fecha=2026-09-14")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.GetAsync("/api/disponibilidad/aulas?fecha=2026-09-14&horaInicio=10:00&horaFin=09:00")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.GetAsync(baseUrl + "&estado=otro")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.GetAsync(baseUrl + "&pageSize=101")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await cliente.GetAsync("/api/disponibilidad/horarios?fecha=no-es-fecha&horaInicio=08:00&horaFin=09:00")).StatusCode);
    }

    private static Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> CrearFactory() =>
        new TimeblockApiFactory().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IDisponibilidadRepository>();
            services.AddSingleton<IDisponibilidadRepository, FakeDisponibilidad>();
            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "rol-disponibilidad";
                options.DefaultChallengeScheme = "rol-disponibilidad";
                options.DefaultForbidScheme = "rol-disponibilidad";
            }).AddScheme<AuthenticationSchemeOptions, RolPrueba>("rol-disponibilidad", _ => { });
        }));

    private sealed class FakeDisponibilidad : IDisponibilidadRepository
    {
        public Task<PagedResult<AulaDisponible>> AulasAsync(ConsultaDisponibilidad q, CancellationToken ct)
        {
            var ocupacion = new OcupacionAula(Guid.NewGuid(), Guid.NewGuid(), "Programa", "período", q.Fecha, q.HoraInicio, q.HoraFin);
            return Task.FromResult(new PagedResult<AulaDisponible>([new AulaDisponible(Guid.NewGuid(), "A", 20, true, [ocupacion])], q.Pagina.Page, q.Pagina.PageSize, 1));
        }

        public Task<PagedResult<HorarioDisponible>> HorariosAsync(ConsultaDisponibilidad q, CancellationToken ct) =>
            Task.FromResult(new PagedResult<HorarioDisponible>([], q.Pagina.Page, q.Pagina.PageSize, 0));
    }

    private sealed class RolPrueba(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            string? rol = Request.Headers["X-Rol-Prueba"].FirstOrDefault();
            if (rol is null) return Task.FromResult(AuthenticateResult.NoResult());
            var identidad = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, rol)], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
        }
    }
}
