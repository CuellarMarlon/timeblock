# Validación y estados de horarios

**Tarea:** M6-13 (#94). Las operaciones de escritura requieren sesión de
coordinador; la consulta también admite al jefe de departamento. El actor se
obtiene de la sesión; el cliente no selecciona quién actúa.

| Operación | Resultado |
| --- | --- |
| `POST /api/horarios/{id}/enviar-validacion` | El creador que atiende el programa envía un horario completo de `generado` a `pendienteValidacion`; responde `204`. |
| `POST /api/horarios/{id}/devolver-correccion` | El creador devuelve uno pendiente a `generado`, sin registrar validación; responde `204`. |
| `POST /api/horarios/{id}/cancelar` | El creador cancela un horario generado o pendiente; responde `204`. |
| `POST /api/horarios/{id}/validar` | Un coordinador con autorización vigente y permiso de validar registra la validación y pasa el horario pendiente a `enRevision`; responde `200`. |
| `GET /api/horarios/{id}/validacion` | Consulta la validación registrada. Pueden consultarla el jefe o un coordinador que atienda el programa; responde `200` o `404` si no existe. |

La solicitud de validación recibe, por ejemplo, `{"observaciones":"Revisado"}`;
las observaciones pueden ser `null`. La respuesta incluye `id`, `horarioId`,
`programaId`, `coordinadorId`, `fechaInicioAutorizacion`, `fechaValidacion`
y `observaciones`. La fecha es un instante UTC; se conserva la autorización
concreta que estaba vigente ese día, con extremos inclusivos.

La autorización y el horario se bloquean durante la validación, que registra
todo y cambia el estado en una transacción. PostgreSQL impide borrar la
autorización referenciada o cambiarla de forma que invalide una validación
histórica. Los cambios de permisos del período siguiente no modifican el
historial. También impide modificar la programación o los criterios mientras
el horario no esté en `GENERADO`.

Al enviar a validación se comprueba que haya imparticiones completas dentro del
período y, cuando existen, que se respeten los parámetros guardados. La
selección original de candidatos no se conserva y la cobertura original no se
recalcula. El paso de `validado` a `enRevision` es automático y se guarda como
un único resultado transaccional.

Errores habituales: `400` por identificador o cuerpo inválido, `401` sin
sesión, `403` por rol, autor o autorización insuficiente, `404` si el horario
no existe y `409` si su estado, programación o versión no permiten la operación.
Las pantallas específicas de este flujo se desarrollan en #97.
