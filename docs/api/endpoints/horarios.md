# Horarios

**Requisitos relacionados:** RF12–RF17. La creación, regeneración y corrección están en [Generación de horarios](generacion-horarios.md); este documento describe la consulta y las reglas de las imparticiones completas (M6-07, #88).
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).

Se requiere sesión. El jefe consulta todos los horarios; el coordinador consulta únicamente los de programas que atiende, incluidos los creados por otros coordinadores. El listado se filtra antes de paginar y una consulta directa fuera del alcance responde `403`. La consulta de horarios asignados a estudiantes se implementará con #96.

## Alcance

El horario registra programa, periodo académico, coordinador creador, autorización utilizada, fecha de creación, estado `GENERADO` y, cuando se generó con M6, los criterios de generación. Cada asociación entre horario y bloque incluye una fecha y, en los horarios generados, hora de inicio, hora de fin, aula y el periodo de impartición (el periodo académico del horario).

**Desde M6-10 los horarios no se crean manualmente:** `POST /api/horarios` se retiró (responde `405`) y la única forma de crear uno es [`POST /api/horarios/generar`](generacion-horarios.md). Los horarios anteriores creados con el armado manual de M4 pueden seguir existiendo; se identifican porque `parametros` y `resumen` son `null`.

## Endpoints

| Método y ruta | Resultado |
|---|---|
| `GET /api/horarios` | Lista horarios; filtros opcionales `programaId`, `periodoAcademico`, `estado`. |
| `GET /api/horarios/{horarioId}` | Consulta datos del horario, criterios, resumen y las imparticiones. |
| `POST /api/horarios/generar` | Ver [Generación de horarios](generacion-horarios.md). |
| `POST /api/horarios/{horarioId}/regenerar` | Ver [Generación de horarios](generacion-horarios.md). |
| `PUT /api/horarios/{horarioId}/imparticiones` | Ver [Generación de horarios](generacion-horarios.md#corrección). |

Respuesta de consulta:

```json
{
  "id": "uuid",
  "programaId": "uuid",
  "periodoAcademico": "07-09-2026 - 18-12-2026",
  "coordinadorId": "uuid",
  "fechaInicioAutorizacion": "2026-09-07",
  "fechaCreacion": "2026-10-12T14:30:00Z",
  "estado": "generado",
  "revisionOrigenId": null,
  "cantTotalBloques": 10,
  "parametros": {
    "cantidadImparticiones": 10,
    "proporciones": { "teoria": 60, "practica": 40, "laboratorio": 0 },
    "coberturaMinima": 100,
    "nivelComplejidad": "medio"
  },
  "resumen": {
    "imparticiones": 10,
    "bloquesDistintos": 6,
    "porTipo": { "teoria": 6, "practica": 4, "laboratorio": 0 },
    "complejidadPromedio": 2.0,
    "nivelComplejidad": "medio",
    "cobertura": null
  },
  "bloques": [
    {
      "bloqueId": "uuid",
      "descripcion": "Introducción a las bases de datos",
      "asignaturaId": "uuid",
      "tipoActividad": "teoria",
      "nivelComplejidad": "medio",
      "fecha": "2026-09-07",
      "horaInicio": "08:00:00",
      "horaFin": "09:30:00",
      "periodoImp": "07-09-2026 - 18-12-2026",
      "aulaId": "uuid",
      "bloqueActivo": true
    }
  ]
}
```

## Reglas y validaciones

- `periodoAcademico` tiene formato `DD-MM-AAAA - DD-MM-AAAA`, con fechas válidas y límites inclusivos; las fechas de las imparticiones están dentro de ese período.
- Un mismo bloque no puede repetirse para la misma fecha dentro del horario; puede programarse en fechas diferentes.
- Una impartición ocupa el intervalo semiabierto `[horaInicio, horaFin)` de su fecha. No puede solaparse con otra impartición de la misma aula y fecha, de este u otro horario (RF17, RII04), ni con otra del mismo horario aunque use otra aula. Los intervalos contiguos, en los que una termina cuando empieza la otra, sí se permiten.
- `cantTotalBloques` representa imparticiones: si un mismo bloque aparece en varias fechas, cada aparición cuenta. En un horario generado es la cantidad solicitada y persistida.
- `parametros` contiene la cantidad solicitada, proporciones y cobertura (porcentajes enteros) y el nivel de complejidad; es `null` en horarios sin criterios de generación. `resumen` se calcula de las imparticiones; su `cobertura` es siempre `null` en consultas porque la lista de candidatos no se conserva.
- `estado` usa los valores del diseño en camelCase: `generado`, `pendienteValidacion`, `validado`, `enRevision`, `aprobado`, `requiereRegeneracion`, `rechazado` y `cancelado`. Los cambios de estado de la revisión están en [Revisión del jefe y regeneración vinculada](revisiones.md).
- `revisionOrigenId` es la revisión que pidió generar este horario como sustituto de otro; es `null` en los demás.
- `bloqueActivo` muestra el estado actual del bloque sin eliminarlo de horarios anteriores.
- La fecha de creación la determina el servidor en UTC. El estado lo establece el servidor como `GENERADO`.
- La creación de un horario con todas sus imparticiones y su regeneración son atómicas.

## Relación con el esquema normalizado

M4 utiliza la relación ternaria existente `BLOQUE_EN_HORARIO`, con clave `(idHorario, idBloque, fecha)`. La fecha es obligatoria. Un mismo bloque puede aparecer en distintas fechas, pero no se puede repetir la misma combinación de horario, bloque y fecha. No se crea una relación adicional para la composición del horario.

`horaInicio`, `horaFin`, `periodoImp` e `idAula` están todos sin valor o todos informados, con `horaInicio < horaFin` (`CK_BLOQUE_EN_HORARIO_ImparticionCompleta`).

El horario referencia la autorización concreta de `COORDINADOR_EN_PROGRAMA` mediante coordinador, programa y fecha de inicio. La API busca la autorización vigente con permiso `puedeGenerar = true` y conserva la fecha de inicio de esa autorización en el horario.

Los solapamientos se impiden también en PostgreSQL, con dos restricciones de exclusión sobre el intervalo `tsrange(fecha + horaInicio, fecha + horaFin, '[)')` (extensión `btree_gist`):

- `EX_BLOQUE_EN_HORARIO_AulaSinSolapes`: misma aula (RII04).
- `EX_BLOQUE_EN_HORARIO_HorarioSinSolapes`: mismo horario, aunque cambie el aula.

Se mantiene el índice único `UX_BLOQUE_EN_HORARIO_AulaFechaHoraInicio`, que corresponde a la clave alternativa `(idAula, fecha, horaInicio)` del diseño. Las restricciones de exclusión también actúan ante altas simultáneas: la segunda espera a la primera y se rechaza si esta confirma.

## Notas de implementación

- `GET /api/horarios` usa la paginación común y devuelve cada horario con sus bloques, igual que la consulta individual, del más reciente al más antiguo. El filtro `periodoAcademico` compara el texto exacto, sin espacios en los extremos.
- Dentro de un horario, los bloques se devuelven ordenados por fecha, hora de inicio y descripción.
- Los horarios y sus imparticiones se guardan en una sola operación de base de datos; las fechas que aún no existan en `FECHA` se crean en esa misma operación. La regeneración y la corrección bloquean la fila del horario, sustituyen período, criterios e imparticiones en una transacción y, si algo falla, conservan la versión anterior.

## Errores esperados

- `400`: formato inválido en consultas (`estado`, `programaId`, paginación).
- `401`: falta una sesión válida.
- `403`: consulta fuera del alcance del actor.
- `404`: horario inexistente.
