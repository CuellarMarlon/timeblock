using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Application.Tests.Horarios;

///Repositorio en memoria para probar los casos de uso de horarios.
public sealed class FakeHorarioRepository : IHorarioRepository
{
    public HashSet<Guid> Programas { get; } = [];

    public HashSet<Guid> Coordinadores { get; } = [];

    public List<AutorizacionCoordinador> Autorizaciones { get; } = [];

    public Dictionary<Guid, BloqueContenido> Bloques { get; } = [];

    public List<Horario> Horarios { get; } = [];


    public Exception? ErrorAlGuardar { get; set; }

    public int Consultas { get; private set; }

    public Task<bool> ExisteProgramaAsync(Guid programaId, CancellationToken ct)
    {
        Consultas++;
        return Task.FromResult(Programas.Contains(programaId));
    }

    public Task<bool> ExisteCoordinadorAsync(Guid coordinadorId, CancellationToken ct)
    {
        Consultas++;
        return Task.FromResult(Coordinadores.Contains(coordinadorId));
    }

    public Task<IReadOnlyList<AutorizacionCoordinador>> ObtenerAutorizacionesAsync(
        Guid coordinadorId,
        Guid programaId,
        CancellationToken ct)
    {
        Consultas++;
        IReadOnlyList<AutorizacionCoordinador> encontradas = Autorizaciones
            .Where(autorizacion => autorizacion.CoordinadorId == coordinadorId
                && autorizacion.ProgramaId == programaId)
            .ToList();
        return Task.FromResult(encontradas);
    }

    public Task<IReadOnlyList<BloqueContenido>> ObtenerBloquesAsync(
        IReadOnlyCollection<Guid> bloquesIds,
        CancellationToken ct)
    {
        Consultas++;
        IReadOnlyList<BloqueContenido> encontrados = bloquesIds
            .Where(Bloques.ContainsKey)
            .Select(id => Bloques[id])
            .ToList();
        return Task.FromResult(encontrados);
    }

    public HashSet<Guid> Aulas { get; } = [];

    public Task<IReadOnlySet<Guid>> ObtenerAulasExistentesAsync(
        IReadOnlyCollection<Guid> aulasIds,
        CancellationToken ct)
    {
        Consultas++;
        IReadOnlySet<Guid> existentes = aulasIds.Where(Aulas.Contains).ToHashSet();
        return Task.FromResult(existentes);
    }

    /// <summary>Ocupaciones adicionales de aulas, además de las de los horarios guardados.</summary>
    public List<ImparticionOcupada> OcupacionesExtra { get; } = [];

    public Task<IReadOnlyList<Guid>> ObtenerAulasAsync(CancellationToken ct)
    {
        Consultas++;
        return Task.FromResult<IReadOnlyList<Guid>>(Aulas.Order().ToList());
    }

    public Task<IReadOnlyList<ImparticionOcupada>> ObtenerImparticionesOcupadasAsync(
        DateOnly desde, DateOnly hasta, Guid? excluirHorarioId, CancellationToken ct)
    {
        Consultas++;
        IReadOnlyList<ImparticionOcupada> ocupadas = Horarios
            .Where(h => h.Id != excluirHorarioId)
            .SelectMany(h => h.Bloques)
            .Where(b => b.AulaId.HasValue && b.Fecha >= desde && b.Fecha <= hasta)
            .Select(b => new ImparticionOcupada(b.AulaId!.Value, b.Fecha, b.HoraInicio!.Value, b.HoraFin!.Value))
            .Concat(OcupacionesExtra.Where(o => o.Fecha >= desde && o.Fecha <= hasta))
            .ToList();
        return Task.FromResult(ocupadas);
    }

    public Task ReemplazarProgramacionAsync(
        Horario versionEsperada, PeriodoAcademico periodo, ParametrosGeneracion parametros,
        IReadOnlyList<ClaseProgramada> clases, CancellationToken ct)
    {
        if (ErrorAlGuardar is not null)
        {
            throw ErrorAlGuardar;
        }

        Horario actual = Horarios.Single(h => h.Id == versionEsperada.Id);
        if (!versionEsperada.TieneMismaProgramacion(actual))
            throw new Timeblock.Application.Common.Exceptions.ResourceConflictException("El horario cambió durante la operación.");
        actual.ReemplazarProgramacion(periodo, parametros, clases);
        return Task.CompletedTask;
    }

    public Task AgregarAsync(Horario horario, CancellationToken ct)
    {
        if (ErrorAlGuardar is not null)
        {
            throw ErrorAlGuardar;
        }

        Horarios.Add(horario);
        return Task.CompletedTask;
    }

    public Task<Horario?> ObtenerAsync(Guid horarioId, CancellationToken ct)
    {
        Consultas++;
        return Task.FromResult(Horarios.FirstOrDefault(horario => horario.Id == horarioId));
    }

    public Task<PagedResult<Horario>> ListarAsync(
        HorarioFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        Consultas++;
        IEnumerable<Horario> consulta = Horarios;

        if (filter.ProgramaId is { } programaId)
        {
            consulta = consulta.Where(horario => horario.ProgramaId == programaId);
        }

        if (filter.PeriodoAcademico is { } periodo)
        {
            consulta = consulta.Where(horario => horario.PeriodoAcademico == periodo);
        }

        if (filter.Estado is { } estado)
        {
            consulta = consulta.Where(horario => horario.Estado == estado);
        }

        List<Horario> filtrados = consulta
            .OrderByDescending(horario => horario.FechaCreacion)
            .ThenBy(horario => horario.Id)
            .ToList();

        List<Horario> pagina = filtrados.Skip(page.Skip).Take(page.PageSize).ToList();
        return Task.FromResult(PagedResult<Horario>.Create(pagina, page, filtrados.Count));
    }
}
