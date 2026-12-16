# Horarios propios del estudiante: lo que el frontend asume

**Tarea:** M6-16. Complementa [asignaciones.md](endpoints/asignaciones.md) y
[horarios.md](endpoints/horarios.md).

## Qué hace hoy la pantalla

`/mis-horarios` lista las asignaciones del estudiante con
`GET /api/estudiantes/{estudianteId}/asignaciones`: periodo académico, fechas de
asignación y fin, y si está vigente.

## Pendiente del backend

1. **Consulta del horario asignado.** `GET /api/horarios/{horarioId}` está
   definido para jefe y coordinador. Un estudiante debería poder consultar el
   detalle (clases, fechas, horas y aulas) de los horarios que tiene asignados,
   y solo de esos (`403` en los demás).
2. **Nombre del programa.** `AsignacionResponse` solo trae `programaId`, y el
   estudiante no puede consultar el catálogo de programas. Debe incluir
   `programaNombre`.
3. **Sin datos ajenos.** El detalle que ve el estudiante no debe incluir
   listas de otros estudiantes ni asistencia.

Hasta entonces la pantalla no enlaza al detalle del horario.
