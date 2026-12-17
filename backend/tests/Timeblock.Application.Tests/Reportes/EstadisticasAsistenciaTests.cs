using Timeblock.Application.Reportes;

namespace Timeblock.Application.Tests.Reportes;

public sealed class EstadisticasAsistenciaTests
{
    [Fact]
    public void Tasas_DistinguenEstadosYNoCuentanFaltaDeRegistro()
    {
        var datos = new EstadisticasAsistencia(2, 1, 1, 1, 10);
        Assert.Equal(5, datos.Registrados);
        Assert.Equal(60m, datos.TasaAsistencia);
        Assert.Equal(20m, datos.TasaInasistencia);
    }

    [Fact]
    public void Tasas_SinRegistrosNoInventanAusencias()
    {
        var datos = new EstadisticasAsistencia(0, 0, 0, 0, 7);
        Assert.Null(datos.TasaAsistencia);
        Assert.Null(datos.TasaInasistencia);
    }

    [Fact]
    public void Pearson_CalculaCorrelacionesYDetectaDatosInsuficientes()
    {
        Assert.Equal(-1d, CalculosAsistencia.Pearson([(1, 100), (2, 50), (3, 0)])!.Value, 10);
        Assert.Equal(1d, CalculosAsistencia.Pearson([(1, 0), (2, 50), (3, 100)])!.Value, 10);
        Assert.Null(CalculosAsistencia.Pearson([]));
        Assert.Null(CalculosAsistencia.Pearson([(1, 50)]));
        Assert.Null(CalculosAsistencia.Pearson([(1, 50), (1, 100)]));
        Assert.Null(CalculosAsistencia.Pearson([(1, 50), (2, 50)]));
    }
}
