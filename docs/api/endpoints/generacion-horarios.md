# Generación de horarios

**Requisitos relacionados:** RF12–RF16 (generación automática, parámetros y corrección del horario). Cubre los contratos que necesitan [M6-09 (#90)](https://github.com/CuellarMarlon/timeblock/issues/90), [M6-10 (#91)](https://github.com/CuellarMarlon/timeblock/issues/91) y la pantalla [M6-11 (#92)](https://github.com/CuellarMarlon/timeblock/issues/92).
**Convenciones comunes:** [Contrato de la API](../contrato-api.md). **Reglas de negocio:** [Reglas de horarios para M6](../../reglas/reglas-negocio-m6.md), secciones 1, 2 y 5.

> **Estado: propuesta.** Este documento lo propone el frontend para que backend y frontend trabajen sobre el mismo contrato. Lo que backend necesite cambiar se ajusta aquí antes de implementarlo.

## Alcance

La generación crea un horario completo para un programa y un semestre a partir de los criterios del coordinador. La lista de bloques candidatos y su orden **no se guardan** (regla 2.5): viajan en cada solicitud de generación o regeneración. Se guardan los criterios y las imparticiones resultantes.

El resultado de una generación nunca es parcial: o se crea (o se actualiza) el horario completo, o no cambia nada.

## Endpoints

| Método y ruta | Resultado |
|---|---|
| `POST /api/horarios/generar` | Genera un horario nuevo en estado `generado`. |
| `POST /api/horarios/{horarioId}/regenerar` | Vuelve a generar la programación del mismo horario con nuevos criterios. |
| `GET /api/horarios` | Igual que en M4; cada horario incluye ahora `parametros` y `resumen`. |
| `GET /api/horarios/{horarioId}` | Igual que en M4; incluye `parametros`, `resumen` y las imparticiones completas. |

`POST /api/horarios` (creación manual de M4) se mantiene hasta que se retire; ya no se usará desde la interfaz una vez exista la generación (regla §5).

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
| `fechaInicio`, `fechaFin` | `YYYY-MM-DD`. `fechaFin` no puede ser anterior a `fechaInicio` y el rango no puede superar 366 días. Con ellas el servidor construye `periodoAcademico` (`MM-AAAA - MM-AAAA`). |
| `franjas` | De 1 a 30 elementos. `diaSemana` es `lunes`, `martes`, `miercoles`, `jueves`, `viernes` o `sabado` (sin tildes). `horaInicio` y `horaFin` usan `HH:mm` y se exige `horaInicio < horaFin`. Dos franjas del mismo día no pueden solaparse; las contiguas son válidas. El generador puede usar solo una parte de ellas. |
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
  "periodoAcademico": "09-2026 - 01-2027",
  "coordinadorId": "uuid",
  "fechaInicioAutorizacion": "2026-09-01",
  "fechaCreacion": "2026-09-02T14:30:00Z",
  "estado": "generado",
  "cantTotalBloques": 18,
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
    ]
  },
  "bloques": [
    {
      "bloqueId": "uuid",
      "descripcion": "Introducción a las bases de datos",
      "asignaturaId": "uuid",
      "tipoActividad": "teoria",
      "nivelComplejidad": "medio",
      "fecha": "2026-09-07",
      "horaInicio": "08:00",
      "horaFin": "09:30",
      "periodoImp": "09-2026 - 01-2027",
      "aulaId": "uuid",
      "bloqueActivo": true
    }
  ]
}
```

- `bloques` son las imparticiones, ordenadas por `fecha` y `horaInicio`. Todas llegan con hora de inicio, hora de fin, período y aula. Cada espacio semanal (mismo día de la semana, hora y aula) mantiene la misma asignatura durante todo el semestre.
- `cantTotalBloques` **conserva el significado de M4: bloques distintos**. La cantidad solicitada se guarda y se informa como `parametros.cantidadImparticiones`, para no reinterpretar `cantTotalBloques` sin avisar (regla 2.2).
- `resumen.porTipo` suma `resumen.imparticiones`. `complejidadPromedio` es el promedio de las imparticiones (bajo = 1, medio = 2, alto = 3), con dos decimales, y `nivelComplejidad` es el nivel en que cae según los umbrales 1,5 y 2,5.
- `resumen.cobertura` solo se informa en la respuesta de generación y regeneración. En las consultas posteriores es `null`, porque la selección completa de candidatos no se conserva y la cobertura no puede comprobarse con datos insuficientes. `bloquesRequeridos` es el redondeo hacia arriba de `bloquesSeleccionados × coberturaMinima / 100`.
- Los horarios creados manualmente en M4 devuelven `parametros` y `resumen` en `null`.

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
| `generacion/sin-solucion` | Se comprobó que no existe una programación que cumpla las condiciones: la cantidad no encaja con las fechas y la plantilla, faltan aulas, los criterios son incompatibles o la cobertura no puede alcanzarse. `detail` explica el motivo y `errors` señala los campos implicados (por ejemplo `cantidadImparticiones`, `coberturaMinima`, `franjas`). |
| `generacion/bloque-no-asociado` | Algún bloque no pertenece al programa o está inactivo. `errors` indica `bloqueIds[n]`. |
| `generacion/estado-invalido` | Solo en la regeneración: el horario ya no está en `generado`. |
| `generacion/busqueda-interrumpida` | Es el `503`. Se puede reintentar; el horario no cambió. |

## Notas de implementación

- La API valida en este orden: formato (`400`), programa, coordinador, horario y bloques (`404`), autorización y creador (`403`), estado y asociación de bloques (`409`), y por último la búsqueda de la programación (`409` o `503`).
- La autorización se resuelve con la fecha actual del servidor (UTC), como en M4. El horario conserva la fecha de inicio de la autorización usada.
- Las proporciones se convierten en cantidades enteras con el método de partes enteras y mayor parte decimal de la regla 2.2.
- `periodoAcademico` y `periodoImp` usan el formato `MM-AAAA - MM-AAAA`. El filtro `periodoAcademico` de `GET /api/horarios` compara el texto exacto.
- La creación del horario con todas sus imparticiones y la regeneración son operaciones atómicas. Un fallo no deja un horario parcial ni modifica el existente.
- El aula la elige el generador; la capacidad no se usa como límite de estudiantes.

## Pendiente de decidir

- Cómo verificar cobertura, orden y plantilla semanal cuando se corrige un horario sin tener la selección original de candidatos (puntos 1 y 2 del plan de M6).
- Si el aula necesita un nombre o número además del edificio para distinguir aulas del mismo edificio en la vista semanal.
- Si el cambio de significado de `cantTotalBloques` se hace en M6 o se mantiene `parametros.cantidadImparticiones`.
- La corrección individual de imparticiones dentro de un horario `generado`; este documento solo define la regeneración completa.
