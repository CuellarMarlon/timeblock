namespace Timeblock.Domain.Horarios;

/// <summary>
/// Estados del horario. Las transiciones del ciclo de validación y revisión
/// llegan con M6-13 y M6-14; <see cref="Aprobado"/> se reconoce ya porque solo
/// los horarios aprobados se asignan a estudiantes (RF23).
/// </summary>
public enum EstadoHorario
{
    Generado,
    Aprobado,
}
