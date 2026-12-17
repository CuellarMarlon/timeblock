# Asignaciones de horarios

**Requisitos relacionados:** RF23–RF25, RI21–RI22 y RII08.
**Convenciones comunes:** [Contrato de la API](../contrato-api.md). **Reglas:** [Reglas de horarios](../../reglas/reglas-negocio-m6.md#4-asignación-a-estudiantes).

Una asignación relaciona un estudiante con un horario durante una vigencia. Se guarda en `HORARIO_ESTUDIANTE` (§7.2.16) con la clave `(idEstudiante, idHorario, fechaAsignacion)`. Las asignaciones cerradas se conservan: forman el historial de RI21.

## Endpoints

| Método y ruta                                                       | Resultado                                                                        |
| ------------------------------------------------------------------- | -------------------------------------------------------------------------------- |
| `POST /api/horarios/{horarioId}/asignaciones`                       | Asigna el horario a uno o varios estudiantes e informa el resultado de cada uno. |
| `POST /api/horarios/{horarioId}/asignaciones/{estudianteId}/cierre` | Cierra la asignación abierta del estudiante a ese horario.                       |
| `GET /api/horarios/{horarioId}/asignaciones`                        | Lista las asignaciones del horario; filtro opcional `vigentes`.                  |
| `GET /api/estudiantes/{estudianteId}/asignaciones`                  | Lista el historial de asignaciones del estudiante; filtro opcional `vigentes`.   |

Asignar:

```json
{
  "coordinadorId": "uuid",
  "estudiantesIds": ["uuid", "uuid"]
}
```

Respuesta `200 OK`, también si algún estudiante se rechaza:

```json
{
  "asignados": 1,
  "rechazados": 1,
  "resultados": [
    {
      "estudianteId": "uuid",
      "asignado": true,
      "fechaAsignacion": "2026-11-02T09:30:00Z",
      "motivo": null
    },
    {
      "estudianteId": "uuid",
      "asignado": false,
      "fechaAsignacion": null,
      "motivo": "El estudiante no está matriculado en el programa del horario."
    }
  ]
}
```

Cerrar (`200 OK`) devuelve la asignación. Los listados devuelven el mismo objeto con la paginación común:

```json
{
  "estudianteId": "uuid",
  "horarioId": "uuid",
  "programaId": "uuid",
  "programaNombre": "Nombre del programa",
  "periodoAcademico": "2026-2027",
  "fechaAsignacion": "2026-11-02T09:30:00Z",
  "fechaFinAsignacion": "2026-11-05T09:30:00Z",
  "vigente": false
}
```

En los listados `programaNombre` identifica el programa del horario. La respuesta
de cierre puede devolverlo como `null`, porque no necesita consultar el catálogo.

### Detalle del horario propio

`GET /api/mis-horarios/{horarioId}` permite al estudiante autenticado consultar
un horario que figura en su historial de asignaciones, incluidas las cerradas.
La identidad se obtiene de la sesión: si no existe asignación propia responde
`403` antes de leer el horario. Sin sesión responde `401`; otros perfiles no
acceden a esta ruta. La respuesta incluye nombre y período del programa, y las
clases con asignatura, bloque, fecha, horas, aula y edificio; no incluye otros
estudiantes ni asistencia. Un horario histórico sin clases devuelve una lista
vacía. El listado y el detalle son independientes de la matrícula actual.

## Vigencia

- La vigencia es el intervalo semiabierto `[fechaAsignacion, fechaFinAsignacion)`, en UTC. Sin `fechaFinAsignacion`, la asignación sigue abierta.
- El servidor fija las dos fechas con su reloj: la de asignación al asignar y la de fin al cerrar. El cliente no las envía.
- Cerrar una asignación y crear otra en el mismo instante no se solapa. Así se cambia de horario, como pide RII07 para las solicitudes de cambio aprobadas (véase [Solicitudes de cambio](solicitudes-cambio.md#reglas-y-validaciones)).
- `vigente` y el filtro `vigentes` se calculan con el instante actual del servidor. `vigentes=false` devuelve las cerradas.
- **Vigencia en una fecha** (para RII05): una asignación está vigente en una fecha si su vigencia comprende algún instante de ese día UTC. El día de un cambio están vigentes la asignación anterior y la nueva.
- **RII06** se comprueba con el instante de la solicitud, no con el día: véase [Solicitudes de cambio](solicitudes-cambio.md#reglas-y-validaciones).

## Permisos

Todas las rutas exigen sesión (`401`), como se define en [identidad y permisos](../../reglas/identidad-y-permisos-m6.md).

- **Asignar y cerrar:** solo un coordinador, y `coordinadorId` debe ser la persona de la sesión (`403`). La identidad se comprueba antes de validar el resto de la solicitud.
- **Listar por horario:** solo un coordinador que atienda hoy el programa del horario (`403`). Un horario inexistente responde `404`.
- **Listar por estudiante:**
  - el estudiante consulta todo su historial;
  - un coordinador consulta el de estudiantes matriculados en algún programa que atienda hoy, y solo ve las asignaciones a horarios de esos programas;
  - cualquier otro caso responde `403`.
- El administrador no asigna ni consulta asignaciones.

## Reglas y validaciones

- El horario y el coordinador deben existir (`404`). El coordinador debe tener hoy una autorización vigente para el programa del horario, con cualquier permiso (`403`).
- Solo se asignan horarios `APROBADO` (`409`). Un horario llega a ese estado tras la validación del coordinador (M6-13) y la revisión aprobada del jefe de departamento (M6-14).
- `estudiantesIds` debe contener al menos un UUID válido (`400`). Los repetidos se tratan una vez y el resultado conserva el orden recibido.
- Cada estudiante se asigna por separado. Se rechaza, con su motivo, si no existe, si no está matriculado en el programa del horario o si ya tiene una asignación vigente que se solape:
  - **al mismo horario:** se rechaza por repetida;
  - **a otro horario del mismo programa y período académico:** se rechaza por RII08.
- Las asignaciones a horarios de otro programa o período no se consideran.
- Solo se cierra una asignación abierta (`404` si no hay). Debe cerrarla un coordinador con autorización vigente para el programa.
- La capacidad de las aulas no limita las asignaciones, como acordó #71.

## Desmatriculación

`DELETE /api/programas/{programaId}/matriculas/{estudianteId}` responde `409` si el estudiante tiene asignaciones activas, abiertas o con fin futuro, a horarios de ese programa. Hay que cerrarlas antes. Las asignaciones cerradas se conservan después de la baja.

## Protección en PostgreSQL

Los triggers de la migración `AsignacionesHorario` aplican las reglas aunque la operación no pase por la API, y también ante solicitudes simultáneas.

`TR_HORARIO_ESTUDIANTE_Asignacion`:

- **Al insertar:** exige que el horario esté `APROBADO` y que el estudiante esté matriculado en su programa.
- **Siempre:** comprueba RII08 y que no se repita la asignación al mismo horario. Además, impide cambiar estudiante, horario o fecha de asignación.
- **Cierre:** una asignación cerrada es inmutable; no puede reabrirse ni cambiar su fecha de fin.
- **Concurrencia:** bloquea la fila del estudiante (`FOR NO KEY UPDATE`), así que sus asignaciones simultáneas se resuelven una tras otra. También toma `FOR KEY SHARE` sobre la matrícula, que choca con su borrado.

`TR_MATRICULA_SinAsignacionesActivas`:

- Rechaza borrar o cambiar una matrícula con asignaciones activas en ese programa.
- Si la asignación confirma primero, la baja se rechaza; si la baja confirma primero, la asignación se rechaza.

Los mensajes de error empiezan por `ASIGNACION_HORARIO:`, `RII08:` o `ASIGNACION_ACTIVA:`. La API los traduce a motivos por estudiante o a `409`.

## Errores esperados

- `400`: UUID vacío o mal formado, `estudiantesIds` ausente o vacío, paginación inválida.
- `401`: falta una sesión válida.
- `403`: el perfil no permite la operación, `coordinadorId` no es la persona de la sesión, o el programa o el estudiante quedan fuera de su alcance.
- `404`: horario, coordinador o estudiante inexistente; al cerrar, sin asignación abierta.
- `409`: horario no aprobado o conflicto al guardar el cierre.
