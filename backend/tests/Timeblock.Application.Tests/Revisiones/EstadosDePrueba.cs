using System.Reflection;
using Timeblock.Domain.Horarios;

namespace Timeblock.Application.Tests.Revisiones;

/// <summary>
/// Lleva un horario a un estado cualquiera sin recorrer el flujo, para probar que la revisión
/// rechaza los estados que no admite. Los horarios en <c>EN_REVISION</c> se obtienen con las
/// transiciones reales (<c>EnviarAValidacion</c> y <c>ValidarYEnviarARevision</c>).
/// </summary>
public static class EstadosDePrueba
{
    public static void Forzar(Horario horario, EstadoHorario estado) =>
        typeof(Horario).GetProperty(nameof(Horario.Estado), BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(horario, estado);
}
