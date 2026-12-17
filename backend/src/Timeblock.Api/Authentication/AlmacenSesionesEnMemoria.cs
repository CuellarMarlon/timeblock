using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace Timeblock.Api.Authentication;

/// <summary>
/// Guarda los tickets en el proceso para poder retirar una sesión al cerrar.
/// Un reinicio descarta todas las sesiones.
/// </summary>
public sealed class AlmacenSesionesEnMemoria(TimeProvider reloj) : ITicketStore
{
    private readonly ConcurrentDictionary<string, AuthenticationTicket> sesiones = new();

    public Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        foreach ((string clave, AuthenticationTicket existente) in sesiones)
        {
            if (EstaVencida(existente))
            {
                sesiones.TryRemove(new KeyValuePair<string, AuthenticationTicket>(clave, existente));
            }
        }

        string claveNueva;
        do
        {
            claveNueva = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        }
        while (!sesiones.TryAdd(claveNueva, ticket));

        return Task.FromResult(claveNueva);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket)
    {
        // Una renovación concurrente no debe recrear una sesión ya cerrada.
        while (sesiones.TryGetValue(key, out AuthenticationTicket? anterior))
        {
            if (sesiones.TryUpdate(key, ticket, anterior)) break;
        }

        return Task.CompletedTask;
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!sesiones.TryGetValue(key, out AuthenticationTicket? ticket))
        {
            return Task.FromResult<AuthenticationTicket?>(null);
        }

        if (EstaVencida(ticket))
        {
            sesiones.TryRemove(new KeyValuePair<string, AuthenticationTicket>(key, ticket));
            return Task.FromResult<AuthenticationTicket?>(null);
        }

        return Task.FromResult<AuthenticationTicket?>(ticket);
    }

    public Task RemoveAsync(string key)
    {
        sesiones.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    private bool EstaVencida(AuthenticationTicket ticket) =>
        ticket.Properties.ExpiresUtc is not { } fin || fin <= reloj.GetUtcNow();
}
