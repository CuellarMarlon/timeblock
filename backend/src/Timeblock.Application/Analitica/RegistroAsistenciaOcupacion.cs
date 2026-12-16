namespace Timeblock.Application.Analitica;

/// <summary>
/// Snapshot agregado de una impartición. Su clave fuente es horario, bloque y
/// fecha; no contiene identificadores individuales de estudiantes.
/// </summary>
public sealed record RegistroAsistenciaOcupacion(
    Guid IdPrograma,
    Guid IdHorario,
    Guid IdBloque,
    Guid IdAsignatura,
    Guid IdCoordinadorCreador,
    DateOnly Fecha,
    DateOnly PeriodoInicio,
    DateOnly PeriodoFin,
    Guid IdAula,
    string Edificio,
    int CapacidadAula,
    int HoraInicioMinuto,
    int HoraFinMinuto,
    string TipoActividad,
    string NivelComplejidad,
    int EstudiantesAsignados,
    int Presentes,
    int Ausentes,
    int Tardanzas,
    int AusenciasJustificadas,
    int SinRegistro,
    long VersionSnapshot = 0);

public sealed record ResultadoSincronizacionAnalitica(long Version, long Filas);

/// <summary>Lee snapshots desde PostgreSQL en orden estable de clave fuente.</summary>
public interface IFuenteAnalitica
{
    IAsyncEnumerable<RegistroAsistenciaOcupacion> LeerImparticionesAsync(CancellationToken ct);
}

/// <summary>Escribe snapshots en ClickHouse y limpia versiones obsoletas al terminar una carga completa.</summary>
public interface IAlmacenAnalitico
{
    Task PrepararCargaAsync(CancellationToken ct);

    Task InsertarAsync(IReadOnlyList<RegistroAsistenciaOcupacion> lote, CancellationToken ct);

    Task PublicarCargaAsync(CancellationToken ct);
}

/// <summary>Control persistente de ejecución y bloqueo entre instancias del sincronizador.</summary>
public interface IEstadoSincronizacionAnalitica
{
    Task<long?> IntentarIniciarAsync(CancellationToken ct);

    Task CompletarAsync(long version, long filas, CancellationToken ct);

    Task FallarAsync(long version, string error, CancellationToken ct);

    Task LiberarAsync(CancellationToken ct);
}
