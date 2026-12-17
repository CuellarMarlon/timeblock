using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;
using Timeblock.Domain.Cuentas;

namespace Timeblock.Infrastructure.Persistence;

public sealed class CuentaRepository(TimeblockDbContext db) : ICuentaRepository
{
    public Task<Cuenta?> ObtenerPorIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Cuentas.SingleOrDefaultAsync(cuenta => cuenta.Id == id, cancellationToken);

    public Task<Cuenta?> ObtenerPorUsuarioAsync(string usuario, CancellationToken cancellationToken) =>
        db.Cuentas.SingleOrDefaultAsync(cuenta => cuenta.Usuario == usuario, cancellationToken);

    public Task<Cuenta?> ObtenerPorPersonaAsync(Guid personaId, CancellationToken cancellationToken) =>
        db.Cuentas.SingleOrDefaultAsync(cuenta => cuenta.PersonaId == personaId, cancellationToken);

    public Task<Cuenta?> ObtenerAdministradoraAsync(CancellationToken cancellationToken) =>
        db.Cuentas.SingleOrDefaultAsync(cuenta => cuenta.PersonaId == null, cancellationToken);

    public async Task AgregarAsync(Cuenta cuenta, CancellationToken cancellationToken)
    {
        db.Cuentas.Add(cuenta);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "UX_CUENTA_Usuario" or "UX_CUENTA_Persona"
        })
        {
            db.Entry(cuenta).State = EntityState.Detached;
            throw new ResourceConflictException("El usuario o la persona ya tienen una cuenta.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ForeignKeyViolation,
            ConstraintName: "FK_CUENTA_PERSONA_idPersona"
        })
        {
            db.Entry(cuenta).State = EntityState.Detached;
            throw new ResourceNotFoundException("La persona indicada no existe.");
        }
        catch (ResourceConflictException)
        {
            db.Entry(cuenta).State = EntityState.Detached;
            throw;
        }
    }

    public async Task GuardarCambiosAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ResourceConflictException("La cuenta cambió durante la operación. Vuelve a intentarlo.", ex);
        }
    }
}
