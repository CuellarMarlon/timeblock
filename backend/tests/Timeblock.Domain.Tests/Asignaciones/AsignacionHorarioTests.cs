using Timeblock.Domain.Asignaciones;
using Timeblock.Domain.Common;

namespace Timeblock.Domain.Tests.Asignaciones;

public sealed class AsignacionHorarioTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

    private static AsignacionHorario Abierta(DateTimeOffset? inicio = null) =>
        AsignacionHorario.Crear(Guid.NewGuid(), Guid.NewGuid(), inicio ?? Inicio);

    private static AsignacionHorario Cerrada(DateTimeOffset inicio, DateTimeOffset fin)
    {
        AsignacionHorario asignacion = Abierta(inicio);
        asignacion.Cerrar(fin);
        return asignacion;
    }

    [Fact]
    public void Crear_QuedaAbiertaEnUtcConPrecisionDeMicrosegundos()
    {
        var local = new DateTimeOffset(2026, 11, 2, 5, 30, 0, TimeSpan.FromHours(-4)).AddTicks(1234567);

        AsignacionHorario asignacion = Abierta(local);

        Assert.True(asignacion.EstaAbierta);
        Assert.Null(asignacion.FechaFinAsignacion);
        Assert.Equal(TimeSpan.Zero, asignacion.FechaAsignacion.Offset);
        Assert.Equal(Inicio.AddTicks(1234560), asignacion.FechaAsignacion);
    }

    [Fact]
    public void Crear_ConIdentificadoresVacios_EsValidacion()
    {
        Assert.Throws<DomainException>(() => AsignacionHorario.Crear(Guid.Empty, Guid.NewGuid(), Inicio));
        Assert.Throws<DomainException>(() => AsignacionHorario.Crear(Guid.NewGuid(), Guid.Empty, Inicio));
    }

    [Fact]
    public void Vigencia_EsSemiabierta()
    {
        AsignacionHorario asignacion = Cerrada(Inicio, Inicio.AddDays(10));

        Assert.False(asignacion.EstaVigenteEn(Inicio.AddTicks(-10)));
        Assert.True(asignacion.EstaVigenteEn(Inicio));
        Assert.True(asignacion.EstaVigenteEn(Inicio.AddDays(10).AddTicks(-10)));
        Assert.False(asignacion.EstaVigenteEn(Inicio.AddDays(10)));
    }

    [Fact]
    public void VigenteEnFecha_IncluyeElDiaDeInicioYElDeCierre()
    {
        AsignacionHorario asignacion = Cerrada(Inicio, Inicio.AddDays(10));

        Assert.False(asignacion.EstaVigenteEnFecha(new DateOnly(2026, 11, 1)));
        Assert.True(asignacion.EstaVigenteEnFecha(new DateOnly(2026, 11, 2)));
        Assert.True(asignacion.EstaVigenteEnFecha(new DateOnly(2026, 11, 12)));
        Assert.False(asignacion.EstaVigenteEnFecha(new DateOnly(2026, 11, 13)));
        Assert.True(Abierta().EstaVigenteEnFecha(new DateOnly(2030, 1, 1)));
    }

    [Fact]
    public void Solapes_ContiguasNoSeSolapanYAbiertasSi()
    {
        AsignacionHorario anterior = Cerrada(Inicio, Inicio.AddDays(10));
        AsignacionHorario contigua = Abierta(Inicio.AddDays(10));
        AsignacionHorario dentro = Cerrada(Inicio.AddDays(2), Inicio.AddDays(3));

        Assert.False(anterior.SeSolapaCon(contigua));
        Assert.False(contigua.SeSolapaCon(anterior));
        Assert.True(anterior.SeSolapaCon(dentro));
        Assert.True(Abierta(Inicio.AddDays(-5)).SeSolapaCon(contigua));
    }

    [Fact]
    public void Cerrar_DosVecesOAntesDelInicio_EsConflicto()
    {
        AsignacionHorario asignacion = Abierta();
        asignacion.Cerrar(Inicio.AddDays(1));

        var repetido = Assert.Throws<DomainException>(() => asignacion.Cerrar(Inicio.AddDays(2)));
        var anterior = Assert.Throws<DomainException>(() => Abierta().Cerrar(Inicio.AddDays(-1)));

        Assert.Equal(TipoErrorDominio.Conflicto, repetido.Tipo);
        Assert.Equal(TipoErrorDominio.Conflicto, anterior.Tipo);
        Assert.Equal(Inicio.AddDays(1), asignacion.FechaFinAsignacion);
    }

    [Fact]
    public void Cerrar_EnElMismoInstante_DejaUnaVigenciaVacia()
    {
        AsignacionHorario asignacion = Abierta();

        asignacion.Cerrar(Inicio);

        Assert.False(asignacion.EstaVigenteEn(Inicio));
        Assert.False(asignacion.SeSolapaCon(Abierta(Inicio.AddDays(-1))));
    }
}
