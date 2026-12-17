# Horarios propios del estudiante

**Tarea:** M6-16. Complementa [asignaciones.md](endpoints/asignaciones.md) y
[horarios.md](endpoints/horarios.md).

## Consulta y detalle

`/mis-horarios` lista las asignaciones del estudiante con
`GET /api/estudiantes/{estudianteId}/asignaciones`: nombre del programa, periodo
académico, fechas de asignación y fin, y si está vigente. Desde cada fila se abre
el detalle de clases mediante `GET /api/mis-horarios/{horarioId}`.

La ruta de detalle comprueba la asignación del estudiante autenticado, incluidas
las asignaciones históricas cerradas, antes de consultar el horario. No expone
listas de estudiantes ni asistencia. El contrato completo está en
[asignaciones.md](endpoints/asignaciones.md).
