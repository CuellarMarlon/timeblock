# Solicitudes de cambio de horario

**Requisitos relacionados:** RF30, RF31, RF34, RI28, RI29 y RII06 (M6-19, #100). La gestión y resolución por los coordinadores (RF32, RF33, RI30, RI31, RII07) corresponde a M6-20 (#101).
**Convenciones comunes:** [Contrato de la API](../contrato-api.md). **Acuerdos:** [Identidad y permisos](../../reglas/identidad-y-permisos-m6.md#solicitudes-de-cambio).

Un estudiante pide cambiar uno de sus horarios asignados. La solicitud se guarda en `SOLICITUD_CAMBIO` (§7.2.20) con la fecha, el motivo, el horario original y, si lo pide, un coordinador adicional de apoyo. Los datos de resolución (fecha, resultado, resolutor y horario nuevo) quedan vacíos hasta que M6-20 la resuelva o cancele.

## Estados

`estado` usa los valores del dominio `estadoSolicitud` (§7.1), en camelCase:

| Valor        | En la base    | Significado                                       |
| ------------ | ------------- | ------------------------------------------------- |
| `pendiente`  | `PENDIENTE`   | Recién creada. Es el único estado inicial.        |
| `enRevision` | `EN_REVISION` | Un coordinador la está gestionando (M6-20).       |
| `aprobada`   | `APROBADA`    | Resuelta con cambio de horario (M6-20).           |
| `rechazada`  | `RECHAZADA`   | Resuelta sin cambio (M6-20).                      |
| `cancelada`  | `CANCELADA`   | Cancelada por el estudiante o un coordinador (M6-20). |

Pendiente y en revisión son los estados **activos**. Una solicitud en revisión no vuelve a pendiente, y una concluida (aprobada, rechazada o cancelada) ya no cambia.

## Endpoints

| Método y ruta                                        | Resultado                                                                        |
| ---------------------------------------------------- | -------------------------------------------------------------------------------- |
| `POST /api/solicitudes-cambio`                       | Crea una solicitud del estudiante de la sesión. Responde `201` con `Location`.   |
| `GET /api/solicitudes-cambio`                        | Lista las solicitudes propias; filtros opcionales `estado` y `horarioOriginalId`. |
| `GET /api/solicitudes-cambio/{solicitudId}`          | Consulta el estado y el resultado de una solicitud propia.                       |
| `PUT /api/solicitudes-cambio/{solicitudId}/apoyo`    | Elige, añade o cambia el coordinador de apoyo de una solicitud activa.           |
| `GET /api/horarios/{horarioId}/coordinadores-apoyo`  | Lista los coordinadores que pueden dar apoyo en una solicitud sobre ese horario. |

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

Crear, consultar y cambiar el apoyo devuelven la solicitud. Los listados devuelven el mismo objeto con la paginación común, de la más reciente a la más antigua:

```json
{
  "id": "uuid",
  "estudianteId": "uuid",
  "horarioOriginalId": "uuid",
  "programaId": "uuid",
  "periodoAcademico": "2026-2027",
  "fechaSolicitud": "2026-11-02T09:30:00Z",
  "estado": "pendiente",
  "motivo": "Choque con el horario de trabajo.",
  "coordinadorApoyo": { "id": "uuid", "nombre": "Ana Pérez" },
  "fechaResolucion": null,
  "resultado": null,
  "horarioNuevoId": null,
  "coordinadorResolutorId": null
}
```

`coordinadorApoyo` es `null` mientras no se elija.

Coordinadores de apoyo:

```json
[
  { "id": "uuid", "nombre": "Ana Pérez", "especialidad": "Matemática" }
]
```

Solo incluye los datos necesarios para identificarlos, sin acceso al directorio de personas ni a sus cuentas. Son los coordinadores activos con una autorización vigente hoy para el programa del horario, con cualquier permiso, salvo el coordinador asignado al estudiante. Se ordenan por nombre.

## Permisos

Todas las rutas exigen sesión (`401`) y el perfil de estudiante (`403` para los demás perfiles), como se acordó en [identidad y permisos](../../reglas/identidad-y-permisos-m6.md#solicitudes-de-cambio).

- El estudiante es siempre la persona de la sesión. Un `estudianteId` en el cuerpo se ignora.
- Consultar o cambiar el apoyo de una solicitud de otro estudiante responde `403`. Una solicitud inexistente responde `404`.
- El listado solo devuelve solicitudes propias, también al filtrar por horario.
- Los coordinadores de apoyo de un horario solo los consulta un estudiante que lo tiene asignado ahora (`403` en otro caso).
- El administrador, los coordinadores y los jefes no usan estas rutas. La bandeja de los coordinadores habilitados llega con M6-20.

## Reglas y validaciones

- `horarioOriginalId` debe ser un UUID válido y `motivo` es obligatorio, de hasta 2000 caracteres; se guarda sin espacios al inicio ni al final (`400`).
- El horario y el estudiante deben existir (`404`).
- **RII06:** el estudiante debe tener el horario asignado en el instante de la solicitud (`409`). Se exige una asignación vigente en ese instante, no solo en algún momento del día: una asignación cerrada antes de solicitar no basta, porque el cambio aprobado en M6-20 cierra la asignación abierta.
- No puede haber dos solicitudes activas del mismo estudiante para el mismo horario original (`409`). Tras una cancelada, rechazada o aprobada puede presentar otra si sigue teniendo el horario asignado. Las solicitudes sobre otros horarios, o de otros estudiantes sobre el mismo horario, no se consideran.
- **Apoyo (RF31):** el coordinador debe existir y estar activo (`404`), ser distinto del coordinador asignado al estudiante y atender hoy el programa del horario original (`409`).
- El apoyo solo se cambia mientras la solicitud esté pendiente o en revisión (`409`). Así el estudiante puede continuar si un coordinador deja de estar autorizado.
- Cerrar la asignación después de presentar la solicitud no la invalida: RII06 se comprueba en la fecha de solicitud.

## Protección en PostgreSQL

La migración `SolicitudesCambio` aplica las reglas aunque la operación no pase por la API, y también ante solicitudes simultáneas.

**Restricciones de la tabla:**

- `CK_SOLICITUD_CAMBIO_Estado` y `CK_SOLICITUD_CAMBIO_Motivo`: dominio del estado y motivo no vacío de hasta 2000 caracteres.
- `CK_SOLICITUD_CAMBIO_Resolucion`: una solicitud activa no tiene fecha de resolución, resultado, resolutor ni horario nuevo; una concluida tiene fecha de resolución, igual o posterior a la de solicitud (§7.2.20).
- `CK_SOLICITUD_CAMBIO_Resuelta`: aprobada o rechazada exige resultado y resolutor.
- `CK_SOLICITUD_CAMBIO_HorarioNuevo`: solo una aprobada tiene horario nuevo, distinto del original.
- `UX_SOLICITUD_CAMBIO_Activa`: índice único parcial sobre `(idEstudiante, idHorarioOriginal)` para los estados activos. Dos altas simultáneas para el mismo horario se resuelven así: la segunda espera y falla si la primera confirma.
- Claves foráneas a `ESTUDIANTE`, `HORARIO` (original y nuevo) y `COORDINADOR` (apoyo y resolutor), con borrado restringido.

**Trigger `TR_SOLICITUD_CAMBIO_Reglas`:**

- **Al insertar:** exige el estado `PENDIENTE` y comprueba RII06 con `FOR SHARE` sobre la asignación vigente en `fechaSolicitud`. Si el cierre de esa asignación confirma antes, la solicitud se rechaza; si la solicitud va antes, el cierre espera a que termine.
- **Al modificar:** impide cambiar estudiante, horario original, fecha o motivo; rechaza cualquier cambio de una solicitud concluida y el paso de en revisión a pendiente.
- **Apoyo:** al fijarlo o cambiarlo, exige que no sea el coordinador asignado y que tenga una autorización vigente hoy (UTC) para el programa del horario, tomada con `FOR SHARE`.

Los mensajes de error empiezan por `RII06:` o `SOLICITUD_CAMBIO:`. La API los traduce a `409`.

## Errores esperados

- `400`: UUID vacío o mal formado, motivo ausente, vacío o demasiado largo, `coordinadorApoyoId` ausente al cambiar el apoyo, `estado` desconocido o paginación inválida.
- `401`: falta una sesión válida.
- `403`: el perfil no es de estudiante, la solicitud es de otro estudiante o el horario no está asignado al estudiante al consultar los coordinadores de apoyo.
- `404`: horario, estudiante, coordinador de apoyo o solicitud inexistente.
- `409`: RII06, otra solicitud activa para el mismo horario, apoyo no válido o solicitud ya concluida al cambiar el apoyo.
