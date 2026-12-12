using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Application.Revisiones;
using Timeblock.Application.Tests.Horarios;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Tests.Revisiones;

/// <summary>
/// Repositorio en memoria que respeta el contrato de atomicidad del real: si algo falla
/// antes de aplicar los cambios, no queda ni la revisión ni el cambio de estado. La
/// concurrencia real se prueba contra PostgreSQL en las pruebas de integración.
/// </summary>
public sealed class FakeRevisionRepository(FakeHorarioRepository horarios) : IRevisionRepository
{
    public HashSet<Guid> Jefes { get; } = [];

    public List<Revision> Revisiones { get; } = [];

    public Exception? ErrorAlGuardar { get; set; }

    public int Consultas { get; private set; }

    public Task<bool> ExisteJefeAsync(Guid personaId, CancellationToken ct)
    {
        Consultas++;
        return Task.FromResult(Jefes.Contains(personaId));
    }

    public Task RegistrarAsync(Revision revision, CancellationToken ct)
    {
        if (ErrorAlGuardar is not null) throw ErrorAlGuardar;

        Horario horario = horarios.Horarios.Single(h => h.Id == revision.HorarioId);
        if (horario.Estado != EstadoHorario.EnRevision || Revisiones.Any(r => r.HorarioId == revision.HorarioId))
            throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido, "El horario ya no está en revisión.");

        Revisiones.Add(revision);
        if (revision.Decision == DecisionRevision.Aprobado) horario.Aprobar();
        else horario.SolicitarRegeneracion();
        return Task.CompletedTask;
    }

    public Task AgregarSustitutoAsync(Horario sustituto, CancellationToken ct)
    {
        if (ErrorAlGuardar is not null) throw ErrorAlGuardar;

        Guid revisionId = sustituto.RevisionOrigenId!.Value;
        Revision revision = Revisiones.Single(r => r.Id == revisionId);
        if (horarios.Horarios.Any(h => h.RevisionOrigenId == revisionId))
            throw new ProblemaRevisionException(TipoProblemaRevision.SustitutoExistente, "La revisión ya tiene sustituto.");
        Horario original = horarios.Horarios.Single(h => h.Id == revision.HorarioId);
        if (original.Estado != EstadoHorario.RequiereRegeneracion)
            throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido, "El original ya no requiere regeneración.");

        horarios.Horarios.Add(sustituto);
        original.Rechazar();
        return Task.CompletedTask;
    }

    public Task<RevisionDetalle?> ObtenerAsync(Guid revisionId, CancellationToken ct)
    {
        Consultas++;
        Revision? revision = Revisiones.SingleOrDefault(r => r.Id == revisionId);
        return Task.FromResult(revision is null ? null : Detallar(revision));
    }

    public Task<PagedResult<RevisionDetalle>> ListarAsync(RevisionFilter filter, PageRequest page, CancellationToken ct)
    {
        Consultas++;
        IEnumerable<RevisionDetalle> consulta = Revisiones.Select(Detallar);
        if (filter.CoordinadorConAcceso is { } coordinador)
        {
            DateOnly fecha = filter.VigenteEn!.Value;
            consulta = consulta.Where(d => horarios.Autorizaciones.Any(a =>
                a.CoordinadorId == coordinador && a.ProgramaId == d.ProgramaId && a.FechaInicio <= fecha &&
                (a.FechaFin is null || a.FechaFin >= fecha)));
        }
        if (filter.HorarioId is { } horarioId) consulta = consulta.Where(d => d.Revision.HorarioId == horarioId);
        if (filter.ProgramaId is { } programaId) consulta = consulta.Where(d => d.ProgramaId == programaId);
        if (filter.Decision is { } decision) consulta = consulta.Where(d => d.Revision.Decision == decision);
        if (filter.PendienteRegeneracion is true)
            consulta = consulta.Where(d => d.Revision.Decision == DecisionRevision.SolicitarNuevaGeneracion &&
                                           d.EstadoHorario == EstadoHorario.RequiereRegeneracion);

        List<RevisionDetalle> todos = consulta.OrderByDescending(d => d.Revision.Fecha).ToList();
        return Task.FromResult(new PagedResult<RevisionDetalle>(
            todos.Skip(page.Skip).Take(page.PageSize).ToList(), page.Page, page.PageSize, todos.Count));
    }

    private RevisionDetalle Detallar(Revision revision)
    {
        Horario horario = horarios.Horarios.Single(h => h.Id == revision.HorarioId);
        Guid? sustituto = horarios.Horarios.FirstOrDefault(h => h.RevisionOrigenId == revision.Id)?.Id;
        return new RevisionDetalle(revision, horario.ProgramaId, horario.Estado, sustituto);
    }
}
