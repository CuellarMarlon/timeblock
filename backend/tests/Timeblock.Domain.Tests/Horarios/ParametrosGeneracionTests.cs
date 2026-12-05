using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;
using Timeblock.Domain.Horarios;

namespace Timeblock.Domain.Tests.Horarios;

public sealed class ParametrosGeneracionTests
{
    [Fact]
    public void Preferencias_PriorizanBloquesDistintosYDespuesEstabilidad()
    {
        var materia = Guid.NewGuid();
        var aula = Guid.NewGuid();
        var a = new ImparticionPreferencia(Guid.NewGuid(), materia, new DateOnly(2026, 9, 7),
            new TimeOnly(8, 0), new TimeOnly(9, 30), aula, TipoActividad.Teoria);
        var b = a with { BloqueId = Guid.NewGuid(), Fecha = a.Fecha.AddDays(7), TipoActividad = TipoActividad.Practica };
        var variada = ReglasGeneracion.MedirPreferencia([a, b]);
        var estable = ReglasGeneracion.MedirPreferencia([a, b with { TipoActividad = TipoActividad.Teoria }]);
        var menosBloques = ReglasGeneracion.MedirPreferencia([a, a with { Fecha = b.Fecha }]);
        Assert.Equal(1, variada.CambiosDeTipo);
        Assert.Equal(0, estable.CambiosDeTipo);
        Assert.True(estable.CompareTo(variada) > 0);
        Assert.True(variada.CompareTo(menosBloques) > 0);
    }

    [Fact]
    public void Plantilla_PermiteSemanasLibresPeroConservaAsignaturaHoraYAula()
    {
        var periodo = PeriodoAcademico.Parse("07-09-2026 - 28-09-2026");
        var asignatura = Guid.NewGuid();
        var aula = Guid.NewGuid();
        var primero = new EspacioSemestral(asignatura, new DateOnly(2026, 9, 7), new TimeOnly(8, 0), new TimeOnly(9, 30), aula);
        var ultimo = primero with { Fecha = new DateOnly(2026, 9, 28) };
        Assert.True(ReglasGeneracion.RespetaPlantilla(periodo, [primero, ultimo]));
        Assert.False(ReglasGeneracion.RespetaPlantilla(periodo, [primero, ultimo with { AulaId = Guid.NewGuid() }]));
        Assert.False(ReglasGeneracion.RespetaPlantilla(periodo, [primero, ultimo with { AsignaturaId = Guid.NewGuid() }]));
        Assert.False(ReglasGeneracion.RespetaPlantilla(periodo, [primero, ultimo with { Fecha = new DateOnly(2026, 10, 5) }]));
    }

    [Fact]
    public void CoberturaYOrden_ConsideranAsignaturasBloquesDistintosYRepeticiones()
    {
        Guid asignatura = Guid.NewGuid();
        Guid otraAsignatura = Guid.NewGuid();
        Guid creador = Guid.NewGuid();
        BloqueContenido Crear(string nombre, Guid materia) => BloqueContenido.Crear(
            nombre, TipoActividad.Teoria, NivelComplejidad.Medio, materia, creador);
        var a = Crear("A", asignatura);
        var b = Crear("B", asignatura);
        var c = Crear("C", asignatura);
        var d = Crear("D", otraAsignatura);
        BloqueContenido[] candidatos = [a, b, c, d];
        Assert.True(ReglasGeneracion.CumpleCobertura(candidatos, [a, a, b, d], .5m));
        Assert.False(ReglasGeneracion.CumpleCobertura(candidatos, [a, a, d], .5m));
        Assert.False(ReglasGeneracion.CumpleCobertura(candidatos, [a, b], .5m));
        Assert.True(ReglasGeneracion.RespetaOrden(candidatos, [a, d, a, c, c]));
        Assert.False(ReglasGeneracion.RespetaOrden(candidatos, [a, b, a]));
        Assert.True(ReglasGeneracion.ConservaCoberturaAlEditar([a, a, b, d], [a, c, d]));
        Assert.False(ReglasGeneracion.ConservaCoberturaAlEditar([a, b, d], [a, a, d]));
        Assert.True(ReglasGeneracion.SustitucionesRespetanAsignatura([new(a, c)]));
        Assert.False(ReglasGeneracion.SustitucionesRespetanAsignatura([new(a, d), new(d, a)]));
        var parametros = new ParametrosGeneracion(2, 1, 0, 0, .5m, NivelComplejidad.Medio);
        Assert.True(ReglasGeneracion.CumpleCantidadYProporciones(parametros, [a, a]));
        Assert.False(ReglasGeneracion.CumpleCantidadYProporciones(parametros, [a]));
    }

