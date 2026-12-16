# Reportes de horarios y bloques

> **Estado: implementado** en M6-23 (#104). Los reportes leen los datos que producen la [generación semestral](generacion-horarios.md), la [validación de horarios](validacion-horarios.md) y la [revisión del jefe](revisiones.md).

**Requisitos relacionados:** RF35–RF37 y RF39; RI32–RI34 y RI36 del diseño.
**Reglas:** [Reglas de horarios para M6](../../reglas/reglas-negocio-m6.md) (generación, validación y revisión).
**Permisos:** [Identidad y permisos para M6](../../reglas/identidad-y-permisos-m6.md), sección «Reportes y exportación».
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).
**Ordenación, gráficos y PDF (M6-24):** los cuatro endpoints aceptan además `ordenarPor` y `direccion`, y cada uno tiene un endpoint `/graficos` y su exportación a PDF. Están en [Tablas, gráficos y exportación a PDF](reportes-tablas-graficos-pdf.md); sin esos parámetros, el comportamiento de esta página no cambia.

## Permisos

| Perfil | Acceso |
|---|---|
| Jefe de departamento | Todos los programas. |
| Coordinador | Solo los programas que atiende en la fecha actual (`FechaUtc`), con una autorización vigente (extremos de `fechaInicio`/`fechaFin` inclusivos). Los permisos `puedeGenerar`/`puedeValidar` no importan: el alcance lo define la autorización. |
| Administrador | Sin acceso a reportes académicos → `403`. |
| Estudiante | Sin acceso a reportes agregados → `403`. |
| Sin sesión | `401`. |

Reglas de alcance:

- El filtro de alcance se aplica **en la consulta base de cada reporte** (horarios o validaciones), antes de unir, agrupar, contar, ordenar o paginar. Nunca se recorta el resultado después de agregar.
- Un bloque cuenta si está en un horario de un programa visible, aunque lo haya creado otro coordinador: el alcance se define por el horario, no por el creador del bloque.
- Con un `programaId` que el coordinador no atiende, la consulta responde `403`.
- En la comparación, el coordinador debe atender **todos** los programas solicitados; si no, `403`.
- Entradas inválidas → `400`. Un identificador inexistente → `404` cuando el actor tiene alcance global; un coordinador recibe `403` si el programa no está entre los que atiende, porque el alcance se comprueba antes que la existencia.

## Endpoints

| Método y ruta | Requisito | Respuesta |
|---|---|---|
| `GET /api/reportes/horarios-generados` | RF35 | Página de horarios generados con creador, fecha y parámetros. |
| `GET /api/reportes/bloques-mas-impartidos` | RF36 | Bloques más impartidos en los horarios finales de un programa. |
| `GET /api/reportes/horarios-validados` | RF37 | Página de validaciones de un coordinador con fecha y observaciones. |
| `GET /api/reportes/comparacion-programas` | RF39 | Comparación de los horarios finales de varios programas. |

Solo lectura (`GET`). Los nombres de las rutas son una **propuesta**: M5/M6 no fijan rutas de reportes.

## Decisiones aplicadas

1. **«Horarios finales» (RF36 y RF39):** solo `APROBADO`, el único estado terminal usable (un horario aprobado es el que puede asignarse a estudiantes). Se implementa como una constante documentada.
2. **«Generados automáticamente» (RF35):** horarios con parámetros de generación completos (cantidad de imparticiones, proporciones, cobertura y complejidad). Quedan fuera los horarios manuales de M4, que no tienen parámetros. Por defecto se listan **todos los estados**; el filtro `estado` permite acotarlos, incluidos `cancelado` y `rechazado`.
3. **«Criterios de equilibrio» (RF39):** se adopta como regla del sistema la fórmula derivada de los criterios de generación de #71 descrita en [Fórmula de equilibrio](#fórmula-de-equilibrio). La cobertura original **no** se evalúa (ver más abajo).
4. **RF37 y alcance:** las validaciones se localizan por la tabla `VALIDACION`, no por el estado del horario, porque un horario validado pasa después a `EN_REVISION` y a otros estados. Un coordinador que consulta validaciones (propias o ajenas) ve solo las de programas que atiende hoy; el jefe ve todas.
5. **Rutas:** las de esta página son propuestas; no estaban fijadas en M5/M6.

## `GET /api/reportes/horarios-generados`

