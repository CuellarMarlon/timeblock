using System.Text.Json;
using Timeblock.Domain.Bloques;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Reportes;

/// <summary>Claves técnicas y textos en español de los valores que aparecen en reportes y gráficos.</summary>
public static class EtiquetasReporte
{
    /// <summary>Clave igual a la que serializa la API (camelCase del nombre del enum).</summary>
    public static string Clave<TEnum>(TEnum valor) where TEnum : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(valor.ToString());

    public static string Estado(EstadoHorario estado) => estado switch
    {
        EstadoHorario.Generado => "Generado",
        EstadoHorario.PendienteValidacion => "Pendiente de validación",
        EstadoHorario.Validado => "Validado",
        EstadoHorario.EnRevision => "En revisión",
        EstadoHorario.Aprobado => "Aprobado",
        EstadoHorario.RequiereRegeneracion => "Requiere regeneración",
        EstadoHorario.Rechazado => "Rechazado",
        EstadoHorario.Cancelado => "Cancelado",
        _ => estado.ToString()
    };

    public static string Nivel(NivelComplejidad nivel) => nivel switch
    {
        NivelComplejidad.Bajo => "Bajo",
        NivelComplejidad.Medio => "Medio",
        NivelComplejidad.Alto => "Alto",
        _ => nivel.ToString()
    };

    public static string Tipo(TipoActividad tipo) => tipo switch
    {
        TipoActividad.Teoria => "Teoría",
        TipoActividad.Practica => "Práctica",
        TipoActividad.Laboratorio => "Laboratorio",
        _ => tipo.ToString()
    };

    private static readonly string[] Meses =
        ["ene", "feb", "mar", "abr", "may", "jun", "jul", "ago", "sep", "oct", "nov", "dic"];

    public static string Mes(int anio, int mes) => $"{Meses[mes - 1]} {anio}";
}
