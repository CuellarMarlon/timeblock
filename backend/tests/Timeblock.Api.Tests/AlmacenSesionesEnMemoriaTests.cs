using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Timeblock.Api.Authentication;

namespace Timeblock.Api.Tests;

public sealed class AlmacenSesionesEnMemoriaTests
{
    [Fact]
    public async Task SesionVencida_NoPuedeRecuperarse()
    {
        var reloj = new RelojControlado();
        var almacen = new AlmacenSesionesEnMemoria(reloj);
        string clave = await almacen.StoreAsync(Ticket(reloj.GetUtcNow().AddMinutes(30)));

        Assert.NotNull(await almacen.RetrieveAsync(clave));
        reloj.Avanzar(TimeSpan.FromMinutes(30));
        Assert.Null(await almacen.RetrieveAsync(clave));
    }

    [Fact]
    public async Task RenovarUnaSesionCerrada_NoLaVuelveACrear()
    {
        var reloj = new RelojControlado();
        var almacen = new AlmacenSesionesEnMemoria(reloj);
        AuthenticationTicket ticket = Ticket(reloj.GetUtcNow().AddMinutes(30));
        string clave = await almacen.StoreAsync(ticket);

        await almacen.RemoveAsync(clave);
        await almacen.RenewAsync(clave, ticket);

        Assert.Null(await almacen.RetrieveAsync(clave));
    }

    private static AuthenticationTicket Ticket(DateTimeOffset expira) =>
        new(new ClaimsPrincipal(new ClaimsIdentity()), new AuthenticationProperties { ExpiresUtc = expira }, "prueba");

    private sealed class RelojControlado : TimeProvider
    {
        private DateTimeOffset ahora = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => ahora;
        public void Avanzar(TimeSpan tiempo) => ahora = ahora.Add(tiempo);
    }
}
