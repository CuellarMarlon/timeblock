using Timeblock.Domain.Bloques;
using Timeblock.Domain.Catalogo;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;
using Timeblock.Domain.Personas;

namespace Timeblock.Domain.Tests.Horarios;

public sealed class ReemplazoProgramacionTests
{
    private readonly ProgramaAcademico _programa = ProgramaAcademico.Crear(Guid.NewGuid(), "Informática", "Plan 2026");
    private readonly Guid _asignatura = Guid.NewGuid();
    private readonly Guid _coordinador = Guid.NewGuid();
    private readonly Guid _aula = Guid.NewGuid();
    private readonly PeriodoAcademico _periodo = new(new DateOnly(2026, 9, 7), new DateOnly(2026, 12, 18));

    public ReemplazoProgramacionTests() => _programa.AsociarAsignatura(_asignatura);

    private BloqueContenido Bloque(string nombre)
    {
        BloqueContenido bloque = BloqueContenido.Crear(nombre, TipoActividad.Teoria, NivelComplejidad.Medio, _asignatura, _coordinador);
        bloque.AsociarPrograma(_programa);
        return bloque;
    }

    private static ParametrosGeneracion Parametros(int cantidad) => new(cantidad, 1m, 0m, 0m, 0m, NivelComplejidad.Medio);

    private ClaseProgramada Clase(BloqueContenido bloque, DateOnly fecha, int hora = 8) =>
        new(bloque, fecha, new TimeOnly(hora, 0), new TimeOnly(hora + 1, 30), _aula);

    private Horario Horario(params ClaseProgramada[] clases)
    {
        var autorizacion = new AutorizacionCoordinador(_coordinador, _programa.Id, new DateOnly(2026, 9, 1), null, true, false);
        var horario = Domain.Horarios.Horario.CrearGenerado(
            Guid.NewGuid(), new DateTimeOffset(2026, 10, 12, 0, 0, 0, TimeSpan.Zero), _periodo, _programa.Id, _coordinador, autorizacion, Parametros(clases.Length));
        horario.ReemplazarProgramacion(_periodo, Parametros(clases.Length), clases);
        return horario;
    }

    [Fact]
    public void SustituyePeriodoCriteriosEImparticionesDeUnaVez()
    {
        BloqueContenido a = Bloque("a"), b = Bloque("b");
        Horario horario = Horario(Clase(a, new DateOnly(2026, 9, 7)));
        var nuevoPeriodo = new PeriodoAcademico(new DateOnly(2027, 2, 1), new DateOnly(2027, 5, 28));

        horario.ReemplazarProgramacion(nuevoPeriodo, Parametros(2),
            [Clase(b, new DateOnly(2027, 2, 1)), Clase(b, new DateOnly(2027, 2, 8))]);

        Assert.Equal("01-02-2027 - 28-05-2027", horario.PeriodoAcademico);
        Assert.Equal(2, horario.CantidadImparticionesSolicitada);
        Assert.Equal(2, horario.Bloques.Count);
        Assert.All(horario.Bloques, x => Assert.Equal(horario.PeriodoAcademico, x.PeriodoImp));
    }

    [Fact]
    public void ConUnaImparticionInvalidaElHorarioNoCambia()
    {
        BloqueContenido a = Bloque("a");
        Horario horario = Horario(Clase(a, new DateOnly(2026, 9, 7)));

        Assert.Throws<DomainException>(() => horario.ReemplazarProgramacion(_periodo, Parametros(2),
            [Clase(a, new DateOnly(2026, 9, 14)), Clase(a, new DateOnly(2027, 1, 4))])); // fuera del período
        Assert.Throws<DomainException>(() => horario.ReemplazarProgramacion(_periodo, Parametros(2),
            [Clase(a, new DateOnly(2026, 9, 14)), Clase(a, new DateOnly(2026, 9, 14), hora: 12)])); // mismo bloque y fecha
        Assert.Throws<DomainException>(() => horario.ReemplazarProgramacion(_periodo, Parametros(3),
            [Clase(a, new DateOnly(2026, 9, 14))])); // cantidad distinta de la solicitada

        Assert.Equal(1, horario.CantidadImparticionesSolicitada);
        Assert.Equal(new DateOnly(2026, 9, 7), Assert.Single(horario.Bloques).Fecha);
    }

    [Fact]
    public void RechazaUnBloqueQueNoPerteneceAlPrograma()
    {
        BloqueContenido a = Bloque("a");
        Horario horario = Horario(Clase(a, new DateOnly(2026, 9, 7)));
        BloqueContenido ajeno = BloqueContenido.Crear("x", TipoActividad.Teoria, NivelComplejidad.Medio, _asignatura, _coordinador);

        Assert.Throws<DomainException>(() => horario.ReemplazarProgramacion(_periodo, Parametros(1), [Clase(ajeno, new DateOnly(2026, 9, 14))]));
    }
}
