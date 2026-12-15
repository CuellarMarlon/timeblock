using Timeblock.Application.Common.Exceptions;
using Timeblock.Application.Common.Pagination;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Revisiones;

/// <summary>
/// Revisión del jefe de departamento sobre horarios en <c>EN_REVISION</c> y
/// regeneración vinculada (RF18–RF20, reglas de M6 §3). Cualquier jefe puede
/// revisar: el diseño no asocia jefes a programas.
/// </summary>
public sealed class RevisionesService(
    IRevisionRepository revisiones,
    IHorarioRepository horarios,
    HorariosService generador,
    TimeProvider reloj) : ICasoDeUso
{
    /// <summary>
    /// Registra la decisión del jefe. Aprobar deja el horario <c>APROBADO</c>; solicitar
    /// una nueva generación lo deja <c>REQUIERE_REGENERACION</c> con los criterios en
    /// la revisión. La revisión y el cambio de estado son atómicos.
    /// </summary>
    public async Task<RevisionDetalle> RevisarAsync(RevisarHorarioCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        Guard(command.HorarioId, "horarioId");
        Guard(command.JefeDepartamentoId, "jefeDepartamentoId");
        if (!Enum.IsDefined(command.Decision)) throw new InvalidRequestException("decision no es válida.");

        // Valida decisión, observaciones y criterios (400) antes de consultar nada.
        Revision revision = Revision.Crear(
            Guid.NewGuid(), command.HorarioId, command.JefeDepartamentoId, reloj.GetUtcNow(),
            command.Decision, command.Observaciones, command.CriteriosNuevaGeneracion);

        Horario horario = await horarios.ObtenerAsync(command.HorarioId, ct)
            ?? throw new ResourceNotFoundException($"No existe el horario '{command.HorarioId}'.");
        if (!await revisiones.ExisteJefeAsync(command.JefeDepartamentoId, ct))
        {
            throw new DomainException(
                "Solo un jefe de departamento puede revisar horarios.", TipoErrorDominio.AutorizacionNegocio);
        }
        if (horario.Estado != EstadoHorario.EnRevision)
        {
            throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido,
                $"Solo se puede revisar un horario en EN_REVISION y este está en {horario.Estado}.");
        }

        await revisiones.RegistrarAsync(revision, ct);
        return await revisiones.ObtenerAsync(revision.Id, ct)
            ?? throw new ResourceNotFoundException($"No existe la revisión '{revision.Id}'.");
    }

    /// <summary>
    /// Genera el horario sustituto, vinculado a la revisión, y solo entonces pasa el
    /// original a <c>RECHAZADO</c>. Si la generación falla (sin solución, búsqueda
    /// interrumpida, datos inválidos, error al guardar), el original sigue en
    /// <c>REQUIERE_REGENERACION</c> y no se crea nada. Cada revisión origina un único
    /// sustituto, incluso con solicitudes simultáneas.
    /// </summary>
    public async Task<HorarioDetalle> GenerarSustitutoAsync(GenerarSustitutoCommand command, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(command);
        Guard(command.RevisionId, "revisionId");

        RevisionDetalle detalle = await revisiones.ObtenerAsync(command.RevisionId, ct)
            ?? throw new ResourceNotFoundException($"No existe la revisión '{command.RevisionId}'.");
        if (detalle.Revision.Decision != DecisionRevision.SolicitarNuevaGeneracion)
        {
            throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido,
                "La revisión aprobó el horario: no solicita una nueva generación.");
        }
        if (detalle.HorarioSustitutoId is not null)
        {
            throw new ProblemaRevisionException(TipoProblemaRevision.SustitutoExistente,
                "La revisión ya originó un horario sustituto.");
        }
        if (detalle.EstadoHorario != EstadoHorario.RequiereRegeneracion)
        {
            throw new ProblemaRevisionException(TipoProblemaRevision.EstadoInvalido,
                $"El horario original debe estar en REQUIERE_REGENERACION y está en {detalle.EstadoHorario}.");
        }

        // Valida datos y permisos del coordinador sobre el programa del original y genera
        // (sin guardar). Cualquier fallo termina aquí con el original intacto.
        HorarioDetalle nuevo = await generador.PrepararGeneracionAsync(
            detalle.ProgramaId, command.Datos, detalle.Revision.Id, ct,
            excluirHorarioId: detalle.Revision.HorarioId);

        await revisiones.AgregarSustitutoAsync(nuevo.Horario, ct);
        return nuevo;
    }

    public async Task<RevisionDetalle> ObtenerAsync(Guid revisionId, CancellationToken ct)
    {
        Guard(revisionId, "revisionId");
        return await revisiones.ObtenerAsync(revisionId, ct)
            ?? throw new ResourceNotFoundException($"No existe la revisión '{revisionId}'.");
    }

    public Task<PagedResult<RevisionDetalle>> ListarAsync(
        RevisionFilter filter, int? page, int? pageSize, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(filter);
        PageRequest pagina = PageRequest.Create(page, pageSize);
        if (filter.Decision is { } decision && !Enum.IsDefined(decision))
            throw new InvalidRequestException("decision no es válida.");
        return revisiones.ListarAsync(filter, pagina, ct);
    }

    private static void Guard(Guid id, string campo)
    {
        if (id == Guid.Empty) throw new InvalidRequestException($"{campo} no es válido.");
    }
}
