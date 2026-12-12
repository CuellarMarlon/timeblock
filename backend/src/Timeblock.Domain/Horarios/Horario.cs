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
        DateOnly fechaInicioAutorizacion,
        Guid? revisionOrigenId = null)
    {
        Id = Guard.IdValido(id, "horarioId");
        FechaCreacion = PrecisionTemporal.EnMicrosegundosUtc(fechaCreacion);
        PeriodoAcademico = Guard.Requerido(periodoAcademico, "periodoAcademico");
        ProgramaId = Guard.IdValido(programaId, "programaId");
        CoordinadorId = Guard.IdValido(coordinadorId, "coordinadorId");
        FechaInicioAutorizacion = fechaInicioAutorizacion;
        Estado = EstadoHorario.Generado;
        RevisionOrigenId = revisionOrigenId;
    }

    public Guid Id { get; }

    public DateTimeOffset FechaCreacion { get; }

    public EstadoHorario Estado { get; private set; }

    public void EnviarAValidacion()
    {
        if (Estado != EstadoHorario.Generado)
            throw new DomainException("Solo se puede enviar a validación un horario generado.", TipoErrorDominio.Conflicto);
        if (_bloques.Count == 0 || _bloques.Any(b => !b.EstaCompleta))
            throw new DomainException("El horario debe tener imparticiones completas antes de enviarse a validar.", TipoErrorDominio.Conflicto);
        Estado = EstadoHorario.PendienteValidacion;
    }

    public void DevolverParaCorreccion()
    {
        if (Estado != EstadoHorario.PendienteValidacion)
            throw new DomainException("Solo se puede devolver un horario pendiente de validación.", TipoErrorDominio.Conflicto);
        Estado = EstadoHorario.Generado;
    }

    public void Cancelar()
    {
        if (Estado is not (EstadoHorario.Generado or EstadoHorario.PendienteValidacion))
            throw new DomainException("Solo se puede cancelar un horario generado o pendiente de validación.", TipoErrorDominio.Conflicto);
        Estado = EstadoHorario.Cancelado;
    }

    public void ValidarYEnviarARevision()
    {
        if (Estado != EstadoHorario.PendienteValidacion)
            throw new DomainException("Solo se puede validar un horario pendiente de validación.", TipoErrorDominio.Conflicto);
        Estado = EstadoHorario.EnRevision;
    }

    /// <summary>
    /// Revisión que pidió generar este horario como sustituto de otro (RF20). Cada
    /// revisión origina como máximo un horario.
    /// </summary>
    public Guid? RevisionOrigenId { get; }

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

    /// <summary>La revisión aprobó el horario: <c>EN_REVISION</c> → <c>APROBADO</c>.</summary>
    public void Aprobar() => Transicionar(EstadoHorario.EnRevision, EstadoHorario.Aprobado);

    /// <summary>La revisión pidió otra generación: <c>EN_REVISION</c> → <c>REQUIERE_REGENERACION</c>.</summary>
    public void SolicitarRegeneracion() => Transicionar(EstadoHorario.EnRevision, EstadoHorario.RequiereRegeneracion);

    /// <summary>
    /// Se generó el sustituto: <c>REQUIERE_REGENERACION</c> → <c>RECHAZADO</c>. Solo
    /// debe invocarse cuando el sustituto se generó correctamente.
    /// </summary>
    public void Rechazar() => Transicionar(EstadoHorario.RequiereRegeneracion, EstadoHorario.Rechazado);

    private void Transicionar(EstadoHorario desde, EstadoHorario hacia)
    {
        if (Estado != desde)
            throw new DomainException(
                $"El horario no puede pasar a {hacia}: debe estar en {desde} y está en {Estado}.",
                TipoErrorDominio.Conflicto);
        Estado = hacia;
    }

    public void FijarParametrosGeneracion(ParametrosGeneracion parametros)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        if (Estado != EstadoHorario.Generado)
            throw new DomainException("Solo pueden modificarse los criterios de un horario generado.", TipoErrorDominio.Conflicto);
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
        AutorizacionCoordinador autorizacion,
        Guid? revisionOrigenId = null)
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
            autorizacion.FechaInicio,
            revisionOrigenId);
    }

    /// <summary>Crea un horario semestral con fechas exactas y sus criterios.</summary>
    public static Horario CrearGenerado(
        Guid id, DateTimeOffset fechaCreacion, PeriodoAcademico periodo,
        Guid programaId, Guid coordinadorId, AutorizacionCoordinador autorizacion,
        ParametrosGeneracion parametros, Guid? revisionOrigenId = null)
    {
        ArgumentNullException.ThrowIfNull(periodo);
        if (revisionOrigenId == Guid.Empty) throw new DomainException("La revisión de origen no es válida.");
        Horario horario = Crear(id, fechaCreacion, periodo.ToString(), programaId, coordinadorId, autorizacion, revisionOrigenId);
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
        if (Estado != EstadoHorario.Generado)
            throw new DomainException("Solo puede modificarse un horario generado.", TipoErrorDominio.Conflicto);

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
