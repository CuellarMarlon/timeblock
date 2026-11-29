using Microsoft.EntityFrameworkCore;
using Timeblock.Application.Cuentas;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Infrastructure.Persistence;

public sealed class CuentaRepository(TimeblockDbContext db) : ICuentaRepository
{
    public Task<Cuenta?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Cuentas.SingleOrDefaultAsync(cuenta => cuenta.Id == id, cancellationToken);

    public Task<Cuenta?> ObtenerPorUsuarioAsync(string usuario, CancellationToken cancellationToken) =>
        db.Cuentas.SingleOrDefaultAsync(cuenta => cuenta.Usuario == usuario, cancellationToken);

    public async Task AgregarAsync(Cuenta cuenta, CancellationToken cancellationToken)
    {
        db.Cuentas.Add(cuenta);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task GuardarCambiosAsync(CancellationToken cancellationToken) =>
        await db.SaveChangesAsync(cancellationToken);
}
