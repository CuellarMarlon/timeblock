# Revisión del jefe y regeneración vinculada

> **Estado: implementado** en M6-14 (#95), sobre el flujo de validación de M6-13 (#94): un horario llega a `EN_REVISION` cuando un coordinador autorizado lo valida (ver [Validación de horarios](validacion-horarios.md)).

**Requisitos relacionados:** RF18–RF20, RF22, RI17–RI18. **Reglas:** [Reglas de horarios para M6](../../reglas/reglas-negocio-m6.md), sección 3. **Convenciones comunes:** [Contrato de la API](../contrato-api.md).

## Flujo

```
EN_REVISION ──aprobar──────────────────────────────→ APROBADO
     └──solicitar nueva generación──→ REQUIERE_REGENERACION ──(se genera el sustituto)──→ RECHAZADO
                                                       └─ el sustituto nace en GENERADO y sigue el mismo flujo
```

- Cualquier **jefe de departamento** puede revisar: el diseño no asocia jefes a programas.
- El jefe escribe los **criterios** de la nueva generación en texto libre. El coordinador los interpreta y fija los parámetros del nuevo horario; se conservan los criterios (en la revisión) y los parámetros usados (en el horario nuevo). El sistema no interpreta el texto.
- Un coordinador con `puedeGenerar` vigente para el programa del original genera el sustituto; no tiene que ser quien creó el original.
- **Cada revisión origina como máximo un horario nuevo.** El original pasa a `RECHAZADO` **solo** cuando el sustituto se generó y guardó; si la generación falla por cualquier motivo, el original sigue en `REQUIERE_REGENERACION` y no se crea nada.
- Un horario se revisa **una sola vez**.

## Endpoints

| Método y ruta | Rol | Resultado |
|---|---|---|
| `POST /api/horarios/{horarioId}/revision` | jefe de departamento | Registra la revisión y mueve el horario. `201`. |
| `POST /api/revisiones/{revisionId}/regenerar` | coordinador | Genera el sustituto vinculado y rechaza al original. `201`, devuelve el horario nuevo. |
| `GET /api/revisiones` | jefe, coordinador | Lista revisiones. El coordinador solo ve las de programas que atiende con autorización vigente. |
| `GET /api/revisiones/{revisionId}` | jefe, coordinador | Consulta una revisión (mismo alcance). |

## Revisar

`POST /api/horarios/{horarioId}/revision`

```json
{
  "decision": "solicitarNuevaGeneracion",
  "observaciones": "Hay demasiada teoría en septiembre.",
  "criteriosNuevaGeneracion": "Subir la práctica al 60 % y mantener la cobertura."
}
```

- `decision`: `aprobado` o `solicitarNuevaGeneracion` (dominio `decision` del diseño: `APROBADO`, `SOLICITAR_NUEVA_GENERACION`).
- `observaciones`: opcional, hasta 2000 caracteres.
- `criteriosNuevaGeneracion`: **obligatorio** con `solicitarNuevaGeneracion` y **no admitido** con `aprobado`; hasta 4000 caracteres. Los textos se recortan y los vacíos se guardan como `null`.
- El jefe lo determina la sesión (no se envía). La fecha la fija el servidor en UTC.

Respuesta `201` (`Location` apunta a `GET /api/revisiones/{revisionId}`):

```json
{
  "id": "uuid",
  "horarioId": "uuid",
  "programaId": "uuid",
  "jefeDepartamentoId": "uuid",
  "fechaRevision": "2026-10-12T14:30:00Z",
  "decision": "solicitarNuevaGeneracion",
  "observaciones": "Hay demasiada teoría en septiembre.",
  "criteriosNuevaGeneracion": "Subir la práctica al 60 % y mantener la cobertura.",
  "estadoHorario": "requiereRegeneracion",
  "horarioSustitutoId": null
}
```

La revisión y el cambio de estado son **atómicos**: se bloquea la fila del horario, se comprueba que siga en `EN_REVISION`, se guarda la revisión y se cambia el estado en una transacción. Si dos jefes deciden a la vez, solo una decisión se registra y la otra recibe `409` con `revision/estado-invalido`.

## Generar el sustituto

`POST /api/revisiones/{revisionId}/regenerar`

El cuerpo es el de [`POST /api/horarios/generar`](generacion-horarios.md) sin `programaId` (se usa el del horario original; si se envía, se ignora). `coordinadorId` debe ser el de la sesión. Respuesta `201` con el horario nuevo, en `generado` y con `revisionOrigenId` igual a la revisión.

Se valida primero (revisión, estados, permisos), luego se busca la programación y, solo si existe, se guarda el horario nuevo **y** se pasa el original a `RECHAZADO` en una transacción. Las restricciones, errores de generación (`generacion/sin-solucion`, `generacion/bloque-no-asociado`, `503` de búsqueda interrumpida) y su significado son los de la generación normal.

## Errores

| Estado | Cuándo |
|---|---|
| `400` | Cuerpo mal formado, `decision` no válida, criterios ausentes con `solicitarNuevaGeneracion` o presentes con `aprobado`, textos demasiado largos, datos de generación inválidos. |
| `401` | Falta una sesión válida. |
| `403` | Revisar sin ser jefe de departamento; regenerar sin `puedeGenerar` vigente en el programa o con otro `coordinadorId`; consultar una revisión fuera del alcance del coordinador. |
| `404` | Horario, revisión, programa, coordinador o bloque inexistente. |
| `409` | `type` `revision/estado-invalido`: el horario no está en `EN_REVISION` (o la revisión no solicita nueva generación, o el original ya no está en `REQUIERE_REGENERACION`). `type` `revision/sustituto-existente`: la revisión ya originó su sustituto. Más los `generacion/…` de la generación. |
| `503` | `generacion/busqueda-interrumpida`; el original no cambia. |

## Listado

`GET /api/revisiones?horarioId=&programaId=&decision=&pendienteRegeneracion=&page=&pageSize=`

`pendienteRegeneracion=true` devuelve las revisiones que solicitaron una nueva generación cuyo original sigue en `REQUIERE_REGENERACION`, es decir, el trabajo pendiente de los coordinadores. Orden: más reciente primero. Paginación común.

## Integridad en la base de datos

La migración `Revisiones` crea `REVISION` y la clave foránea `HORARIO.idRevisionOrigen → REVISION`:

- `REVISION(idRevision, fechaRevision, observacionesRevision, decision, criteriosNuevaGeneracion, idJefeDepto, idHorario)` con claves foráneas a `JEFE_DEPTO` y `HORARIO`.
- `CHECK` de `decision` y de coherencia entre decisión y criterios; límites de longitud.
- **Una revisión por horario** (`UX_REVISION_Horario`) y **un sustituto por revisión** (`UX_HORARIO_RevisionOrigen`, parcial).
- Un disparador exige que el horario esté en `EN_REVISION` al insertar la revisión.
- Un disparador sobre `HORARIO` (`TR_HORARIO_ProtegerRevision`, que convive con los de M6-13) ata los estados al registro: `APROBADO` y `REQUIERE_REGENERACION` solo desde `EN_REVISION` y con la revisión correspondiente; `RECHAZADO` solo desde `REQUIERE_REGENERACION` y con el sustituto ya guardado; el sustituto debe ser `GENERADO`, del mismo programa y de una revisión que solicitó nueva generación; `idRevisionOrigen` no cambia; `APROBADO` y `RECHAZADO` no cambian de estado.
- Las revisiones son **inmutables**: no se modifican ni se eliminan.

## Puntos abiertos

- **Aulas del original.** La restricción de aulas de la base no distingue estados, así que un original `RECHAZADO` conserva sus imparticiones y sigue ocupando sus aulas y fechas: el sustituto solo puede usar fechas y aulas libres (hay una prueba que lo documenta). Si el diseño decide que `RECHAZADO` (y `CANCELADO`) liberan aulas, hay que cambiar la restricción y la disponibilidad en conjunto, también para M6-13.
- Los límites de 2000 y 4000 caracteres son una propuesta; el diseño no fija longitudes.
- La pantalla de revisión (M6-16) queda fuera de este issue.
