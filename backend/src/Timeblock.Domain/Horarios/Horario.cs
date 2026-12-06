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

    public string PeriodoAcademico { get; private set; }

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

    /// <summary>
    /// Sustituye de una vez el período, los criterios y todas las imparticiones
    /// de un horario en estado <c>GENERADO</c>. Si algo no es válido lanza una
    /// excepción y el horario no cambia.
    /// </summary>
    public void ReemplazarProgramacion(
        PeriodoAcademico periodo, ParametrosGeneracion parametros, IEnumerable<ClaseProgramada> clases)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        ArgumentNullException.ThrowIfNull(parametros);
        ArgumentNullException.ThrowIfNull(clases);
        if (Estado != EstadoHorario.Generado)
            throw new DomainException("Solo puede modificarse la programación de un horario generado.", TipoErrorDominio.Conflicto);

        string texto = periodo.ToString();
        var nuevas = new List<BloqueEnHorario>();
        foreach (ClaseProgramada clase in clases)
        {
            if (!periodo.Contiene(clase.Fecha))
                throw new DomainException("La fecha de la impartición está fuera del período académico.");
            if (!clase.Bloque.PuedeUsarseEn(ProgramaId))
                throw new DomainException("El bloque no puede utilizarse en el programa del horario.", TipoErrorDominio.Conflicto);
            if (nuevas.Any(n => n.BloqueId == clase.Bloque.Id && n.Fecha == clase.Fecha))
                throw new DomainException("El bloque ya está asociado al horario en esa fecha.", TipoErrorDominio.Conflicto);

            BloqueEnHorario asociacion = BloqueEnHorario.Crear(
                Id, clase.Bloque.Id, clase.Fecha, clase.HoraInicio, clase.HoraFin, texto, clase.AulaId);
            if (nuevas.Any(n => n.SeSolapaCon(asociacion)))
                throw new DomainException("La impartición se solapa con otra del mismo horario en esa fecha.", TipoErrorDominio.Conflicto);
            nuevas.Add(asociacion);
        }
        if (nuevas.Count != parametros.CantidadImparticiones)
            throw new DomainException("La cantidad de imparticiones no coincide con la solicitada.");

        PeriodoAcademico = texto;
        CantidadImparticionesSolicitada = parametros.CantidadImparticiones;
        ComplejidadSolicitada = parametros.Complejidad;
        ProporcionTeoria = parametros.ProporcionTeoria;
        ProporcionPractica = parametros.ProporcionPractica;
        ProporcionLaboratorio = parametros.ProporcionLaboratorio;
        CoberturaSolicitada = parametros.Cobertura;
        _bloques.Clear();
        _bloques.AddRange(nuevas);
    }

    public IReadOnlyCollection<BloqueEnHorario> Bloques =>
        _bloques.AsReadOnly();

    /// <summary>Compara los datos que deben permanecer iguales entre validación y guardado.</summary>
    public bool TieneMismaProgramacion(Horario otro)
    {
        ArgumentNullException.ThrowIfNull(otro);
        return Id == otro.Id && Estado == otro.Estado && PeriodoAcademico == otro.PeriodoAcademico &&
            ProgramaId == otro.ProgramaId && CoordinadorId == otro.CoordinadorId &&
            FechaInicioAutorizacion == otro.FechaInicioAutorizacion &&
            CantidadImparticionesSolicitada == otro.CantidadImparticionesSolicitada &&
            ComplejidadSolicitada == otro.ComplejidadSolicitada &&
            ProporcionTeoria == otro.ProporcionTeoria && ProporcionPractica == otro.ProporcionPractica &&
            ProporcionLaboratorio == otro.ProporcionLaboratorio && CoberturaSolicitada == otro.CoberturaSolicitada &&
            _bloques.OrderBy(b => b.Fecha).ThenBy(b => b.BloqueId)
                .Select(b => (b.BloqueId, b.Fecha, b.HoraInicio, b.HoraFin, b.PeriodoImp, b.AulaId))
                .SequenceEqual(otro._bloques.OrderBy(b => b.Fecha).ThenBy(b => b.BloqueId)
                    .Select(b => (b.BloqueId, b.Fecha, b.HoraInicio, b.HoraFin, b.PeriodoImp, b.AulaId)));
    }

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
