# Interfaz de validación, revisión y asignación

**Tarea:** M6-16. Usa los contratos de [validacion-horarios.md](endpoints/validacion-horarios.md),
[revisiones.md](endpoints/revisiones.md) y [asignaciones.md](endpoints/asignaciones.md).

## Pantallas y acciones

- **Detalle del horario** (`/horarios/:id`). Las acciones dependen del perfil, el
  estado y la autoría:
  - coordinador creador: enviar a validación (`generado`), devolver a corrección
    o cancelar (`generado` o `pendienteValidacion`);
  - coordinador: validar un horario `pendienteValidacion`, con observaciones
    opcionales;
  - jefe de departamento: revisar un horario `enRevision` (aprobar o solicitar
    una nueva generación con criterios en texto);
  - coordinador: asignar un horario `aprobado` a estudiantes matriculados y cerrar
    asignaciones; ve el resultado por estudiante.
  - coordinador y jefe ven la validación registrada.
- **Revisiones** (`/revisiones`): trabajo pendiente de regenerar y revisiones. El
  coordinador genera desde ahí el horario sustituto (`/revisiones/:id/regenerar`).
- **Horarios** (`/horarios`): filtro por estado.
- **Mis horarios** (`/mis-horarios`): asignaciones del estudiante.

## Permisos

La interfaz solo refleja los permisos. No puede saber si la autorización del
coordinador está vigente ni si tiene `puedeValidar`: la API decide y sus errores
(`401`, `403`, `409`) se muestran tal cual.

## Límites conocidos

- Las listas de matriculados y de estudiantes se cargan hasta un máximo de 100.
- El estudiante no puede ver el detalle de su horario hasta que el backend lo permita
  (ver [horarios-estudiante-pendiente.md](horarios-estudiante-pendiente.md)).
