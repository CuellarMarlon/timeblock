# Generación de horarios

**Requisitos relacionados:** RF12–RF16 (generación automática, parámetros y corrección del horario). Cubre los contratos que necesitan [M6-09 (#90)](https://github.com/CuellarMarlon/timeblock/issues/90), [M6-10 (#91)](https://github.com/CuellarMarlon/timeblock/issues/91) y la pantalla [M6-11 (#92)](https://github.com/CuellarMarlon/timeblock/issues/92).
**Convenciones comunes:** [Contrato de la API](../contrato-api.md). **Reglas de negocio:** [Reglas de horarios para M6](../../reglas/reglas-negocio-m6.md), secciones 1, 2 y 5.

> **Estado: implementado** en M6-09 (#90, generador) y M6-10 (#91, API de generación, corrección y regeneración). El contrato se propuso desde el frontend y backend lo ajustó donde se indica; las diferencias respecto de la propuesta están en [Cambios respecto de la propuesta](#cambios-respecto-de-la-propuesta).

## Alcance

La generación crea un horario completo para un programa y un semestre a partir de los criterios del coordinador. La lista de bloques candidatos y su orden **no se guardan** (regla 2.5): viajan en cada solicitud de generación o regeneración. Se guardan los criterios y las imparticiones resultantes.

El resultado de una generación nunca es parcial: o se crea (o se actualiza) el horario completo, o no cambia nada.

## Endpoints

| Método y ruta | Resultado |
|---|---|
| `POST /api/horarios/generar` | Genera un horario nuevo en estado `generado`. |
| `POST /api/horarios/{horarioId}/regenerar` | Vuelve a generar la programación del mismo horario con nuevos criterios. |
| `PUT /api/horarios/{horarioId}/imparticiones` | Corrige la programación de un horario `generado` sin cambiar sus criterios. |
| `GET /api/horarios` | Igual que en M4; cada horario incluye ahora `parametros` y `resumen`. |
| `GET /api/horarios/{horarioId}` | Igual que en M4; incluye `parametros`, `resumen` y las imparticiones completas. |

`POST /api/horarios` (creación manual de M4) **se retiró**: responde `405`. Los horarios solo se crean con `POST /api/horarios/generar`.

## Solicitud de generación

`POST /api/horarios/generar`

```json
{
  "programaId": "uuid",
  "coordinadorId": "uuid",
  "fechaInicio": "2026-09-07",
  "fechaFin": "2027-01-29",
  "franjas": [
    { "diaSemana": "lunes", "horaInicio": "08:00", "horaFin": "09:30" },
    { "diaSemana": "miercoles", "horaInicio": "10:00", "horaFin": "11:30" }
  ],
  "bloqueIds": ["uuid", "uuid", "uuid"],
  "cantidadImparticiones": 50,
  "proporciones": { "teoria": 50, "practica": 40, "laboratorio": 10 },
  "coberturaMinima": 80,
  "nivelComplejidad": "medio"
}
```

| Campo | Regla |
|---|---|
| `programaId` | UUID de un programa existente. |
| `coordinadorId` | Campo de actor. Con sesión debe coincidir con la persona autenticada; si no coincide, `403`. Sin sesión identifica la atribución funcional, como en M4. |
| `fechaInicio`, `fechaFin` | `YYYY-MM-DD`. `fechaFin` no puede ser anterior a `fechaInicio` y el rango no puede superar 366 días. Con ellas el servidor construye `periodoAcademico` (`DD-MM-AAAA - DD-MM-AAAA`). |
| `franjas` | De 1 a 30 elementos. `diaSemana` es `lunes`, `martes`, `miercoles`, `jueves`, `viernes` o `sabado` (sin tildes). `horaInicio` y `horaFin` usan `HH:mm` (también se acepta `HH:mm:ss`) y se exige `horaInicio < horaFin`. Dos franjas del mismo día no pueden solaparse; las contiguas son válidas. El generador puede usar solo una parte de ellas. |
| `bloqueIds` | De 1 a 200 UUID sin repetir. El **orden del arreglo es el orden de prioridad**: dentro de cada asignatura se respeta el orden relativo en que aparecen sus bloques. Todos deben existir, estar activos y estar asociados al programa. Pueden ser de otros coordinadores. |
| `cantidadImparticiones` | Entero entre 1 y 1000. Cuenta imparticiones, no bloques distintos. |
| `proporciones` | `teoria`, `practica` y `laboratorio`: enteros entre 0 y 100 que suman 100. |
| `coberturaMinima` | Entero entre 0 y 100. |
| `nivelComplejidad` | `bajo`, `medio` o `alto`. |

## Solicitud de regeneración

`POST /api/horarios/{horarioId}/regenerar`

Lleva el mismo cuerpo que la generación **sin `programaId`**: el programa es el del horario. Solo el creador puede regenerar y solo mientras el horario esté en `generado`.

El horario conserva su `id`, creador, autorización y fecha de creación. Si el servidor no encuentra solución, el horario conserva la última programación y los últimos criterios válidos. La actualización de criterios e imparticiones es atómica.

## Respuesta

`201 Created` en la generación y `200 OK` en la regeneración. Es el horario de M4 con tres cambios: las imparticiones llegan completas, y aparecen `parametros` y `resumen`.

```json
{
  "id": "uuid",
  "programaId": "uuid",
  "periodoAcademico": "07-09-2026 - 29-01-2027",
  "coordinadorId": "uuid",
  "fechaInicioAutorizacion": "2026-09-01",
  "fechaCreacion": "2026-09-02T14:30:00Z",
  "estado": "generado",
  "cantTotalBloques": 50,
  "parametros": {
    "cantidadImparticiones": 50,
    "proporciones": { "teoria": 50, "practica": 40, "laboratorio": 10 },
    "coberturaMinima": 80,
    "nivelComplejidad": "medio"
  },
  "resumen": {
    "imparticiones": 50,
    "bloquesDistintos": 18,
    "porTipo": { "teoria": 25, "practica": 20, "laboratorio": 5 },
    "complejidadPromedio": 2.04,
    "nivelComplejidad": "medio",
    "cobertura": [
      {
        "asignaturaId": "uuid",
        "bloquesSeleccionados": 10,
        "bloquesRequeridos": 8,
        "bloquesUtilizados": 9
      }
    ],
    "optimizacionCompleta": false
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
      "periodoImp": "07-09-2026 - 29-01-2027",
      "aulaId": "uuid",
      "bloqueActivo": true
    }
  ]
}
```

- `bloques` son las imparticiones, ordenadas por `fecha` y `horaInicio`. Todas llegan con hora de inicio, hora de fin, período y aula. Cada espacio semanal (mismo día de la semana, hora y aula) mantiene la misma asignatura durante todo el semestre.
- `cantTotalBloques` **cuenta imparticiones** (regla 2.2 y §5 de las reglas de M6): coincide con `parametros.cantidadImparticiones` y con `resumen.imparticiones`. Los bloques distintos están en `resumen.bloquesDistintos`.
- `resumen.porTipo` suma `resumen.imparticiones`. `complejidadPromedio` es el promedio de las imparticiones (bajo = 1, medio = 2, alto = 3), con dos decimales, y `nivelComplejidad` es el nivel en que cae según los umbrales 1,5 y 2,5.
- `resumen.cobertura` solo se informa en la respuesta de generación y regeneración. En las consultas posteriores es `null`, porque la selección completa de candidatos no se conserva y la cobertura no puede comprobarse con datos insuficientes. `bloquesRequeridos` es el redondeo hacia arriba de `bloquesSeleccionados × coberturaMinima / 100`.
- `resumen.optimizacionCompleta` solo aparece al generar o regenerar. Es `true` cuando se comprobó que ninguna otra programación usa más bloques distintos ni cambia menos de tipo de actividad; `false` significa que la programación cumple todas las condiciones obligatorias pero no se probó que sea la mejor (ver [rendimiento](../../rendimiento/generacion-semestral.md)).
- Los horarios creados manualmente en M4 devuelven `parametros` y `resumen` en `null`.

## Corrección

`PUT /api/horarios/{horarioId}/imparticiones`

```json
{
  "imparticiones": [
    { "bloqueId": "uuid", "fecha": "2026-09-07", "horaInicio": "08:00", "horaFin": "09:30", "aulaId": "uuid" }
  ]
}
```

Sustituye **toda** la programación del horario, normalmente a partir de lo que devolvió `GET /api/horarios/{horarioId}` con los bloques modificados. El coordinador autenticado debe ser el creador y su autorización debe seguir vigente. Los criterios (`parametros`) no cambian: para cambiarlos se regenera. Se valida el resultado completo:

- **Cantidad, proporciones y nivel de complejidad** iguales a los criterios guardados.
- **Plantilla semanal:** cada clase cae en un espacio semanal del horario, con su asignatura, hora de fin y aula (solo se pueden sustituir bloques por otros de la **misma asignatura**, o mover clases entre las fechas de su espacio).
- **Orden estricto** por asignatura: las imparticiones de un bloque son consecutivas, sin volver a un bloque anterior. Como la lista de candidatos no se conserva, el orden válido es el que resulte de la corrección.
- **Cobertura:** ninguna asignatura puede usar menos bloques distintos que antes de la corrección.
- **Clave y disponibilidad:** un bloque no se repite en una misma fecha, no hay solapamientos y las aulas no están ocupadas por otros horarios.
- Los bloques deben estar activos y asociados al programa.

Si algo falla, el horario conserva la programación anterior (`409`, `generacion/correccion-invalida`, con `errors` por campo: `cantidadImparticiones`, `proporciones`, `nivelComplejidad`, `franjas`, `bloques`, `orden`, `fecha`, `aulaId`). La respuesta de una corrección válida es el horario, con `cobertura` en `null`.

La API comprueba bajo bloqueo que la programación y los criterios sigan siendo
los mismos que se leyeron al empezar la operación. Si otra corrección o
regeneración los cambió mientras se procesaba la solicitud, responde `409` y
conserva el cambio confirmado; el cliente debe volver a cargar el horario.
Esta comprobación protege operaciones simultáneas durante el procesamiento de
la solicitud; no representa una versión enviada por el navegador al abrir el
formulario.

La pantalla **Corregir horario** permite cambiar varios bloques por otros de
la misma asignatura y mover sus fechas antes de guardar toda la programación.
Se mantienen las horas y aulas de los espacios semanales. El selector de
candidatos de generación permite recorrer todas las páginas y conservar el
orden de los bloques seleccionados.

## Errores

Los errores siguen Problem Details. Los `400` y los `409` de criterios incluyen `errors` con los nombres del cuerpo de la solicitud; los elementos de un arreglo se indican con su posición (`franjas[1].horaFin`, `bloqueIds[3]`).

| Estado | Cuándo |
|---|---|
| `400` | Formato o rangos inválidos de cualquier campo de la tabla anterior, proporciones que no suman 100, franjas solapadas, `bloqueIds` repetidos. |
| `401` | Sin sesión válida (cuando exista la sesión). |
| `403` | El coordinador no tiene autorización vigente con `puedeGenerar = true` para el programa, no es la persona autenticada, o intenta regenerar un horario que no creó. |
| `404` | Programa, coordinador, horario o bloque inexistente. |
| `409` | Los datos son válidos pero la generación no es posible. Se distingue por el campo `type` (ver abajo). |
| `503` | La búsqueda se interrumpió o alcanzó un límite técnico. No afirma que no exista solución. |

Tipos de `409` y `503`, en el campo `type` de Problem Details:

| `type` | Significado |
|---|---|
| `generacion/sin-solucion` | Se comprobó que no existe una programación que cumpla las condiciones: la cantidad no encaja con las fechas y la plantilla, faltan aulas o franjas para las asignaturas, los criterios son incompatibles o la cobertura no puede alcanzarse. Solo se informa cuando el análisis fue exhaustivo. `detail` explica el motivo y `errors` señala los campos implicados (por ejemplo `cantidadImparticiones`, `coberturaMinima`, `franjas`). |
| `generacion/bloque-no-asociado` | Algún bloque no pertenece al programa o está inactivo. `errors` indica `bloqueIds[n]`. |
| `generacion/estado-invalido` | Regeneración o corrección: el horario ya no está en `generado` (o no tiene criterios de generación). |
| `generacion/correccion-invalida` | La programación corregida incumple alguna regla de edición (ver [Corrección](#corrección)). |
| `generacion/busqueda-interrumpida` | Es el `503`: se alcanzó el límite técnico de la búsqueda (2 000 000 nodos o 10 s) o el análisis no cubre por completo la combinación de franjas y aulas. No afirma que no exista solución; se puede reintentar con menos candidatos o criterios más holgados. El horario no cambió. |

## Notas de implementación

- La API valida en este orden: formato (`400`), programa, coordinador, horario y bloques (`404`), autorización y creador (`403`), estado y asociación de bloques (`409`), y por último la búsqueda de la programación (`409` o `503`).
- La autorización se resuelve con la fecha actual del servidor (UTC), como en M4. El horario conserva la fecha de inicio de la autorización usada.
- Las proporciones se convierten en cantidades enteras con el método de partes enteras y mayor parte decimal de la regla 2.2.
- `periodoAcademico` y `periodoImp` usan el formato `DD-MM-AAAA - DD-MM-AAAA`. El filtro `periodoAcademico` de `GET /api/horarios` compara el texto exacto.
- La creación del horario con todas sus imparticiones y la regeneración son operaciones atómicas. Un fallo no deja un horario parcial ni modifica el existente.
- El aula la elige el generador; la capacidad no se usa como límite de estudiantes.

## Cómo decide el generador

Detalle y mediciones en [Generador semestral: diseño y rendimiento](../../rendimiento/generacion-semestral.md). En resumen:

1. Cada aula se evalúa por fecha: una franja puede usar un aula si está libre en alguna fecha del período; las fechas ocupadas por otros horarios quedan como espacios libres de esa semana. Se elige el aula con más fechas libres (empate: menor identificador).
2. Se decide cuántos bloques **distintos** de cada tipo y complejidad usa cada asignatura, maximizándolos (primera preferencia) bajo las proporciones, la cobertura y la complejidad solicitadas; las imparticiones restantes se reparten como repeticiones.
3. Se asignan franjas a asignaturas, se reparten las fechas en el semestre y se ordenan los bloques de cada asignatura en tramos consecutivos. Una búsqueda local reduce los cambios de tipo de actividad en cada espacio semanal (segunda preferencia).
4. Antes de guardar, el resultado se verifica con un validador independiente de la búsqueda (`ValidadorProgramacion`).

## Cambios respecto de la propuesta

- `periodoAcademico` y `periodoImp` usan `DD-MM-AAAA - DD-MM-AAAA`, el formato ya vigente en M4 (la propuesta decía `MM-AAAA`).
- `cantTotalBloques` cuenta imparticiones, como acordaron las reglas de M6 (la propuesta lo dejaba como bloques distintos).
- Se añadió `PUT /api/horarios/{horarioId}/imparticiones` para la corrección y el tipo `generacion/correccion-invalida`.
- Se añadió `resumen.optimizacionCompleta`.
- Las horas de las imparticiones se devuelven como `HH:mm:ss`.

## Pendiente de decidir

- Si el aula necesita un nombre o número además del edificio para distinguir aulas del mismo edificio en la vista semanal.
- La corrección individual (una sola impartición) sin reenviar la programación completa; hoy la corrección es de la programación completa.
- Las reglas de edición por estado (`validado`, `rechazado`, …) llegan con los estados de M6-13.
