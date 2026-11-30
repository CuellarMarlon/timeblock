using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Timeblock.Application;
using Timeblock.Api.Authentication;

namespace Timeblock.Api.Tests.Support;

/// <summary>
/// Levanta la API en memoria, en entorno Development, con los endpoints de
/// <see cref="PruebasController"/> y sin acceder a PostgreSQL.
/// </summary>
public sealed class TimeblockApiFactory : WebApplicationFactory<Program>
{
    private readonly bool autenticarPruebas;

    public TimeblockApiFactory() : this(true) { }

    private TimeblockApiFactory(bool autenticarPruebas) => this.autenticarPruebas = autenticarPruebas;

    public static TimeblockApiFactory ConSesionReal() => new(false);

    static TimeblockApiFactory()
    {
        // Program exige la cadena de conexión al arrancar. El DbContext no se
        // conecta mientras ninguna prueba lo use.
        if (string.IsNullOrWhiteSpace(
                Environment.GetEnvironmentVariable("ConnectionStrings__Timeblock")))
        {
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__Timeblock",
                "Host=localhost;Database=timeblock_api_tests;Username=test;Password=test");
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureTestServices(services =>
        {
            if (autenticarPruebas)
            {
                services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "pruebas";
                    options.DefaultChallengeScheme = "pruebas";
                    options.DefaultForbidScheme = "pruebas";
                }).AddScheme<AuthenticationSchemeOptions, AutenticacionDePrueba>("pruebas", _ => { });
                services.AddScoped<IActorActual>(_ => new ActorDePrueba(Guid.NewGuid()));
            }
            services.AddControllers()
                .AddApplicationPart(typeof(TimeblockApiFactory).Assembly);
            services.AddCasosDeUso(typeof(TimeblockApiFactory).Assembly);
        });
    }
}
