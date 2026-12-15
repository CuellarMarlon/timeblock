using Timeblock.Domain.Asistencias;
using Timeblock.Domain.Common;

namespace Timeblock.Domain.Tests.Asistencias;

public sealed class AsistenciaTests
{
    [Theory]
    [InlineData(EstadoAsistencia.Presente)]
    [InlineData(EstadoAsistencia.Ausente)]
    [InlineData(EstadoAsistencia.Tardanza)]
    [InlineData(EstadoAsistencia.AusenciaJustificada)]
    public void CrearYActualizar_ConservaClaveYRegistraEstado(EstadoAsistencia estado)
    {
        Guid estudiante = Guid.NewGuid(), horario = Guid.NewGuid(), bloque = Guid.NewGuid();
        var fecha = new DateOnly(2026, 12, 7);
        var ahora = new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero).AddTicks(17);
        var asistencia = Asistencia.Crear(estudiante, horario, bloque, fecha, estado, ahora);
        Assert.Equal(estado, asistencia.Estado);
        Assert.Equal(0, asistencia.FechaRegistro.Ticks % 10);
        asistencia.Actualizar(EstadoAsistencia.Presente, ahora.AddMinutes(1));
        Assert.Equal((estudiante, horario, bloque, fecha),
            (asistencia.EstudianteId, asistencia.HorarioId, asistencia.BloqueId, asistencia.Fecha));
        Assert.Equal(EstadoAsistencia.Presente, asistencia.Estado);
    }

    [Fact]
    public void EstadoInvalido_NoAlteraElRegistro()
    {
        var asistencia = Asistencia.Crear(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            new DateOnly(2026, 12, 7), EstadoAsistencia.Presente, DateTimeOffset.UtcNow);
        Assert.Throws<DomainException>(() => asistencia.Actualizar((EstadoAsistencia)99, DateTimeOffset.UtcNow));
        Assert.Equal(EstadoAsistencia.Presente, asistencia.Estado);
    }
}
