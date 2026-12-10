using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Domain.Tests.Horarios;

public sealed class RevisionTests
{
    private static readonly DateTimeOffset Fecha = new(2026, 10, 12, 14, 30, 0, TimeSpan.Zero);
    private readonly Guid _horario = Guid.NewGuid();
    private readonly Guid _jefe = Guid.NewGuid();

    private Revision Crear(DecisionRevision decision, string? observaciones = null, string? criterios = null) =>
        Revision.Crear(Guid.NewGuid(), _horario, _jefe, Fecha, decision, observaciones, criterios);

    [Fact]
    public void LaRevisionAprobadaGuardaJefeHorarioFechaYObservaciones()
    {
        Revision revision = Crear(DecisionRevision.Aprobado, "  Todo en orden ");

        Assert.Equal(_horario, revision.HorarioId);
        Assert.Equal(_jefe, revision.JefeDepartamentoId);
        Assert.Equal(Fecha, revision.Fecha);
        Assert.Equal("Todo en orden", revision.Observaciones);
        Assert.Null(revision.CriteriosNuevaGeneracion);
    }

    [Fact]
    public void LasObservacionesVaciasSeGuardanComoNulas()
    {
        Assert.Null(Crear(DecisionRevision.Aprobado, "   ").Observaciones);
    }

    [Fact]
    public void SolicitarNuevaGeneracionExigeCriteriosYLosNormaliza()
    {
        Assert.Throws<DomainException>(() => Crear(DecisionRevision.SolicitarNuevaGeneracion));
        Assert.Throws<DomainException>(() => Crear(DecisionRevision.SolicitarNuevaGeneracion, "obs", "   "));

        Revision revision = Crear(DecisionRevision.SolicitarNuevaGeneracion, null, "  Más práctica  ");

        Assert.Equal("Más práctica", revision.CriteriosNuevaGeneracion);
        Assert.Null(revision.Observaciones);
    }

    [Fact]
    public void AprobarNoAdmiteCriteriosDeNuevaGeneracion()
    {
        Assert.Throws<DomainException>(() => Crear(DecisionRevision.Aprobado, null, "algo"));
    }

    [Fact]
    public void RechazaTextosMasLargosQueElLimiteIdentificadoresVaciosYDecisionesInvalidas()
    {
        Assert.Throws<DomainException>(() => Crear(DecisionRevision.Aprobado, new string('a', Revision.LongitudMaximaObservaciones + 1)));
        Assert.Throws<DomainException>(() => Crear(DecisionRevision.SolicitarNuevaGeneracion, null, new string('a', Revision.LongitudMaximaCriterios + 1)));
        Assert.Equal(Revision.LongitudMaximaCriterios, Crear(DecisionRevision.SolicitarNuevaGeneracion, null, new string('a', Revision.LongitudMaximaCriterios)).CriteriosNuevaGeneracion!.Length);
        Assert.Throws<DomainException>(() => Revision.Crear(Guid.Empty, _horario, _jefe, Fecha, DecisionRevision.Aprobado, null, null));
        Assert.Throws<DomainException>(() => Revision.Crear(Guid.NewGuid(), Guid.Empty, _jefe, Fecha, DecisionRevision.Aprobado, null, null));
        Assert.Throws<DomainException>(() => Revision.Crear(Guid.NewGuid(), _horario, Guid.Empty, Fecha, DecisionRevision.Aprobado, null, null));
        Assert.Throws<DomainException>(() => Revision.Crear(Guid.NewGuid(), _horario, _jefe, Fecha, (DecisionRevision)9, null, null));
    }
}