    [Fact]
    public void Distribucion_ReparteRestosYDesempataEnOrden()
    {
        var parametros = new ParametrosGeneracion(7, .5m, .4m, .1m, .8m, NivelComplejidad.Medio);
        var resultado = parametros.Distribucion();
        Assert.Equal(3, resultado[TipoActividad.Teoria]);
        Assert.Equal(3, resultado[TipoActividad.Practica]);
        Assert.Equal(1, resultado[TipoActividad.Laboratorio]);
        var empate = new ParametrosGeneracion(1, .5m, .5m, 0m, 0, NivelComplejidad.Bajo).Distribucion();
        Assert.Equal(1, empate[TipoActividad.Teoria]);
        Assert.Equal(0, empate[TipoActividad.Practica]);
    }

    [Fact]
    public void Cobertura_RedondeaHaciaArriba()
    {
        var parametros = new ParametrosGeneracion(1, 1, 0, 0, .8m, NivelComplejidad.Medio);
        Assert.Equal(8, parametros.CoberturaMinima(10));
        Assert.Equal(3, parametros.CoberturaMinima(3));
        Assert.Equal(0, parametros.CoberturaMinima(0));
    }

    [Fact]
    public void Complejidad_UsaCadaImparticionYLosLimitesSonInclusivos()
    {
        var medio = new ParametrosGeneracion(2, 1, 0, 0, 0, NivelComplejidad.Medio);
        var alto = new ParametrosGeneracion(2, 1, 0, 0, 0, NivelComplejidad.Alto);
        var bajo = new ParametrosGeneracion(2, 1, 0, 0, 0, NivelComplejidad.Bajo);
        Assert.True(medio.CumpleComplejidad([NivelComplejidad.Bajo, NivelComplejidad.Medio]));
        Assert.False(bajo.CumpleComplejidad([NivelComplejidad.Bajo, NivelComplejidad.Medio]));
        Assert.True(alto.CumpleComplejidad([NivelComplejidad.Medio, NivelComplejidad.Alto]));
        Assert.False(medio.CumpleComplejidad([NivelComplejidad.Medio, NivelComplejidad.Alto]));
        Assert.False(medio.CumpleComplejidad([]));
    }

    [Theory]
    [InlineData(0, .5, .5, 0, .5)]
    [InlineData(1, .5, .6, 0, .5)]
    [InlineData(1, -.1, 1.1, 0, .5)]
    [InlineData(1, 1, 0, 0, 1.1)]
    public void Parametros_Invalidos_SeRechazan(int cantidad, double teoria, double practica, double laboratorio, double cobertura) =>
        Assert.Throws<DomainException>(() => new ParametrosGeneracion(cantidad, (decimal)teoria, (decimal)practica,
            (decimal)laboratorio, (decimal)cobertura, NivelComplejidad.Medio));

    [Fact]
    public void Periodo_InterpretaFechasRealesYLimitesInclusivos()
    {
        var periodo = PeriodoAcademico.Parse("07-09-2026 - 28-01-2027");
        Assert.Equal("07-09-2026 - 28-01-2027", periodo.ToString());
        Assert.True(periodo.Contiene(new DateOnly(2026, 9, 7)));
        Assert.True(periodo.Contiene(new DateOnly(2027, 1, 28)));
        Assert.False(periodo.Contiene(new DateOnly(2027, 1, 29)));
        Assert.Throws<DomainException>(() => PeriodoAcademico.Parse("09-2026 - 01-2027"));
        Assert.Throws<DomainException>(() => PeriodoAcademico.Parse("31-02-2026 - 01-03-2026"));
        Assert.Throws<DomainException>(() => PeriodoAcademico.Parse("02-03-2026 - 01-03-2026"));
    }
}
