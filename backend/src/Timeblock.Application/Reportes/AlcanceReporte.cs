namespace Timeblock.Application.Reportes;

/// <summary>
/// Alcance de una consulta de reportes. El jefe consulta todos los programas; el
/// coordinador solo los que atiende con una autorización vigente en
/// <see cref="VigenteEn"/>, aunque sus permisos de generar o validar estén
/// desactivados (el alcance se define por la autorización, no por el permiso).
/// </summary>
public sealed record AlcanceReporte(Guid? CoordinadorId = null, DateOnly? VigenteEn = null)
{
    public static AlcanceReporte Global { get; } = new();

    public bool EsGlobal => CoordinadorId is null;

    /// <summary>
    /// Fecha con la que se comprueba la vigencia de la autorización. Es
    /// obligatoria cuando el alcance está limitado a un coordinador.
    /// </summary>
    public DateOnly FechaVigencia => VigenteEn
        ?? throw new InvalidOperationException("La fecha de vigencia es obligatoria para un alcance de coordinador.");
}
