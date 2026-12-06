using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Personas;

namespace Timeblock.Domain.Horarios;

public sealed class Horario
{
    private readonly List<BloqueEnHorario> _bloques = [];

    private Horario(
        Guid id,
        DateTimeOffset fechaCreacion,
        string periodoAcademico,
        Guid programaId,
        Guid coordinadorId,
        DateOnly fechaInicioAutorizacion)
    {
        Id = Guard.IdValido(id, "horarioId");
        FechaCreacion = PrecisionTemporal.EnMicrosegundosUtc(fechaCreacion);
        PeriodoAcademico = Guard.Requerido(periodoAcademico, "periodoAcademico");
        ProgramaId = Guard.IdValido(programaId, "programaId");
        CoordinadorId = Guard.IdValido(coordinadorId, "coordinadorId");
        FechaInicioAutorizacion = fechaInicioAutorizacion;
        Estado = EstadoHorario.Generado;
    }

    public Guid Id { get; }

    public DateTimeOffset FechaCreacion { get; }

    public EstadoHorario Estado { get; }

    public string PeriodoAcademico { get; }

    public Guid ProgramaId { get; }

    public Guid CoordinadorId { get; }

    public DateOnly FechaInicioAutorizacion { get; }

    // Nulos para horarios manuales anteriores al generador semestral.
    public int? CantidadImparticionesSolicitada { get; private set; }
    public NivelComplejidad? ComplejidadSolicitada { get; private set; }
    public decimal? ProporcionTeoria { get; private set; }
    public decimal? ProporcionPractica { get; private set; }
    public decimal? ProporcionLaboratorio { get; private set; }
    public decimal? CoberturaSolicitada { get; private set; }

    public void FijarParametrosGeneracion(ParametrosGeneracion parametros)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        var periodo = global::Timeblock.Domain.Horarios.PeriodoAcademico.Parse(PeriodoAcademico);
        if (_bloques.Any(b => !periodo.Contiene(b.Fecha)))
            throw new DomainException("Hay imparticiones fuera del período académico.");
        CantidadImparticionesSolicitada = parametros.CantidadImparticiones;
        ComplejidadSolicitada = parametros.Complejidad;
        ProporcionTeoria = parametros.ProporcionTeoria;
        ProporcionPractica = parametros.ProporcionPractica;
        ProporcionLaboratorio = parametros.ProporcionLaboratorio;
        CoberturaSolicitada = parametros.Cobertura;
    }

    public IReadOnlyCollection<BloqueEnHorario> Bloques =>
        _bloques.AsReadOnly();

    public static Horario Crear(
        Guid id,
        DateTimeOffset fechaCreacion,
        string periodoAcademico,
        Guid programaId,
        Guid coordinadorId,
        AutorizacionCoordinador autorizacion)
    {
        ArgumentNullException.ThrowIfNull(autorizacion);

        Guard.IdValido(programaId, "programaId");
        Guard.IdValido(coordinadorId, "coordinadorId");

        DateOnly fechaCreacionUtc =
            DateOnly.FromDateTime(fechaCreacion.UtcDateTime);

        if (autorizacion.CoordinadorId != coordinadorId ||
            autorizacion.ProgramaId != programaId)
        {
            throw new DomainException(
                "La autorización no corresponde al coordinador y programa del horario.",
                TipoErrorDominio.AutorizacionNegocio);
        }

        if (!autorizacion.PermiteGenerarEn(fechaCreacionUtc))
        {
            throw new DomainException(
                "La autorización no está vigente o no permite generar horarios.",
                TipoErrorDominio.AutorizacionNegocio);
        }

        return new Horario(
            id,
            fechaCreacion,
            periodoAcademico,
            programaId,
            coordinadorId,
            autorizacion.FechaInicio);
    }

    /// <summary>Crea un horario semestral con fechas exactas y sus criterios.</summary>
    public static Horario CrearGenerado(
        Guid id, DateTimeOffset fechaCreacion, PeriodoAcademico periodo,
        Guid programaId, Guid coordinadorId, AutorizacionCoordinador autorizacion,
        ParametrosGeneracion parametros)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        Horario horario = Crear(id, fechaCreacion, periodo.ToString(), programaId, coordinadorId, autorizacion);
        horario.FijarParametrosGeneracion(parametros);
        return horario;
    }

    /// <summary>
    /// Agrega un bloque al horario en una fecha. Con <paramref name="programacion"/>
    /// la impartición queda completa: su período es el del horario y no puede
    /// solaparse con otra impartición completa del mismo horario, aunque use
    /// otra aula.
    /// </summary>
    public void AgregarBloque(
        BloqueContenido bloque,
        DateOnly fecha,
        ProgramacionImparticion? programacion = null)
    {
        ArgumentNullException.ThrowIfNull(bloque);

        if (CantidadImparticionesSolicitada.HasValue && !global::Timeblock.Domain.Horarios.PeriodoAcademico.Parse(PeriodoAcademico).Contiene(fecha))
            throw new DomainException("La fecha de la impartición está fuera del período académico.");

        if (!bloque.PuedeUsarseEn(ProgramaId))
        {
            throw new DomainException(
                "El bloque no puede utilizarse en el programa del horario.",
                TipoErrorDominio.Conflicto);
        }

        bool yaExiste = _bloques.Any(asociacion =>
            asociacion.HorarioId == Id &&
            asociacion.BloqueId == bloque.Id &&
            asociacion.Fecha == fecha);

        if (yaExiste)
        {
            throw new DomainException(
                "El bloque ya está asociado al horario en esa fecha.",
                TipoErrorDominio.Conflicto);
        }

        BloqueEnHorario asociacion = programacion is null
            ? BloqueEnHorario.Crear(Id, bloque.Id, fecha)
            : BloqueEnHorario.Crear(
                Id,
                bloque.Id,
                fecha,
                programacion.HoraInicio,
                programacion.HoraFin,
                PeriodoAcademico,
                programacion.AulaId);

        if (_bloques.Any(existente => existente.SeSolapaCon(asociacion)))
        {
            throw new DomainException(
                "La impartición se solapa con otra del mismo horario en esa fecha.",
                TipoErrorDominio.Conflicto);
        }

        _bloques.Add(asociacion);
    }
}
