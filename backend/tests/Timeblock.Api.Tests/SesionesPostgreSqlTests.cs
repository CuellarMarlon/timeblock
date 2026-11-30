using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Timeblock.Api.Tests.Support;
using Timeblock.Domain.Cuentas;
using Timeblock.Infrastructure.Persistence;
using Timeblock.Infrastructure.Seguridad;

namespace Timeblock.Api.Tests;

public sealed class SesionesPostgreSqlTests
{
    [PostgreSqlSesionFact]
    public async Task SesionReal_ConsultaLaCuentaEnCadaPeticionEInvalidaAlRestablecer()
    {
        string conexion = Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")!;
        string esquema = $"sesion_{Guid.NewGuid():N}";
        await using var conexionBase = new NpgsqlConnection(conexion);
        await conexionBase.OpenAsync();
        await using (var crear = new NpgsqlCommand($"CREATE SCHEMA \"{esquema}\"", conexionBase))
        {
            await crear.ExecuteNonQueryAsync();
        }

        try
        {
            var cadena = new NpgsqlConnectionStringBuilder(conexion) { SearchPath = esquema };
            var opciones = new DbContextOptionsBuilder<TimeblockDbContext>().UseNpgsql(cadena.ConnectionString).Options;
            Guid personaId = Guid.NewGuid();
            Guid cuentaId = Guid.NewGuid();
            var hasher = new Contrasenas();

            await using (var preparar = new TimeblockDbContext(opciones))
            {
                await preparar.Database.MigrateAsync();
                preparar.Personas.Add(new PersonaRecord { IdPersona = personaId, NombrePersona = "Jefa de prueba" });
                preparar.JefesDepartamento.Add(new JefeDepartamentoPerfilRecord { IdJefeDepartamento = personaId });
                preparar.Cuentas.Add(Cuenta.CrearAdministradora(Guid.NewGuid(), "admin", hasher.GenerarHash("clave-admin")));
                preparar.Cuentas.Add(Cuenta.CrearParaPersona(cuentaId, "jefa", hasher.GenerarHash("clave-jefa"), personaId));
                await preparar.SaveChangesAsync();
            }

            using var factory = TimeblockApiFactory.ConSesionReal();
            using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeblockDbContext>();
                services.AddScoped(_ => new TimeblockDbContext(opciones));
            }));
            using HttpClient cliente = app.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
                HandleCookies = false
            });

            string admin = await IniciarAsync(cliente, "admin", "clave-admin");
            string jefa = await IniciarAsync(cliente, "jefa", "clave-jefa");
            Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefa)).StatusCode);

            using (var restablecer = new HttpRequestMessage(HttpMethod.Put, $"/api/cuentas/{cuentaId}/contrasena"))
            {
                restablecer.Headers.Add("Cookie", admin);
                restablecer.Content = JsonContent.Create(new { nueva = "restablecida" });
                Assert.Equal(HttpStatusCode.NoContent, (await cliente.SendAsync(restablecer)).StatusCode);
            }

            Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", jefa)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await cliente.PostAsJsonAsync("/api/sesion", new { usuario = "jefa", contrasena = "clave-jefa" })).StatusCode);
            string nuevaSesion = await IniciarAsync(cliente, "jefa", "restablecida");
            Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", nuevaSesion)).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, (await EnviarAsync(cliente, HttpMethod.Delete, "/api/sesion", nuevaSesion)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await EnviarAsync(cliente, HttpMethod.Get, "/api/sesion", nuevaSesion)).StatusCode);
        }
        finally
        {
            await using var eliminar = new NpgsqlCommand($"DROP SCHEMA IF EXISTS \"{esquema}\" CASCADE", conexionBase);
            await eliminar.ExecuteNonQueryAsync();
        }
    }

    private static async Task<string> IniciarAsync(HttpClient cliente, string usuario, string contrasena)
    {
        HttpResponseMessage respuesta = await cliente.PostAsJsonAsync("/api/sesion", new { usuario, contrasena });
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return respuesta.Headers.GetValues("Set-Cookie").Single(valor => valor.StartsWith("timeblock.sesion=", StringComparison.Ordinal))
            .Split(';')[0];
    }

    private static async Task<HttpResponseMessage> EnviarAsync(HttpClient cliente, HttpMethod metodo, string ruta, string cookie)
    {
        using var solicitud = new HttpRequestMessage(metodo, ruta);
        solicitud.Headers.Add("Cookie", cookie);
        return await cliente.SendAsync(solicitud);
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class PostgreSqlSesionFactAttribute : FactAttribute
{
    public PostgreSqlSesionFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("TIMEBLOCK_TEST_CONNECTION")))
        {
            Skip = "Define TIMEBLOCK_TEST_CONNECTION para ejecutar pruebas PostgreSQL.";
        }
    }
}
