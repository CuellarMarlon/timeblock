using System.Globalization;
using Timeblock.Application.Horarios;
using Timeblock.Domain.Common;

namespace Timeblock.Api.Contracts.Horarios;

public static class HorariosRequestMapper
{
    private static readonly Dictionary<string, DayOfWeek> Dias = new(StringComparer.Ordinal)
    {
        ["lunes"] = DayOfWeek.Monday,
        ["martes"] = DayOfWeek.Tuesday,
        ["miercoles"] = DayOfWeek.Wednesday,
        ["jueves"] = DayOfWeek.Thursday,
        ["viernes"] = DayOfWeek.Friday,
        ["sabado"] = DayOfWeek.Saturday,
    };

    private static readonly string[] FormatosHora = ["HH:mm", "HH:mm:ss"];

    public static GenerarHorarioCommand ToCommand(GenerarHorarioRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new GenerarHorarioCommand(request.ProgramaId, ToDatos(request));
    }

    public static RegenerarHorarioCommand ToCommand(Guid horarioId, DatosGeneracionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new RegenerarHorarioCommand(horarioId, ToDatos(request));
    }

    public static CorregirProgramacionCommand ToCommand(
        Guid horarioId, Guid coordinadorId, CorregirProgramacionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new CorregirProgramacionCommand(
            horarioId,
            coordinadorId,
            request.Imparticiones
                .Select(i => new ImparticionCommand(i.BloqueId, i.Fecha, i.HoraInicio, i.HoraFin, i.AulaId))
                .ToArray());
    }

    /// <summary>Los textos de día y hora mal formados se informan como errores de campo (400).</summary>
    private static DatosGeneracionCommand ToDatos(DatosGeneracionRequest request)
    {
        var errores = new Dictionary<string, string[]>();
        var franjas = new List<FranjaCommand>();
        for (int i = 0; i < request.Franjas.Count; i++)
        {
            FranjaRequest franja = request.Franjas[i];
            bool dia = Dias.TryGetValue(franja.DiaSemana ?? string.Empty, out DayOfWeek diaSemana);
            bool inicio = TryHora(franja.HoraInicio, out TimeOnly horaInicio);
            bool fin = TryHora(franja.HoraFin, out TimeOnly horaFin);
            if (!dia) errores[$"franjas[{i}].diaSemana"] = ["diaSemana debe ser lunes, martes, miercoles, jueves, viernes o sabado."];
            if (!inicio) errores[$"franjas[{i}].horaInicio"] = ["horaInicio debe tener el formato HH:mm."];
            if (!fin) errores[$"franjas[{i}].horaFin"] = ["horaFin debe tener el formato HH:mm."];
            if (dia && inicio && fin) franjas.Add(new FranjaCommand(diaSemana, horaInicio, horaFin));
        }
        if (errores.Count > 0) throw new ValidacionCamposException(errores);

        return new DatosGeneracionCommand(
            request.CoordinadorId,
            request.FechaInicio,
            request.FechaFin,
            franjas,
            request.BloqueIds,
            request.CantidadImparticiones,
            request.Proporciones.Teoria,
            request.Proporciones.Practica,
            request.Proporciones.Laboratorio,
            request.CoberturaMinima,
            request.NivelComplejidad);
    }

    private static bool TryHora(string? texto, out TimeOnly hora) =>
        TimeOnly.TryParseExact(texto, FormatosHora, CultureInfo.InvariantCulture, DateTimeStyles.None, out hora);
}
