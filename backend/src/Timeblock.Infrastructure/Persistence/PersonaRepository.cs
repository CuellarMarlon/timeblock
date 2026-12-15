using Microsoft.EntityFrameworkCore;
using Npgsql;
using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Cuentas;
using Timeblock.Application.Personas;
using Timeblock.Domain.Cuentas;
using Timeblock.Domain.Personas;

namespace Timeblock.Infrastructure.Persistence;

public sealed class PersonaRepository(TimeblockDbContext db) : IPersonaRepository, IPanelCuentasRepository
{
    public async Task<PagedResult<CuentaResumen>> ListarAsync(Guid? personaId, int page, int pageSize, CancellationToken ct)
    {
        IQueryable<Cuenta> query = db.Cuentas.AsNoTracking();
        if (personaId.HasValue) query = query.Where(c => c.PersonaId == personaId.Value);
        int total = await query.CountAsync(ct);
        var items = await query.OrderBy(c => c.Usuario).ThenBy(c => c.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(c => new CuentaResumen(c.Id, c.Usuario, c.PersonaId, c.Activa, c.PersonaId == null))
            .ToListAsync(ct);
        return new PagedResult<CuentaResumen>(items, page, pageSize, total);
    }

    public async Task AgregarPersonaYCuentaAsync(Persona persona, Cuenta cuenta, CancellationToken ct)
    {
        PersonaPersistenceRows rows = PersonaPersistenceMapper.ToRows(persona);
        db.Personas.Add(rows.Persona);
        AddProfile(rows);
        db.Cuentas.Add(cuenta);
        // EF Core envuelve el SaveChanges en una transacción y ordena las claves foráneas.
        await SaveWithConflictTranslationAsync(ct);
    }

    public Task<bool> ExisteCoordinadorAsync(Guid id, CancellationToken ct) =>
        db.Coordinadores.AnyAsync(x => x.IdCoordinador == id, ct);

    public Task<bool> ExisteProgramaAsync(Guid id, CancellationToken ct) =>
        db.Programas.AnyAsync(x => x.Id == id, ct);

    public async Task AgregarAsync(Persona persona, CancellationToken ct)
    {
        PersonaPersistenceRows rows = PersonaPersistenceMapper.ToRows(persona);
        db.Personas.Add(rows.Persona);
        AddProfile(rows);
        await SaveWithConflictTranslationAsync(ct);
    }

    public async Task<Persona?> ObtenerAsync(Guid id, CancellationToken ct)
    {
        PersonaRecord? row = await db.Personas.AsNoTracking().SingleOrDefaultAsync(x => x.IdPersona == id, ct);
        return row is null ? null : await ToDomainAsync(row, ct);
    }

    public async Task<PagedResult<Persona>> ListarAsync(PersonaFilter filter, CancellationToken ct)
    {
        IQueryable<PersonaRecord> query = db.Personas.AsNoTracking();
        if (filter.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = filter.VigenteEn ?? throw new InvalidOperationException("La fecha de autorización es obligatoria.");
            query = query.Where(p => p.IdPersona == coordinador ||
                db.Matriculas.Any(m => m.EstudianteId == p.IdPersona &&
                    db.Autorizaciones.Any(a => a.CoordinadorId == coordinador && a.ProgramaId == m.ProgramaId &&
                        a.FechaInicio <= fecha && (a.FechaFin == null || a.FechaFin >= fecha))) ||
                (db.Coordinadores.Any(c => c.IdCoordinador == p.IdPersona) && db.Autorizaciones.Any(otra => otra.CoordinadorId == p.IdPersona &&
                    otra.FechaInicio <= fecha && (otra.FechaFin == null || otra.FechaFin >= fecha) &&
                    db.Autorizaciones.Any(propia => propia.CoordinadorId == coordinador && propia.ProgramaId == otra.ProgramaId &&
                        propia.FechaInicio <= fecha && (propia.FechaFin == null || propia.FechaFin >= fecha)))));
        }
        if (!string.IsNullOrWhiteSpace(filter.Nombre))
        {
            string name = filter.Nombre.Trim();
            query = query.Where(x => EF.Functions.ILike(x.NombrePersona, $"%{EscapeLike(name)}%"));
        }
        if (filter.TipoPerfil is { } type)
        {
            query = type switch
            {
                TipoPerfil.Estudiante => query.Where(p => db.Estudiantes.Any(x => x.IdEstudiante == p.IdPersona)),
                TipoPerfil.Coordinador => query.Where(p => db.Coordinadores.Any(x => x.IdCoordinador == p.IdPersona)),
                TipoPerfil.JefeDepartamento => query.Where(p => db.JefesDepartamento.Any(x => x.IdJefeDepartamento == p.IdPersona)),
                _ => query.Where(_ => false)
            };
        }

        int total = await query.CountAsync(ct);
        List<PersonaRecord> pageRows = await query
            .OrderBy(x => x.NombrePersona).ThenBy(x => x.IdPersona)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToListAsync(ct);
        List<Persona> people = await ToDomainsAsync(pageRows, ct);
        return new PagedResult<Persona>(people, filter.Page, filter.PageSize, total);
    }

    public async Task GuardarCambiosAsync(Persona persona, CancellationToken ct)
    {
        PersonaRecord? row = await db.Personas.SingleOrDefaultAsync(x => x.IdPersona == persona.Id, ct);
        if (row is null) throw new ResourceNotFoundException($"No existe la persona '{persona.Id}'.");
        row.NombrePersona = persona.Nombre;
        row.Activo = persona.Activo;

        switch (persona.Perfil)
        {
            case Timeblock.Domain.Personas.PerfilEstudiante perfil:
                var student = await db.Estudiantes.SingleOrDefaultAsync(x => x.IdEstudiante == persona.Id, ct);
                if (student is null) throw new ResourceConflictException("La persona no tiene un perfil de estudiante persistido.");
                student.Edad = perfil.Edad; student.Grupo = perfil.Grupo; student.CoordinadorAsignadoId = perfil.CoordinadorId;
                break;
            case Timeblock.Domain.Personas.PerfilCoordinador perfil:
                var coordinator = await db.Coordinadores.SingleOrDefaultAsync(x => x.IdCoordinador == persona.Id, ct);
                if (coordinator is null) throw new ResourceConflictException("La persona no tiene un perfil de coordinador persistido.");
                coordinator.Especialidad = perfil.Especialidad;
                break;
            case Timeblock.Domain.Personas.PerfilJefeDepartamento:
                if (!await db.JefesDepartamento.AnyAsync(x => x.IdJefeDepartamento == persona.Id, ct))
                    throw new ResourceConflictException("La persona no tiene un perfil de jefe de departamento persistido.");
                break;
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> EliminarAsync(Guid id, CancellationToken ct)
    {
        var actual = db.Database.CurrentTransaction;
        await using var propia = actual is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var transaccion = actual ?? propia!;
        const string savepoint = "eliminar_persona";
        if (actual is not null) await transaccion.CreateSavepointAsync(savepoint, ct);
        try
        {
            // El bloqueo evita nuevas referencias a la persona mientras se elimina el perfil.
            var filas = await db.Personas.FromSqlInterpolated($"SELECT * FROM \"PERSONA\" WHERE \"idPersona\" = {id} FOR UPDATE")
                .AsNoTracking().ToListAsync(ct);
            if (filas.Count == 0)
            {
                if (propia is not null) await propia.CommitAsync(ct);
                else await transaccion.ReleaseSavepointAsync(savepoint, ct);
                return false;
            }

            await db.Estudiantes.Where(x => x.IdEstudiante == id).ExecuteDeleteAsync(ct);
            await db.Coordinadores.Where(x => x.IdCoordinador == id).ExecuteDeleteAsync(ct);
            await db.JefesDepartamento.Where(x => x.IdJefeDepartamento == id).ExecuteDeleteAsync(ct);
            await db.Personas.Where(x => x.IdPersona == id).ExecuteDeleteAsync(ct);
            if (propia is not null) await propia.CommitAsync(ct);
            else await transaccion.ReleaseSavepointAsync(savepoint, ct);
            return true;
        }
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.ForeignKeyViolation or "23001")
        {
            if (propia is not null) await propia.RollbackAsync(ct);
            else await transaccion.RollbackToSavepointAsync(savepoint, ct);
            throw new ResourceConflictException("No se puede eliminar la persona porque tiene registros relacionados.", ex);
        }
        catch
        {
            if (propia is not null) await propia.RollbackAsync(CancellationToken.None);
            else await transaccion.RollbackToSavepointAsync(savepoint, CancellationToken.None);
            throw;
        }
    }

    public async Task<IReadOnlyList<AutorizacionCoordinador>> ListarAutorizacionesAsync(
        Guid coordinatorId, AutorizacionFilter filter, CancellationToken ct)
    {
        IQueryable<AutorizacionCoordinador> query = db.Autorizaciones.AsNoTracking()
            .Where(x => x.CoordinadorId == coordinatorId);
        if (filter.ProgramaId is { } programId) query = query.Where(x => x.ProgramaId == programId);
        if (filter.VigenteEn is { } date)
            query = query.Where(x => x.FechaInicio <= date && (x.FechaFin == null || x.FechaFin >= date));
        return await query.OrderBy(x => x.ProgramaId).ThenBy(x => x.FechaInicio).ToListAsync(ct);
    }

    public async Task AgregarAutorizacionAsync(AutorizacionCoordinador authorization, CancellationToken ct)
    {
        bool duplicate = await db.Autorizaciones.AnyAsync(x =>
            x.CoordinadorId == authorization.CoordinadorId &&
            x.ProgramaId == authorization.ProgramaId &&
            x.FechaInicio == authorization.FechaInicio, ct);
        if (duplicate)
            throw new ResourceConflictException("Ya existe una autorización con esa clave.");

        db.Autorizaciones.Add(authorization);
        try
        {
            await SaveWithConflictTranslationAsync(ct);
        }
        catch
        {
            // La entidad rechazada no debe volver a insertarse en el mismo contexto.
            db.Entry(authorization).State = EntityState.Detached;
            throw;
        }
    }

    public async Task<AutorizacionCoordinador> CambiarAutorizacionPorDiaAsync(
        Guid coordinadorId, Guid programaId, DateOnly fechaInicio, DateOnly hoy, DateOnly? fechaFin,
        bool puedeGenerar, bool puedeValidar, CancellationToken ct)
    {
        // Evitar que una entidad previamente consultada aporte datos antiguos al plan.
        foreach (var entry in db.ChangeTracker.Entries<AutorizacionCoordinador>()
            .Where(e => e.Entity.CoordinadorId == coordinadorId && e.Entity.ProgramaId == programaId))
        {
            if (entry.State != EntityState.Unchanged)
                throw new ResourceConflictException("Hay cambios pendientes en la autorización.");
            entry.State = EntityState.Detached;
        }

        var existente = db.Database.CurrentTransaction;
        await using var propia = existente is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var transaccion = existente ?? propia!;
        const string savepoint = "cambiar_autorizacion_por_dia";
        if (existente is not null) await transaccion.CreateSavepointAsync(savepoint, ct);

        try
        {
            // Bloquear todos los períodos del par serializa cambios concurrentes.
            List<AutorizacionCoordinador> periodos = await db.Autorizaciones
                .FromSqlInterpolated($"""
                    SELECT * FROM "COORDINADOR_EN_PROGRAMA"
                    WHERE "idCoordinador" = {coordinadorId} AND "idPrograma" = {programaId}
                    ORDER BY "fechaInicio" FOR UPDATE
                    """)
                .ToListAsync(ct);

            AutorizacionCoordinador actual = periodos.SingleOrDefault(a => a.FechaInicio == fechaInicio)
                ?? throw new ResourceNotFoundException("No existe la autorización indicada.");
            PlanCambioAutorizacion plan = PlanCambioAutorizacion.Calcular(
                actual, hoy, fechaFin, puedeGenerar, puedeValidar);

            if (plan.NuevaAutorizacion is { } programada &&
                periodos.Any(a => a.FechaInicio == programada.FechaInicio))
                throw new ResourceConflictException(
                    "Ya existe una autorización desde mañana; edita ese período para cambiar sus permisos.");

            actual.Actualizar(plan.FechaFinOriginal, plan.PuedeGenerarOriginal, plan.PuedeValidarOriginal);
            await db.SaveChangesAsync(ct);

            AutorizacionCoordinador resultado = actual;
            if (plan.NuevaAutorizacion is { } nueva)
            {
                db.Autorizaciones.Add(nueva);
                await db.SaveChangesAsync(ct);
                resultado = nueva;
            }

            if (propia is not null) await propia.CommitAsync(ct);
            else await transaccion.ReleaseSavepointAsync(savepoint, ct);
            return resultado;
        }
        catch (Exception ex)
        {
            if (propia is not null) await propia.RollbackAsync(CancellationToken.None);
            else await transaccion.RollbackToSavepointAsync(savepoint, CancellationToken.None);

            // La transacción pudo deshacer un primer SaveChanges ya aceptado por EF.
            foreach (var entry in db.ChangeTracker.Entries<AutorizacionCoordinador>()
                .Where(e => e.Entity.CoordinadorId == coordinadorId && e.Entity.ProgramaId == programaId))
                entry.State = EntityState.Detached;

            if (ex is DbUpdateException { InnerException: PostgresException error } &&
                ((error.SqlState == PostgresErrorCodes.ExclusionViolation && error.ConstraintName == "EX_AUTORIZACION_SinSolapes") ||
                 (error.SqlState == PostgresErrorCodes.UniqueViolation && error.ConstraintName == "PK_COORDINADOR_EN_PROGRAMA")))
                throw new ResourceConflictException("Ya existe una autorización que se cruza con el período solicitado.", ex);
            if (ex is DbUpdateException { InnerException: PostgresException restriccion } &&
                restriccion.SqlState == PostgresErrorCodes.CheckViolation &&
                restriccion.MessageText.StartsWith("AUTORIZACION_HORARIO:", StringComparison.Ordinal))
                throw new ResourceConflictException("El cambio invalidaría horarios que utilizan esta autorización.", ex);
            if (ex is DbUpdateException { InnerException: PostgresException validacion } &&
                validacion.SqlState == PostgresErrorCodes.CheckViolation &&
                validacion.MessageText.StartsWith("VALIDACION_AUTORIZACION:", StringComparison.Ordinal))
                throw new ResourceConflictException("El cambio invalidaría una validación histórica.", ex);
            throw;
        }
    }

    public async Task<bool> EliminarAutorizacionAsync(Guid coordinadorId, Guid programaId, DateOnly fechaInicio, DateOnly hoy, CancellationToken ct)
    {
        try
        {
            int eliminadas = await db.Autorizaciones.Where(x => x.CoordinadorId == coordinadorId &&
                x.ProgramaId == programaId && x.FechaInicio == fechaInicio &&
                (x.FechaInicio > hoy || (x.FechaFin != null && x.FechaFin < hoy))).ExecuteDeleteAsync(ct);
            if (eliminadas > 0) return true;

            if (await db.Autorizaciones.AnyAsync(x => x.CoordinadorId == coordinadorId &&
                x.ProgramaId == programaId && x.FechaInicio == fechaInicio, ct))
                throw new ResourceConflictException("Una autorización vigente no se elimina; ciérrala con fecha de hoy.");
            return false;
        }
        catch (PostgresException ex) when (
            (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation || ex.SqlState == "23001") &&
            ex.ConstraintName == "FK_HORARIO_COORDINADOR_EN_PROGRAMA_idCoordinadorGen_idPrograma~")
        {
            throw new ResourceConflictException("No se puede eliminar la autorización porque un horario la utiliza.", ex);
        }
        catch (PostgresException ex) when (
            (ex.SqlState == PostgresErrorCodes.ForeignKeyViolation || ex.SqlState == "23001") &&
            ex.ConstraintName == "FK_VALIDACION_COORDINADOR_EN_PROGRAMA_idCoordinadorVal_idProgr~")
        {
            throw new ResourceConflictException("No se puede eliminar la autorización porque una validación la utiliza.", ex);
        }
    }

    private async Task<Persona> ToDomainAsync(PersonaRecord row, CancellationToken ct)
    {
        var rows = new PersonaPersistenceRows(
            row,
            await db.Estudiantes.AsNoTracking().SingleOrDefaultAsync(x => x.IdEstudiante == row.IdPersona, ct),
            await db.Coordinadores.AsNoTracking().SingleOrDefaultAsync(x => x.IdCoordinador == row.IdPersona, ct),
            await db.JefesDepartamento.AsNoTracking().SingleOrDefaultAsync(x => x.IdJefeDepartamento == row.IdPersona, ct));
        return PersonaPersistenceMapper.ToDomain(rows);
    }

    private async Task<List<Persona>> ToDomainsAsync(IReadOnlyCollection<PersonaRecord> records, CancellationToken ct)
    {
        if (records.Count == 0) return [];
        Guid[] ids = records.Select(x => x.IdPersona).ToArray();
        var students = await db.Estudiantes.AsNoTracking().Where(x => ids.Contains(x.IdEstudiante)).ToDictionaryAsync(x => x.IdEstudiante, ct);
        var coordinators = await db.Coordinadores.AsNoTracking().Where(x => ids.Contains(x.IdCoordinador)).ToDictionaryAsync(x => x.IdCoordinador, ct);
        var departmentHeads = await db.JefesDepartamento.AsNoTracking().Where(x => ids.Contains(x.IdJefeDepartamento)).ToDictionaryAsync(x => x.IdJefeDepartamento, ct);

        return records.Select(row => PersonaPersistenceMapper.ToDomain(new PersonaPersistenceRows(
            row,
            students.GetValueOrDefault(row.IdPersona),
            coordinators.GetValueOrDefault(row.IdPersona),
            departmentHeads.GetValueOrDefault(row.IdPersona)))).ToList();
    }

    private void AddProfile(PersonaPersistenceRows rows)
    {
        if (rows.Estudiante is not null) db.Estudiantes.Add(rows.Estudiante);
        if (rows.Coordinador is not null) db.Coordinadores.Add(rows.Coordinador);
        if (rows.JefeDepartamento is not null) db.JefesDepartamento.Add(rows.JefeDepartamento);
    }

    private async Task SaveWithConflictTranslationAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.ExclusionViolation,
            ConstraintName: "EX_AUTORIZACION_SinSolapes"
        })
        {
            throw new ResourceConflictException("Ya existe una autorización que se cruza con el período solicitado.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ResourceConflictException("El recurso ya existe o la clave indicada está duplicada.", ex);
        }
    }

    private static string EscapeLike(string value) => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
