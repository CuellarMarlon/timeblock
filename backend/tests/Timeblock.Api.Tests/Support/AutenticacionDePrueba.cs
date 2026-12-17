using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Timeblock.Api.Authentication;

namespace Timeblock.Api.Tests.Support;

/// <summary>Identidad sintética solo para las pruebas de regresión de endpoints M4.</summary>
public sealed class AutenticacionDePrueba(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var identidad = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, "administrador"),
            new Claim(ClaimTypes.Role, "coordinador"),
            new Claim(ClaimTypes.Role, "jefeDepartamento")
        ], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
    }
}

public sealed class ActorDePrueba(Guid personaId) : IActorActual
{
    public Guid PersonaId => personaId;
    public DateOnly FechaUtc => new(2026, 10, 12);
    public Task<bool> AtiendeProgramaAsync(Guid programaId, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> AtiendeEstudianteAsync(Guid estudianteId, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> ComparteProgramaAsync(Guid coordinadorId, CancellationToken ct) => Task.FromResult(true);
}