public sealed class HorarioRevisionTests
{
    private static Horario Generado(Guid? revisionOrigen = null)
    {
        var programa = Guid.NewGuid();
        var coordinador = Guid.NewGuid();
        var autorizacion = new AutorizacionCoordinador(coordinador, programa, new DateOnly(2026, 9, 1), null, true, false);
        return Horario.CrearGenerado(
            Guid.NewGuid(), new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero),
            new PeriodoAcademico(new DateOnly(2026, 9, 7), new DateOnly(2026, 12, 18)), programa, coordinador, autorizacion,
            new ParametrosGeneracion(1, 1m, 0m, 0m, 0m, NivelComplejidad.Medio), revisionOrigen);
    }

    private static void Forzar(Horario horario, EstadoHorario estado) =>
        typeof(Horario).GetProperty(nameof(Horario.Estado))!.SetValue(horario, estado);

    [Fact]
    public void ElHorarioNuevoNaceGeneradoYPuedeGuardarSuRevisionDeOrigen()
    {
        Assert.Equal(EstadoHorario.Generado, Generado().Estado);
        Assert.Null(Generado().RevisionOrigenId);

        var revision = Guid.NewGuid();
        Assert.Equal(revision, Generado(revision).RevisionOrigenId);
        Assert.Throws<DomainException>(() => Generado(Guid.Empty));
    }

    [Fact]
    public void LasTransicionesDeLaRevisionSiguenElFlujoDelDiseno()
    {
        Horario aprobado = Generado();
        Forzar(aprobado, EstadoHorario.EnRevision);
        aprobado.Aprobar();
        Assert.Equal(EstadoHorario.Aprobado, aprobado.Estado);

        Horario regenerar = Generado();
        Forzar(regenerar, EstadoHorario.EnRevision);
        regenerar.SolicitarRegeneracion();
        Assert.Equal(EstadoHorario.RequiereRegeneracion, regenerar.Estado);
        regenerar.Rechazar();
        Assert.Equal(EstadoHorario.Rechazado, regenerar.Estado);
    }

    [Theory]
    [InlineData(EstadoHorario.Generado)]
    [InlineData(EstadoHorario.PendienteValidacion)]
    [InlineData(EstadoHorario.Validado)]
    [InlineData(EstadoHorario.Aprobado)]
    [InlineData(EstadoHorario.RequiereRegeneracion)]
    [InlineData(EstadoHorario.Rechazado)]
    [InlineData(EstadoHorario.Cancelado)]
    public void AprobarYSolicitarRegeneracionSoloDesdeEnRevision(EstadoHorario estado)
    {
        Horario horario = Generado();
        Forzar(horario, estado);

        var uno = Assert.Throws<DomainException>(() => horario.Aprobar());
        var dos = Assert.Throws<DomainException>(() => horario.SolicitarRegeneracion());

        Assert.Equal(TipoErrorDominio.Conflicto, uno.Tipo);
        Assert.Equal(TipoErrorDominio.Conflicto, dos.Tipo);
        Assert.Equal(estado, horario.Estado);
    }

    [Theory]
    [InlineData(EstadoHorario.Generado)]
    [InlineData(EstadoHorario.EnRevision)]
    [InlineData(EstadoHorario.Aprobado)]
    [InlineData(EstadoHorario.Rechazado)]
    public void RechazarSoloDesdeRequiereRegeneracion(EstadoHorario estado)
    {
        Horario horario = Generado();
        Forzar(horario, estado);

        Assert.Throws<DomainException>(() => horario.Rechazar());
        Assert.Equal(estado, horario.Estado);
    }

    [Fact]
    public void UnHorarioFueraDeGeneradoYaNoPermiteCambiarSuProgramacion()
    {
        Horario horario = Generado();
        Forzar(horario, EstadoHorario.RequiereRegeneracion);

        var error = Assert.Throws<DomainException>(() => horario.ReemplazarProgramacion(
            new PeriodoAcademico(new DateOnly(2026, 9, 7), new DateOnly(2026, 12, 18)),
            new ParametrosGeneracion(1, 1m, 0m, 0m, 0m, NivelComplejidad.Medio), []));

        Assert.Equal(TipoErrorDominio.Conflicto, error.Tipo);
    }
}
