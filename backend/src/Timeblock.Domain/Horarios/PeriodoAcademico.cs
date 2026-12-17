using System.Globalization;
using Timeblock.Domain.Common;

namespace Timeblock.Domain.Horarios;

/// <summary>Intervalo de fechas inclusivo del semestre.</summary>
public sealed record PeriodoAcademico
{
    private const string Formato = "dd-MM-yyyy";
    public DateOnly Inicio { get; }
    public DateOnly Fin { get; }

    public PeriodoAcademico(DateOnly inicio, DateOnly fin)
    {
        if (inicio > fin) throw new DomainException("La fecha de inicio debe ser anterior o igual a la fecha de fin.");
        Inicio = inicio;
        Fin = fin;
    }

    public static PeriodoAcademico Parse(string? texto)
    {
        string[] partes = (texto ?? "").Split(" - ", StringSplitOptions.None);
        if (partes.Length != 2 ||
            !DateOnly.TryParseExact(partes[0], Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly inicio) ||
            !DateOnly.TryParseExact(partes[1], Formato, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly fin))
            throw new DomainException("El período debe tener el formato DD-MM-AAAA - DD-MM-AAAA.");
        return new PeriodoAcademico(inicio, fin);
    }

    public bool Contiene(DateOnly fecha) => fecha >= Inicio && fecha <= Fin;

    public override string ToString() => $"{Inicio.ToString(Formato, CultureInfo.InvariantCulture)} - {Fin.ToString(Formato, CultureInfo.InvariantCulture)}";
}