`GET /api/reportes/horarios-generados?programaId=uuid&periodoAcademico=01-09-2026%20-%2031-01-2027&estado=aprobado&page=1&pageSize=20`

| Parámetro | Obligatorio | Descripción |
|---|---|---|
| `programaId` | Sí | Programa del horario. |
| `periodoAcademico` | No | Coincidencia exacta con el período guardado (`dd-MM-yyyy - dd-MM-yyyy`). |
| `estado` | No | `generado`, `pendienteValidacion`, `validado`, `enRevision`, `aprobado`, `requiereRegeneracion`, `rechazado` o `cancelado`. Si se omite, se devuelven todos. |
| `page`, `pageSize` | No | Según el [contrato común](../contrato-api.md#respuestas-de-listados). |

Orden: fecha de creación descendente y, en empate, identificador ascendente. El filtro de estado se aplica antes de paginar y contar.

Respuesta `200 OK`:

```json
{
  "items": [
    {
      "horarioId": "1f3a2b4c-0000-0000-0000-000000000001",
      "programaId": "2b4c6d8e-0000-0000-0000-000000000002",
      "programaNombre": "Informática",
      "creadorId": "3c5d7e9f-0000-0000-0000-000000000003",
      "creadorNombre": "Coordinadora de Informática",
      "fechaCreacion": "2026-10-12T14:30:00Z",
      "periodoAcademico": "01-09-2026 - 31-01-2027",
      "estado": "aprobado",
      "parametros": {
        "cantidadImparticiones": 50,
        "proporciones": { "teoria": 50, "practica": 40, "laboratorio": 10 },
        "coberturaMinima": 80,
        "nivelComplejidad": "medio"
      }
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1
}
```

- `parametros` usa el mismo formato que [Generación de horarios](generacion-horarios.md): proporciones y cobertura en porcentaje entero.
- Los horarios manuales de M4, sin parámetros, no aparecen en este reporte.
- El horario cancelado o rechazado aparece si no se filtra por estado; `estado` permite excluirlo.

## `GET /api/reportes/bloques-mas-impartidos`

`GET /api/reportes/bloques-mas-impartidos?programaId=uuid&complejidad=alto&asignaturaId=uuid&periodoAcademico=01-09-2026%20-%2031-01-2027&limite=10`

| Parámetro | Obligatorio | Descripción |
|---|---|---|
| `programaId` | Sí | Programa de los horarios finales. |
| `complejidad` | No | `bajo`, `medio` o `alto`. |
| `asignaturaId` | No | Asignatura del bloque. |
| `periodoAcademico` | No | Coincidencia exacta con el período guardado. |
| `limite` | No | Cantidad máxima de bloques. Por defecto `20`; entre `1` y `100`. |

- **Una fila de `BLOQUE_EN_HORARIO` es una impartición.** Un bloque repetido en dos fechas cuenta dos veces (RI33); no se cuentan bloques distintos.
- Solo cuentan los horarios en `APROBADO`.
- Orden: imparticiones descendente y, en empate, descripción y luego identificador, para que el resultado sea determinista.
- El resultado se puede agrupar por complejidad y por asignatura usando los filtros.

Respuesta `200 OK` (lista, sin paginación; el tamaño lo limita `limite`):

```json
[
  {
    "bloqueId": "4d6e8f0a-0000-0000-0000-000000000004",
    "descripcion": "Índices y planes de ejecución",
    "asignaturaId": "5e7f9a1b-0000-0000-0000-000000000005",
    "asignaturaNombre": "Bases de datos",
    "tipoActividad": "teoria",
    "nivelComplejidad": "alto",
    "imparticiones": 7
  }
]
```

## `GET /api/reportes/horarios-validados`

`GET /api/reportes/horarios-validados?coordinadorId=uuid&programaId=uuid&desde=2026-09-01&hasta=2026-09-30&page=1&pageSize=20`

| Parámetro | Obligatorio | Descripción |
|---|---|---|
| `coordinadorId` | Sí | Coordinador cuyas validaciones se consultan (puede ser distinto del actor). |
| `programaId` | No | Programa de la validación. |
| `desde` | No | Fecha inicial inclusiva (`AAAA-MM-DD`). |
| `hasta` | No | Fecha final inclusiva (`AAAA-MM-DD`); no puede ser anterior a `desde`. |
| `page`, `pageSize` | No | Según el [contrato común](../contrato-api.md#respuestas-de-listados). |

Orden: fecha de validación descendente y, en empate, identificador de horario ascendente.

Respuesta `200 OK`:

```json
{
  "items": [
    {
      "horarioId": "6f8a0b2c-0000-0000-0000-000000000006",
      "programaId": "2b4c6d8e-0000-0000-0000-000000000002",
      "programaNombre": "Informática",
      "fechaValidacion": "2026-09-14T09:00:00Z",
      "observaciones": "Todo correcto"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1
}
```

- `observaciones` es `null` si la validación no las tuvo.
- Un horario ya aprobado sigue apareciendo: la fuente es `VALIDACION`, no el estado actual del horario.
- El filtro por fechas usa el día completo en UTC (`desde` inclusive, `hasta` inclusive).

## `GET /api/reportes/comparacion-programas`

`GET /api/reportes/comparacion-programas?programaIds=uuid1&programaIds=uuid2&periodoAcademico=01-09-2026%20-%2031-01-2027`

| Parámetro | Obligatorio | Descripción |
|---|---|---|
| `programaIds` | Sí | Dos o más programas, sin repetidos. Se devuelven en el orden solicitado. |
| `periodoAcademico` | No | Coincidencia exacta con el período guardado. |

Respuesta `200 OK` (lista, un elemento por programa):

```json
[
  {
    "programaId": "2b4c6d8e-0000-0000-0000-000000000002",
    "programaNombre": "Informática",
    "horariosConsiderados": 3,
    "imparticiones": 7,
    "porAsignatura": [
      {
        "asignaturaId": "5e7f9a1b-0000-0000-0000-000000000005",
        "asignaturaNombre": "Bases de datos",
        "imparticiones": 7,
        "bloquesDistintos": 3
      }
    ],
    "porComplejidad": [
      { "nivelComplejidad": "bajo", "imparticiones": 4 },
      { "nivelComplejidad": "medio", "imparticiones": 2 },
      { "nivelComplejidad": "alto", "imparticiones": 1 }
    ],
    "porTipo": { "teoria": 4, "practica": 2, "laboratorio": 1 },
    "proporciones": { "teoria": 57, "practica": 29, "laboratorio": 14 },
    "complejidadPromedio": 1.57,
    "nivelComplejidad": "medio",
    "equilibrio": {
      "horariosEvaluados": 2,
      "horariosSinParametros": 1,
      "horariosConProporcionesCumplidas": 1,
      "horariosConComplejidadCumplida": 2,
      "horariosEnEquilibrio": 1,
      "equilibrado": false
    }
  }
]
```

- `horariosConsiderados` cuenta los horarios finales (`APROBADO`) del programa, tengan o no parámetros.
- `imparticiones` suma una fila de `BLOQUE_EN_HORARIO` por impartición; `porTipo` y `porComplejidad` la desglosan.
- `porAsignatura` ordena por nombre y luego por identificador. Cada elemento informa las imparticiones y los bloques distintos usados de esa asignatura (indicador de variedad, no de cobertura).
- `porComplejidad` siempre incluye los tres niveles, con `0` si no hay imparticiones.
- `proporciones` es el porcentaje entero (redondeo al más cercano, mitades hacia arriba) de cada tipo sobre `imparticiones`; es `0` cuando no hay imparticiones.
- `complejidadPromedio` es el promedio de las imparticiones (bajo = 1, medio = 2, alto = 3) redondeado a dos decimales; es `null` si no hay imparticiones. `nivelComplejidad` aplica los umbrales de #71 **sobre ese promedio ya redondeado** y también es `null` sin imparticiones.
- Un programa sin horarios finales aparece con ceros, `porAsignatura` vacío, `complejidadPromedio` y `nivelComplejidad` en `null` y `equilibrado` en `false`.

## Fórmula de equilibrio

La fórmula acordada deriva de los criterios de generación de #71 y reutiliza `ParametrosGeneracion.Distribucion()` y `ParametrosGeneracion.CumpleComplejidad(...)`.

Se evalúa **cada horario final** del programa con parámetros de generación completos:

1. **Proporciones cumplidas:** la cantidad real de imparticiones de teoría, práctica y laboratorio coincide **exactamente** con la distribución que produce `ParametrosGeneracion.Distribucion()` para los parámetros solicitados (reparto de partes enteras con los restos mayores: teoría, práctica y laboratorio).
2. **Complejidad cumplida:** el promedio real de complejidad de las imparticiones cae en el nivel solicitado, según `ParametrosGeneracion.CumpleComplejidad(...)`:
   - `bajo`: promedio `< 1,5`;
   - `medio`: `1,5 ≤ promedio < 2,5`;
   - `alto`: promedio `≥ 2,5`.
3. **Horario en equilibrio:** cumple proporciones **y** complejidad.

Agregados del programa:

| Campo | Fórmula |
|---|---|
| `horariosEvaluados` | Horarios finales con parámetros completos. |
| `horariosSinParametros` | Horarios finales sin parámetros (manuales de M4 o incompletos), que no se pueden evaluar. |
| `horariosConProporcionesCumplidas` | Horarios evaluados que cumplen las proporciones. |
| `horariosConComplejidadCumplida` | Horarios evaluados que cumplen la complejidad. |
| `horariosEnEquilibrio` | Horarios evaluados que cumplen ambas. |
| `equilibrado` | `horariosEvaluados > 0` **y** `horariosSinParametros == 0` **y** `horariosEnEquilibrio == horariosEvaluados`. |

**Cobertura:** no se evalúa. La lista de candidatos de la generación no se guarda, así que la cobertura original no puede recalcularse. `porAsignatura` informa los bloques distintos usados como indicador de variedad, no como «cumple/no cumple» de cobertura.

Los horarios sin parámetros cuentan en las distribuciones (`imparticiones`, `porTipo`, `porComplejidad`, `porAsignatura` y `complejidadPromedio`), pero no en los contadores de equilibrio y, por la fórmula anterior, impiden que el programa resulte `equilibrado`.

## Errores

| Estado | Cuándo |
|---|---|
| `400` | Falta `programaId`; `programaId`, `asignaturaId`, `coordinadorId` o algún `programaIds` vacío; `estado` o `complejidad` no válidos; `desde` posterior a `hasta`; menos de dos programas o programas repetidos en la comparación; `limite` fuera de `1..100`; paginación fuera de rango. |
| `401` | Falta una sesión válida. |
| `403` | Perfil distinto de coordinador o jefe; coordinador que no atiende el programa solicitado (también si el programa no existe); comparación con algún programa que no atiende. |
| `404` | Programa, asignatura o coordinador inexistente cuando el actor tiene alcance global. |

Las respuestas de error siguen Problem Details (`application/problem+json`).

## Implementación

- Sin migraciones ni cambios de esquema. Las consultas son de solo lectura (`AsNoTracking`).
- El alcance se aplica en la consulta base: horarios visibles (RF35, RF36 y RF39) o validaciones de los programas que el actor atiende (RF37); después se une, se agrupa y se cuenta en la base, y solo se pagina al final.
- RF36 y RF39 agregan con `GROUP BY` en la base; RF39 completa el cálculo por horario en memoria a partir de filas ya agregadas, sin cargar cada impartición.
- Se reutilizan las fórmulas de dominio de #71 (`Distribucion()` y `CumpleComplejidad(...)`), sin duplicar umbrales.
- No se usa la caché de disponibilidad. Se apoyan en los índices existentes; si una consulta lo exigiera, se valoraría un índice con medición previa.

## Pruebas

- **Aplicación:** validaciones de filtros, paginación y límites con un repositorio falso.
- **API:** forma del contrato, roles, alcance del coordinador, `403`/`404`/`400`/`401` y comprobación de que las cuatro rutas aparecen en OpenAPI.
- **PostgreSQL:** datos conocidos y deterministas con valores calculados a mano; una fila de `BLOQUE_EN_HORARIO` cuenta como una impartición; alcance aplicado antes de agregar; estados `APROBADO` (flujo real de revisión) y `CANCELADO`; validaciones de dos coordinadores; umbrales de complejidad y equilibrio.

## Puntos abiertos

- «Final» se fijó como `APROBADO`; incluir `EN_REVISION` cambiaría los conteos de RF36 y RF39.
- Los horarios manuales de M4 no aparecen en RF35 y, en RF39, cuentan en las distribuciones pero no pueden evaluarse.
- La pantalla de tablas, gráficos y exportación PDF corresponde a M6-24; esta página solo define los contratos de datos.
