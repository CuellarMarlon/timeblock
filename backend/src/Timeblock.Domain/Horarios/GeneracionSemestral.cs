using Timeblock.Domain.Bloques;
using Timeblock.Domain.Common;

namespace Timeblock.Domain.Horarios;

/// <summary>Espacio semanal disponible: un día de la semana y un intervalo horario.</summary>
public sealed record FranjaSemanal
{
    public DayOfWeek Dia { get; }
    public TimeOnly HoraInicio { get; }
    public TimeOnly HoraFin { get; }

    public FranjaSemanal(DayOfWeek dia, TimeOnly horaInicio, TimeOnly horaFin)
    {
        if (!Enum.IsDefined(dia)) throw new DomainException("El día de la semana no es válido.");
        if (horaInicio >= horaFin) throw new DomainException("La hora de inicio debe ser anterior a la hora de fin.");
        Dia = dia;
        HoraInicio = horaInicio;
        HoraFin = horaFin;
    }

    /// <summary>Los intervalos contiguos no se solapan.</summary>
    public bool SeSolapaCon(FranjaSemanal otra)
    {
        ArgumentNullException.ThrowIfNull(otra);
        return Dia == otra.Dia && HoraInicio < otra.HoraFin && otra.HoraInicio < HoraFin;
    }
}

/// <summary>Impartición ya existente en un aula, de otro horario.</summary>
public sealed record ImparticionOcupada(Guid AulaId, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin);

/// <summary>Límites técnicos de la búsqueda. Al agotarlos no se afirma que no exista solución.</summary>
public sealed record LimitesBusqueda(long MaximoNodos, TimeSpan DuracionMaxima)
{
    public static LimitesBusqueda Predeterminados { get; } = new(2_000_000, TimeSpan.FromSeconds(10));
}

/// <summary>Datos completos de una generación semestral.</summary>
public sealed record SolicitudGeneracion(
    PeriodoAcademico Periodo,
    IReadOnlyList<FranjaSemanal> Franjas,
    IReadOnlyList<BloqueContenido> CandidatosOrdenados,
    ParametrosGeneracion Parametros,
    IReadOnlyList<Guid> Aulas,
    IReadOnlyList<ImparticionOcupada> Ocupaciones,
    LimitesBusqueda Limites);

/// <summary>Una clase concreta de la programación: bloque, fecha, hora y aula.</summary>
public sealed record ClaseGenerada(
    Guid BloqueId, DateOnly Fecha, TimeOnly HoraInicio, TimeOnly HoraFin, Guid AulaId);

public abstract record ResultadoGeneracion
{
    private ResultadoGeneracion() { }

    /// <summary>
    /// Programación completa y válida. <see cref="OptimizacionCompleta"/> es
    /// verdadera solo cuando se comprobó que no hay una mejor según las
    /// preferencias (más bloques usados y, después, menos cambios de tipo).
    /// </summary>
    public sealed record Generado(
        IReadOnlyList<ClaseGenerada> Clases,
        PreferenciaGeneracion Preferencia,
        bool OptimizacionCompleta,
        long Nodos) : ResultadoGeneracion;

    /// <summary>Se comprobó que ninguna programación cumple las condiciones obligatorias.</summary>
    public sealed record SinSolucion(string Motivo, IReadOnlyList<string> Campos) : ResultadoGeneracion;

    /// <summary>
    /// La búsqueda terminó sin encontrar solución pero tampoco pudo comprobar
    /// que no exista (límite técnico o análisis incompleto).
    /// </summary>
    public sealed record Interrumpida(string Motivo, long Nodos) : ResultadoGeneracion;
}
