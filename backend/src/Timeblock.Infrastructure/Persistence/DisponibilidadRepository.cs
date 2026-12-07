using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Disponibilidad;

namespace Timeblock.Infrastructure.Persistence;

public sealed class DisponibilidadRepository(TimeblockDbContext db, IMemoryCache cache) : IDisponibilidadRepository
{
    public Task<PagedResult<AulaDisponible>> AulasAsync(ConsultaDisponibilidad consulta, CancellationToken ct) =>
        ConsultarConCacheAsync("aulas", consulta, () => ConsultarAulasAsync(consulta, ct), ct);

    public Task<PagedResult<HorarioDisponible>> HorariosAsync(ConsultaDisponibilidad consulta, CancellationToken ct) =>
        ConsultarConCacheAsync("horarios", consulta, () => ConsultarHorariosAsync(consulta, ct), ct);

    // Los datos y la versión se leen en la misma instantánea. Los triggers
    // incrementan la versión dentro de la transacción que modifica los datos.
    private async Task<T> ConsultarConCacheAsync<T>(string tipo, ConsultaDisponibilidad q, Func<Task<T>> consultar, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null) return await consultar();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        long version = await db.Database.SqlQueryRaw<long>("SELECT version AS \"Value\" FROM \"DISPONIBILIDAD_VERSION\" WHERE id = 1").SingleAsync(ct);
        var key = (tipo, version, q.Fecha, q.HoraInicio, q.HoraFin, q.Edificio, q.Estado, q.ProgramaId, q.Pagina.Page, q.Pagina.PageSize);
        if (cache.TryGetValue(key, out T? cached) && cached is not null)
        {
            await tx.CommitAsync(ct);
            return cached;
        }
        T resultado = await consultar();
        await tx.CommitAsync(ct);
        cache.Set(key, resultado, TimeSpan.FromMinutes(2));
        return resultado;
    }

    private async Task<PagedResult<AulaDisponible>> ConsultarAulasAsync(ConsultaDisponibilidad q, CancellationToken ct)
    {
        var clases = db.BloquesEnHorario.AsNoTracking().Where(b => b.Fecha == q.Fecha && b.AulaId != null &&
            b.HoraInicio < q.HoraFin && b.HoraFin > q.HoraInicio);
        IQueryable<AulaRecord> aulas = db.Aulas.AsNoTracking();
        if (q.Edificio is not null)
        {
            string patron = $"%{EscaparLike(q.Edificio)}%";
            aulas = aulas.Where(a => EF.Functions.ILike(a.Edificio, patron, "\\"));
        }
        if (q.Estado == "ocupada") aulas = aulas.Where(a => clases.Any(c => c.AulaId == a.IdAula));
        if (q.Estado == "libre") aulas = aulas.Where(a => !clases.Any(c => c.AulaId == a.IdAula));
        int total = await aulas.CountAsync(ct);
        var pagina = await aulas.OrderBy(a => a.Edificio).ThenBy(a => a.Capacidad).ThenBy(a => a.IdAula)
            .Skip(q.Pagina.Skip).Take(q.Pagina.PageSize).ToListAsync(ct);
        Guid[] ids = pagina.Select(a => a.IdAula).ToArray();
        var filas = await (from c in clases
                           join h in db.Horarios.AsNoTracking() on c.HorarioId equals h.Id
                           join p in db.Programas.AsNoTracking() on h.ProgramaId equals p.Id
                           where ids.Contains(c.AulaId!.Value)
                           orderby c.Fecha, c.HoraInicio, c.HorarioId
                           select new { AulaId = c.AulaId!.Value, h.Id, h.ProgramaId, ProgramaNombre = p.Nombre,
                               Periodo = h.PeriodoAcademico, c.Fecha, HoraInicio = c.HoraInicio!.Value, HoraFin = c.HoraFin!.Value })
            .ToListAsync(ct);
        var items = pagina.Select(a =>
        {
            var ocupaciones = filas.Where(f => f.AulaId == a.IdAula).Select(f => new OcupacionAula(
                f.Id, f.ProgramaId, f.ProgramaNombre, f.Periodo, f.Fecha, f.HoraInicio, f.HoraFin)).ToList();
            return new AulaDisponible(a.IdAula, a.Edificio, a.Capacidad, ocupaciones.Count > 0, ocupaciones);
        }).ToList();
        return new PagedResult<AulaDisponible>(items, q.Pagina.Page, q.Pagina.PageSize, total);
    }

    private async Task<PagedResult<HorarioDisponible>> ConsultarHorariosAsync(ConsultaDisponibilidad q, CancellationToken ct)
    {
        var clases = db.BloquesEnHorario.AsNoTracking().Where(b => b.Fecha == q.Fecha && b.AulaId != null &&
            b.HoraInicio < q.HoraFin && b.HoraFin > q.HoraInicio);
        var horarios = db.Horarios.AsNoTracking().Where(h => clases.Any(c => c.HorarioId == h.Id));
        if (q.ProgramaId.HasValue) horarios = horarios.Where(h => h.ProgramaId == q.ProgramaId.Value);
        int total = await horarios.CountAsync(ct);
        var pagina = await (from h in horarios join p in db.Programas.AsNoTracking() on h.ProgramaId equals p.Id
                            orderby h.Id
                            select new { h.Id, h.ProgramaId, ProgramaNombre = p.Nombre, h.PeriodoAcademico, h.Estado })
            .Skip(q.Pagina.Skip).Take(q.Pagina.PageSize).ToListAsync(ct);
        Guid[] ids = pagina.Select(h => h.Id).ToArray();
        var filas = await clases.Where(c => ids.Contains(c.HorarioId)).OrderBy(c => c.Fecha).ThenBy(c => c.HoraInicio)
            .Select(c => new { c.HorarioId, AulaId = c.AulaId!.Value, c.Fecha, HoraInicio = c.HoraInicio!.Value, HoraFin = c.HoraFin!.Value })
            .ToListAsync(ct);
        var items = pagina.Select(h => new HorarioDisponible(h.Id, h.ProgramaId, h.ProgramaNombre,
            h.PeriodoAcademico, EstadoTexto(h.Estado), filas.Where(c => c.HorarioId == h.Id)
                .Select(c => new ClaseDisponible(c.AulaId, c.Fecha, c.HoraInicio, c.HoraFin)).ToList())).ToList();
        return new PagedResult<HorarioDisponible>(items, q.Pagina.Page, q.Pagina.PageSize, total);
    }

    private static string EscaparLike(string valor) => valor.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static string EstadoTexto(Timeblock.Domain.Horarios.EstadoHorario estado) => estado switch
    {
        Timeblock.Domain.Horarios.EstadoHorario.PendienteValidacion => "PENDIENTE_VALIDACION",
        Timeblock.Domain.Horarios.EstadoHorario.EnRevision => "EN_REVISION",
        Timeblock.Domain.Horarios.EstadoHorario.RequiereRegeneracion => "REQUIERE_REGENERACION",
        _ => estado.ToString().ToUpperInvariant()
    };
}
