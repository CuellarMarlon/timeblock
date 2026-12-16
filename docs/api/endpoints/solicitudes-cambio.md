# Solicitudes de cambio de horario

**Requisitos relacionados:** RF30–RF34, RI28–RI31 y RII06–RII08. La creación y la consulta por el estudiante corresponden a M6-19 (#100); la gestión, la resolución y la cancelación, a M6-20 (#101).
**Convenciones comunes:** [Contrato de la API](../contrato-api.md). **Acuerdos:** [Identidad y permisos](../../reglas/identidad-y-permisos-m6.md#solicitudes-de-cambio).

Un estudiante pide cambiar uno de sus horarios asignados. La solicitud se guarda en `SOLICITUD_CAMBIO` (§7.2.20) con la fecha, el motivo, el horario original y, si el estudiante lo pide, un coordinador adicional de apoyo. Al concluir se registran la fecha de resolución, el resultado y el coordinador que la resolvió. Si se aprueba, también se guarda el horario resultante y se actualizan las asignaciones (RF32, RF33, RI30, RI31).

## Estados

`estado` usa los valores del dominio `estadoSolicitud` (§7.1), en camelCase:

| Valor        | En la base    | Significado                                                 |
| ------------ | ------------- | ----------------------------------------------------------- |
| `pendiente`  | `PENDIENTE`   | Recién creada. Es el único estado inicial.                  |
| `enRevision` | `EN_REVISION` | Un coordinador habilitado la está gestionando.              |
| `aprobada`   | `APROBADA`    | Resuelta con cambio al horario nuevo.                       |
| `rechazada`  | `RECHAZADA`   | Resuelta sin cambio; el resultado explica el motivo.        |
| `cancelada`  | `CANCELADA`   | Cancelada por el estudiante o por un coordinador habilitado. |

Pendiente y en revisión son los estados **activos**. Una solicitud pendiente puede pasar a en revisión o concluir directamente. Una en revisión no vuelve a pendiente, y una concluida (aprobada, rechazada o cancelada) ya no cambia.

## Endpoints

| Método y ruta                                            | Quién                    | Resultado                                                                         |
| -------------------------------------------------------- | ------------------------ | --------------------------------------------------------------------------------- |
| `POST /api/solicitudes-cambio`                           | Estudiante               | Crea una solicitud propia. Responde `201` con `Location`.                         |
| `GET /api/solicitudes-cambio`                            | Estudiante               | Lista las solicitudes propias; filtros opcionales `estado` y `horarioOriginalId`. |
| `GET /api/solicitudes-cambio/bandeja`                    | Coordinador              | Lista las solicitudes que puede gestionar; mismos filtros.                        |
| `GET /api/solicitudes-cambio/{solicitudId}`              | Estudiante y coordinador | Consulta el estado y el resultado.                                                |
| `PUT /api/solicitudes-cambio/{solicitudId}/apoyo`        | Estudiante               | Elige, añade o cambia el coordinador de apoyo de una solicitud activa.            |
| `GET /api/horarios/{horarioId}/coordinadores-apoyo`      | Estudiante               | Lista los coordinadores que pueden dar apoyo en una solicitud sobre ese horario.  |
| `POST /api/solicitudes-cambio/{solicitudId}/revision`    | Coordinador              | Pasa una solicitud pendiente a en revisión.                                       |
| `POST /api/solicitudes-cambio/{solicitudId}/aprobacion`  | Coordinador              | Aprueba el cambio y actualiza las asignaciones (RII07).                           |
| `POST /api/solicitudes-cambio/{solicitudId}/rechazo`     | Coordinador              | Rechaza la solicitud.                                                             |
| `POST /api/solicitudes-cambio/{solicitudId}/cancelacion` | Estudiante y coordinador | Cancela una solicitud activa.                                                     |

Crear:

```json
{
  "horarioOriginalId": "uuid",
  "motivo": "Choque con el horario de trabajo.",
  "coordinadorApoyoId": "uuid"
}
```

`coordinadorApoyoId` es opcional: el apoyo puede elegirse después. El estudiante y la fecha no se envían; los fija el servidor con la sesión y su reloj.

Cambiar el apoyo:

```json
{ "coordinadorApoyoId": "uuid" }
```

Aprobar (`resultado` es opcional; sin él se guarda «Cambio de horario aprobado.»):

```json
{ "horarioNuevoId": "uuid", "resultado": "Pasa al grupo de la tarde." }
```

Rechazar (`resultado` obligatorio):

```json
{ "resultado": "No hay plazas en otro grupo del programa." }
```

Cancelar (el cuerpo es opcional para el estudiante; el coordinador debe indicar el motivo):

```json
{ "motivo": "El estudiante se dio de baja del grupo." }
```

El coordinador que actúa, el estudiante que cancela y las fechas de resolución salen de la sesión y del reloj del servidor. Para elegir el horario nuevo, el coordinador puede usar `GET /api/horarios?programaId=…&periodoAcademico=…&estado=aprobado`.

Todas las operaciones devuelven la solicitud. Los listados devuelven el mismo objeto con la paginación común, de la más reciente a la más antigua:

```json
{
  "id": "uuid",
  "estudianteId": "uuid",
  "nombreEstudiante": "Luis Gómez",
  "horarioOriginalId": "uuid",
  "programaId": "uuid",
  "periodoAcademico": "2026-2027",
  "fechaSolicitud": "2026-11-02T09:30:00Z",
  "estado": "aprobada",
  "motivo": "Choque con el horario de trabajo.",
  "coordinadorApoyo": { "id": "uuid", "nombre": "Ana Pérez" },
  "fechaResolucion": "2026-11-03T12:00:00Z",
  "resultado": "Pasa al grupo de la tarde.",
  "horarioNuevoId": "uuid",
  "coordinadorResolutorId": "uuid"
}
```

`coordinadorApoyo` es `null` mientras no se elija. Mientras la solicitud está activa, `fechaResolucion`, `resultado`, `horarioNuevoId` y `coordinadorResolutorId` son `null`. En una cancelada, `resultado` es el motivo de la cancelación (puede ser `null` si cancela el estudiante sin indicarlo) y `coordinadorResolutorId` es el coordinador que canceló, o `null` si canceló el estudiante.

Coordinadores de apoyo:

```json
[
  { "id": "uuid", "nombre": "Ana Pérez", "especialidad": "Matemática" }
]
```

La respuesta solo incluye los datos necesarios para identificar a cada coordinador, sin acceso al directorio de personas ni a sus cuentas. Aparecen los coordinadores activos que tienen hoy una autorización vigente para el programa del horario, con cualquier permiso, salvo el coordinador asignado al estudiante. Se ordenan por nombre.

## Permisos

Todas las rutas exigen una sesión válida (`401`) y el perfil indicado en la tabla (`403` para los demás perfiles), como se acordó en [identidad y permisos](../../reglas/identidad-y-permisos-m6.md#solicitudes-de-cambio).

- La persona que actúa es siempre la de la sesión. Un `estudianteId` o `coordinadorId` en el cuerpo se ignora.
- **Estudiante:**
  - Solo consulta, cancela o cambia el apoyo de sus propias solicitudes (`403` para las de otro estudiante). El listado solo devuelve las propias, también al filtrar por horario.
  - Consulta los coordinadores de apoyo de un horario solo si lo tiene asignado en ese momento (`403` en otro caso).
- **Coordinador habilitado:** es el coordinador asignado al estudiante o el coordinador de apoyo de la solicitud, siempre que tenga hoy una autorización vigente para el programa del horario original, con cualquier permiso. Solo él consulta, gestiona, resuelve o cancela la solicitud (`403` en otro caso). Si cambia el apoyo, el anterior deja de estar habilitado.
- La bandeja muestra a cada coordinador las solicitudes de sus estudiantes asignados y aquellas en las que es el apoyo, solo de los programas que atiende hoy.
- Una solicitud inexistente responde `404`.
- El administrador y el jefe de departamento no usan estas rutas por esos perfiles.

## Reglas y validaciones

**Crear y elegir apoyo (M6-19):**

- `horarioOriginalId` debe ser un UUID válido y `motivo` es obligatorio, de hasta 2000 caracteres. Se guarda sin espacios al inicio ni al final (`400`).
- El horario y el estudiante deben existir (`404`).
- **RII06:** el estudiante debe tener el horario asignado en el instante de la solicitud (`409`). No basta con haberlo tenido en algún momento del día: una asignación cerrada antes de solicitar no sirve, porque al aprobar el cambio hay que cerrar la asignación que sigue abierta.
- No puede haber dos solicitudes activas del mismo estudiante para el mismo horario original (`409`). Tras una cancelada, rechazada o aprobada puede presentar otra si sigue teniendo el horario asignado. Las solicitudes sobre otros horarios, o de otros estudiantes sobre el mismo horario, no cuentan.
- **Apoyo (RF31):**
  - El coordinador de apoyo debe existir y estar activo (`404`).
  - Debe ser distinto del coordinador asignado al estudiante y atender hoy el programa del horario original (`409`).
  - Solo se cambia mientras la solicitud esté pendiente o en revisión (`409`). Así el estudiante puede continuar si un coordinador deja de estar autorizado.
- Cerrar la asignación después de presentar la solicitud no invalida la solicitud, porque RII06 se comprueba en la fecha de solicitud. En cambio, impide aprobarla (ver abajo).

**Gestionar y resolver (M6-20):**

- Solo pueden resolverse, cancelarse o pasar a revisión las solicitudes activas (`409`). Poner en revisión exige que esté pendiente.
- **Aprobar (RF33, RII07):**
  - `horarioNuevoId` es obligatorio y distinto del original (`400`) y debe existir (`404`).
  - El horario nuevo debe ser del mismo programa y período académico que el original y estar aprobado (`409`).
  - El estudiante debe seguir teniendo abierta la asignación al horario original (`409`).
  - En una sola transacción se cierra esa asignación, se crea la del horario nuevo y se marca la solicitud como aprobada, todo con el mismo instante. Como la vigencia es semiabierta, las dos asignaciones no se solapan.
  - La asignación nueva pasa por las comprobaciones de [asignaciones](asignaciones.md): estado aprobado, matrícula, RII08 y que no tenga ya ese horario (`409`). Si alguna falla, no cambia nada.
  - Se conserva la relación entre la solicitud, el horario original y el resultante (RI31).
- **Rechazar:** `resultado` es obligatorio, de hasta 2000 caracteres (`400`). Las asignaciones no cambian.
- **Cancelar:**
  - El estudiante puede indicar un motivo o no; un coordinador debe indicarlo (`400`), y queda registrado como resolutor.
  - El motivo se guarda en `resultado`, con un máximo de 2000 caracteres. Las asignaciones no cambian.

**Decisiones de este contrato** (no las fija el diseño):

- El horario nuevo debe ser del mismo programa y período porque RII08 compara asignaciones dentro de un mismo programa y período, y un cambio sustituye un horario por otro de ese grupo.
- La revisión es opcional y no guarda quién la inició; el diseño solo prevé el coordinador que resuelve.
- El texto por defecto de una aprobación sin resultado cumple que una solicitud aprobada tenga siempre resultado (§7.2.20).

## Protección en PostgreSQL

Las migraciones `SolicitudesCambio` y `ResolucionSolicitudesCambio` aplican las reglas aunque la operación no pase por la API, y también ante operaciones simultáneas.

**Restricciones de la tabla:**

- `CK_SOLICITUD_CAMBIO_Estado` y `CK_SOLICITUD_CAMBIO_Motivo`: dominio del estado y motivo no vacío de hasta 2000 caracteres.
- `CK_SOLICITUD_CAMBIO_Resultado`: si hay resultado, no está vacío y tiene hasta 2000 caracteres.
- `CK_SOLICITUD_CAMBIO_Resolucion`: una solicitud activa no tiene fecha de resolución, resultado, resolutor ni horario nuevo. Una concluida tiene fecha de resolución, igual o posterior a la de solicitud (§7.2.20).
- `CK_SOLICITUD_CAMBIO_Resuelta`: aprobada o rechazada exige resultado y resolutor.
- `CK_SOLICITUD_CAMBIO_HorarioNuevo`: solo una aprobada tiene horario nuevo, distinto del original.
- `UX_SOLICITUD_CAMBIO_Activa`: índice único parcial sobre `(idEstudiante, idHorarioOriginal)` para los estados activos. Si llegan dos altas simultáneas para el mismo horario, la segunda espera y falla si la primera confirma.
- Claves foráneas a `ESTUDIANTE`, `HORARIO` (original y nuevo) y `COORDINADOR` (apoyo y resolutor), con borrado restringido.

**Trigger `TR_SOLICITUD_CAMBIO_Reglas`:**

- **Al insertar:** exige el estado `PENDIENTE` y comprueba RII06 con `FOR SHARE` sobre la asignación vigente en `fechaSolicitud`. Si el cierre de esa asignación confirma antes, la solicitud se rechaza; si la solicitud va antes, el cierre espera a que termine.
- **Al modificar:** impide cambiar estudiante, horario original, fecha o motivo. Rechaza cualquier cambio de una solicitud concluida y el paso de en revisión a pendiente.
- **Apoyo:** al fijarlo o cambiarlo, exige que no sea el coordinador asignado y que tenga hoy (UTC) una autorización vigente para el programa del horario, tomada con `FOR SHARE`.

**Trigger `TR_SOLICITUD_CAMBIO_Resolucion`** (al pasar a aprobada, rechazada o cancelada; se ejecuta después del anterior):

- **Resolutor:**
  - Si hay resolutor, debe ser el coordinador asignado al estudiante o el apoyo de la solicitud.
  - Debe tener hoy una autorización vigente para el programa del horario original, tomada con `FOR SHARE` para que no pueda retirarse mientras resuelve.
  - Si cancela un coordinador, el motivo es obligatorio.
- **RII07:**
  - Al aprobar, el horario nuevo debe ser del mismo programa y período.
  - La asignación al horario original debe estar cerrada en `fechaResolucion`.
  - Debe existir la asignación abierta al horario nuevo desde ese mismo instante. La aplicación escribe ambas antes, en la misma transacción, y `TR_HORARIO_ESTUDIANTE_Asignacion` comprueba RII08 al crear la nueva.

**Operaciones simultáneas:**

- La revisión, la aprobación, el rechazo, la cancelación y el cambio de apoyo bloquean primero la fila de la solicitud (`FOR UPDATE`) dentro de su transacción. Por eso se aplican de una en una, y la segunda ve el estado que dejó la primera: una solicitud ya cancelada no puede aprobarse, y una aprobada no puede cancelarse (`409`).
- Aunque se modifique la fila sin ese bloqueo, el trigger rechaza cualquier cambio de una solicitud ya concluida.
- Si algo falla a mitad de la aprobación, la transacción se deshace: la asignación original sigue abierta y la solicitud sigue activa.

Los mensajes de error empiezan por `RII06:`, `RII07:`, `RII08:`, `ASIGNACION_HORARIO:` o `SOLICITUD_CAMBIO:`. La API los traduce a `409`.

## Errores esperados

- `400`:
  - Datos mal formados: UUID vacío o mal formado, `estado` desconocido o paginación inválida.
  - Motivo de la solicitud ausente, vacío o demasiado largo.
  - `coordinadorApoyoId` ausente al cambiar el apoyo.
  - `horarioNuevoId` ausente o igual al original.
  - Resultado del rechazo ausente, o motivo de cancelación ausente si cancela un coordinador.
  - Resultado o motivo de más de 2000 caracteres.
- `401`: falta una sesión válida.
- `403`:
  - El perfil no corresponde a la ruta.
  - La solicitud es de otro estudiante, o el coordinador no está habilitado para ella.
  - El horario no está asignado al estudiante al consultar los coordinadores de apoyo.
- `404`: horario original o nuevo, estudiante, coordinador de apoyo o solicitud inexistente.
- `409`:
  - Al crear: RII06, otra solicitud activa para el mismo horario o apoyo no válido.
  - Solicitud ya concluida, o ya en revisión al ponerla en revisión.
  - Al aprobar: horario nuevo de otro programa o período, o no aprobado; asignación original ya cerrada; o RII08 y demás reglas de la asignación nueva.
