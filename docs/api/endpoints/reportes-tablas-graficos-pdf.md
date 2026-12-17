# Tablas, gráficos y exportación a PDF

**Requisitos relacionados:** RF43, RF44, RF45 y RI40 del diseño de la base de datos.
**Tarea:** M6-24, issue #105.
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).
**Reportes de origen:** [Reportes de horarios y bloques](reportes-horarios-bloques.md) (M6-23, ya implementado).
**Permisos:** [Identidad y permisos para M6](../../reglas/identidad-y-permisos-m6.md), sección «Reportes y exportación».
**Estado:** backend implementado en M6-24 (#105); la interfaz de tablas, gráficos y ordenación para horarios, bloques, comparación y asistencia está integrada en `frontend/src/app/pages/ReportesPage.tsx`. La exportación PDF de asistencia y el acceso separado a las exportaciones por perfil están integrados en RF45; la matriz registra la evidencia de verificación.

Esta tarea añade tres cosas a los reportes de M6-23 y a los listados existentes:

1. **Ordenación** de las tablas de reportes: servidor antes de paginar y conjunto completo local para listas no paginadas (RF44).
2. **Datos para gráficos** de los reportes de horarios/bloques y de asistencia (RF43).
3. **Exportación a PDF** de lo que cada perfil puede consultar (RF45).

Los endpoints de datos de M6-23 no cambian de ruta ni de forma de respuesta. Solo reciben dos parámetros opcionales nuevos (`ordenarPor` y `direccion`).

## Resumen de endpoints

| Método y ruta | Quién | Resultado |
|---|---|---|
| `GET /api/reportes/{reporte}` + `ordenarPor`, `direccion` | Coordinador, jefe | Igual que M6-23, con orden elegido por el usuario. |
| `GET /api/reportes/{reporte}/graficos` | Coordinador, jefe | Datos gráficos de los cuatro reportes de horarios/bloques, con los mismos filtros. |
| `GET /api/reportes/asistencia-desempeno` | Coordinador, jefe | Cuatro resultados analíticos; la interfaz construye sus gráficos del resultado filtrado. |
| `GET /api/exportaciones/reportes/{reporte}` | Coordinador, jefe | PDF tabular y gráficos de horarios/bloques o los cuatro resultados de asistencia. |
| `GET /api/exportaciones/listados/{recurso}` | Según el recurso (ver [Permisos](#permisos)) | PDF de un listado que el usuario ya puede consultar. |
| `GET /api/exportaciones/mis-datos` | Cualquier usuario con sesión | PDF de la vista personal del usuario. |

En la aplicación, los listados y la vista personal están disponibles desde
`/exportaciones` para todos los perfiles autenticados; el panel solo muestra
recursos autorizados y el servidor vuelve a comprobar cada permiso. Los PDF de
reportes académicos permanecen en `/reportes` para coordinadores y jefes.

`{reporte}` es uno de: `horarios-generados`, `bloques-mas-impartidos`, `horarios-validados`, `comparacion-programas` o `asistencia-desempeno`.
`{recurso}` es uno de: `personas`, `cuentas`, `programas`, `asignaturas`, `aulas`, `matriculas`.

Todos son `GET` de solo lectura. Los nombres de las rutas son una **propuesta**: M5/M6 no los fijan.

## 1. Ordenación (RF44)

### Parámetros

| Parámetro | Obligatorio | Descripción |
|---|---|---|
| `ordenarPor` | No | Clave de la columna, igual a la ruta del campo en el JSON de respuesta (por ejemplo `fechaCreacion` o `parametros.cantidadImparticiones`). Si se omite, se usa el orden por defecto del reporte. |
| `direccion` | No | `asc` o `desc` (sin distinguir mayúsculas). Si se omite, se usa la dirección por defecto de la columna elegida. Si se envía sin `ordenarPor`, se aplica a la columna por defecto. |

Se ordena por **una sola columna** a la vez. Los empates se resuelven siempre con el mismo desempate fijo del reporte y, al final, con el identificador, para que el orden sea determinista:

| Reporte | Desempate |
|---|---|
| `horarios-generados` | `fechaCreacion` descendente y `horarioId` (si se ordena por `fechaCreacion`, solo `horarioId`). |
| `horarios-validados` | `fechaValidacion` descendente y `horarioId` (si se ordena por `fechaValidacion`, solo `horarioId`). |
| `bloques-mas-impartidos` | El orden del ranking: imparticiones descendente, descripción e identificador. |
| `comparacion-programas` | El orden en que se enviaron los `programaIds`. |

**Dirección por defecto de cada columna:** descendente en `fechaCreacion`, `fechaValidacion` e `imparticiones`; ascendente en el resto. Si solo se envía `direccion`, se aplica al orden por defecto del reporte; en `comparacion-programas` (cuyo orden por defecto es el de los `programaIds`), `desc` lo invierte y `asc` lo deja igual.

### Columnas ordenables

**`GET /api/reportes/horarios-generados`** (por defecto `fechaCreacion` descendente)

| Clave | Comentario |
|---|---|
| `programaNombre` | Alfabético. |
| `creadorNombre` | Alfabético. |
| `fechaCreacion` | Cronológico. |
| `periodoAcademico` | Por la **fecha de inicio** del período, no como texto (`dd-MM-yyyy - dd-MM-yyyy`). |
| `estado` | Por el orden del flujo: `generado`, `pendienteValidacion`, `validado`, `enRevision`, `aprobado`, `requiereRegeneracion`, `rechazado`, `cancelado`. |
| `parametros.cantidadImparticiones` | Numérico. |
| `parametros.proporciones.teoria` | Numérico. |
| `parametros.proporciones.practica` | Numérico. |
| `parametros.proporciones.laboratorio` | Numérico. |
| `parametros.coberturaMinima` | Numérico. |
| `parametros.nivelComplejidad` | `bajo` < `medio` < `alto`. |

**`GET /api/reportes/bloques-mas-impartidos`** (por defecto `imparticiones` descendente)

| Clave | Comentario |
|---|---|
| `descripcion` | Alfabético. |
| `asignaturaNombre` | Alfabético. |
| `tipoActividad` | `teoria` < `practica` < `laboratorio`. |
| `nivelComplejidad` | `bajo` < `medio` < `alto`. |
| `imparticiones` | Numérico. |

**`GET /api/reportes/horarios-validados`** (por defecto `fechaValidacion` descendente)

| Clave | Comentario |
|---|---|
| `programaNombre` | Alfabético. |
| `fechaValidacion` | Cronológico. |
| `observaciones` | Alfabético; los `null` van al final. |

**`GET /api/reportes/comparacion-programas`** (por defecto, el orden en que se enviaron los `programaIds`)

| Clave | Comentario |
|---|---|
| `programaNombre` | Alfabético. |
| `horariosConsiderados` | Numérico. |
| `imparticiones` | Numérico. |
| `proporciones.teoria`, `proporciones.practica`, `proporciones.laboratorio` | Numérico. |
| `complejidadPromedio` | Numérico; `null` al final. |
| `nivelComplejidad` | `bajo` < `medio` < `alto`; `null` al final. |
| `equilibrio.horariosEnEquilibrio` | Numérico. |
| `equilibrio.equilibrado` | `false` < `true`. |

En la comparación solo se ordenan las **filas de programas**. Las tablas anidadas (`porAsignatura`, `porComplejidad`) llegan completas y pueden ordenarse en el cliente.

### Semántica de la ordenación con paginación

Es la parte que más afecta al frontend:

1. **La ordenación se aplica a todo el conjunto filtrado, antes de paginar.** `page` y `pageSize` solo recortan el resultado ya ordenado. Ordenar por una columna nunca ordena «solo la página que se ve».
2. **Las páginas son consistentes entre sí.** Con los mismos filtros y el mismo orden, la página 2 continúa exactamente donde termina la página 1, y la unión de todas las páginas es el listado completo ordenado.
3. **Cambiar de columna o de dirección debe volver a la página 1** (lo hace el frontend). Mantener la página actual mostraría filas que ya no corresponden a lo que el usuario ve.
4. **No reordenar en el cliente** una tabla paginada: el cliente solo tiene una página y su orden local contradiría el del servidor. Las cabeceras deben pedir un nuevo `GET`.
5. **Reportes sin paginación** (`bloques-mas-impartidos` y `comparacion-programas`): la respuesta ya trae todas las filas, pero el orden también se puede pedir al servidor con los mismos parámetros, y es el que usa el PDF.
6. **`limite` en `bloques-mas-impartidos`:** primero se seleccionan los `limite` bloques con más imparticiones (el ranking de M6-23) y **después** se aplica `ordenarPor` solo a esas filas. Ordenar por otra columna no cambia qué bloques entran en el resultado.
7. **Nulos:** siempre al final, tanto en ascendente como en descendente.
8. **Texto:** en `horarios-generados` y `horarios-validados` lo ordena PostgreSQL, así que depende de su intercalación; en `bloques-mas-impartidos` y `comparacion-programas` se ordena en memoria sin distinguir mayúsculas y con la cultura invariante. El tratamiento de los acentos puede diferir entre ambos casos (ver [Decisiones](#decisiones)).

### Ejemplo

`GET /api/reportes/horarios-generados?programaId=uuid&ordenarPor=creadorNombre&direccion=asc&page=2&pageSize=20`

La respuesta tiene el mismo formato que en M6-23 (`items`, `page`, `pageSize`, `totalItems`).

### Errores propios

- `400` si `ordenarPor` no es una de las claves de ese reporte (se aceptan mayúsculas y minúsculas, y la respuesta usa la clave canónica) o `direccion` no es `asc`/`desc`. El error lista los valores permitidos:

```json
{
  "type": "about:blank",
  "title": "La solicitud contiene datos inválidos",
  "status": 400,
  "detail": "Revisa los campos indicados.",
  "errors": {
    "ordenarPor": ["Columna no válida. Valores permitidos: programaNombre, creadorNombre, fechaCreacion, ..."]
  }
}
```

## 2. Gráficos (RF43)

`GET /api/reportes/{reporte}/graficos`

Acepta **los mismos filtros** que el reporte (`programaId`, `periodoAcademico`, `estado`, `coordinadorId`, `programaIds`, etc.) y aplica el mismo alcance de permisos. No usa `page`, `pageSize`, `ordenarPor` ni `direccion`: si se envían, se ignoran.

Los datos de un gráfico se calculan **sobre todo el conjunto filtrado**, no sobre la página que muestra la tabla. Por eso el frontend no debe construir los gráficos a partir de las filas de la tabla paginada.

### Formato común

```json
{
  "graficos": [
    {
      "id": "horariosPorEstado",
      "titulo": "Horarios generados por estado",
      "tipo": "barras",
      "ejeX": "Estado",
      "ejeY": "Horarios",
      "series": [
        {
          "nombre": "Horarios",
          "puntos": [
            { "clave": "generado", "etiqueta": "Generado", "valor": 2 },
            { "clave": "aprobado", "etiqueta": "Aprobado", "valor": 3 }
          ]
        }
      ]
    }
  ]
}
```

| Campo | Descripción |
|---|---|
| `id` | Identificador estable del gráfico (para elegir componente o clave de caché). |
| `titulo`, `ejeX`, `ejeY` | Textos ya redactados en español. |
| `tipo` | `barras` (vertical; con varias series, agrupadas), `barrasHorizontales` o `lineas`. |
| `series[].nombre` | Nombre de la serie (por ejemplo, el programa en las comparaciones). |
| `puntos[].clave` | Valor técnico estable (`aprobado`, `2026-09`, un UUID). |
| `puntos[].etiqueta` | Texto para mostrar. |
| `puntos[].valor` | Número, o `null` si no hay dato (no dibujar el punto, no tratarlo como 0). |

El backend no envía colores: los elige cada cliente. El PDF usa su propia paleta fija.

### Gráficos por reporte

| Reporte | `id` | `tipo` | Contenido |
|---|---|---|---|
| `horarios-generados` | `horariosPorEstado` | `barras` | Cantidad de horarios por estado, en el orden del flujo, con ceros incluidos. |
| `horarios-generados` | `horariosPorComplejidad` | `barras` | Horarios por nivel de complejidad solicitado: `bajo`, `medio`, `alto`. |
| `bloques-mas-impartidos` | `imparticionesPorBloque` | `barrasHorizontales` | Una barra por bloque del resultado (respeta `limite`), con sus imparticiones. |
| `bloques-mas-impartidos` | `imparticionesPorComplejidad` | `barras` | Suma de imparticiones de los bloques del resultado por complejidad. |
| `horarios-validados` | `validacionesPorMes` | `lineas` | Validaciones por mes UTC (`clave` `AAAA-MM`, `etiqueta` como `sep 2026`), con los meses intermedios sin validaciones como `0`. |
| `horarios-validados` | `validacionesPorPrograma` | `barras` | Validaciones por programa. |
| `comparacion-programas` | `imparticionesPorComplejidad` | `barras` | Una serie por programa; puntos `bajo`, `medio`, `alto`. |
| `comparacion-programas` | `proporcionesPorTipo` | `barras` | Una serie por programa; puntos `teoria`, `practica`, `laboratorio` en porcentaje. |
| `comparacion-programas` | `complejidadPromedio` | `barras` | Una serie con un punto por programa; `valor` `null` si no tiene imparticiones. |

Si el filtro no devuelve datos, la respuesta es `200` con los gráficos y todos los valores en `0` (o `puntos` vacío donde no haya categorías, como `validacionesPorMes`). El frontend decide si muestra un estado vacío.

## 3. Exportación a PDF (RF45)

Todos los endpoints de exportación devuelven el archivo directamente:

- `200 OK`, `Content-Type: application/pdf`.
- `Content-Disposition: attachment; filename="reporte-horarios-generados-2026-12-14.pdf"` (la fecha es la de generación, en UTC).
- `Cache-Control: no-store`.

**Los errores no vienen en PDF:** son Problem Details en JSON (`application/problem+json`). El frontend debe mirar el estado de la respuesta **antes** de tratar el cuerpo como un archivo.

Las peticiones deben ir con la misma sesión que el resto de la API. Se recomienda `fetch` con las mismas opciones del cliente HTTP actual y descargar el cuerpo como `blob`, en lugar de un enlace directo.

### Contenido del PDF

Todos incluyen: título, fecha y hora de generación (UTC), usuario que exporta, filtros y orden aplicados, y número de página.

- **Reportes:** tabla con los mismos datos que la pantalla y, por defecto, los gráficos del reporte dibujados por el servidor.
- **Listados:** tabla con los mismos campos que el listado de origen, mostrando nombres en lugar de identificadores cuando existen.
- **Vista personal:** datos de la persona y, según el perfil, sus matrículas o autorizaciones (ver más abajo).

### Reportes: `GET /api/exportaciones/reportes/{reporte}`

Acepta los **mismos filtros** que el reporte, más:

| Parámetro | Obligatorio | Descripción |
|---|---|---|
| `ordenarPor`, `direccion` | No | Igual que en la sección 1. El PDF respeta el orden elegido en pantalla. |
| `page`, `pageSize` | No | Si se envían **ambos**, el PDF contiene solo esa página. Si se omiten, contiene **todo el conjunto filtrado**. |
| `incluirGraficos` | No | `true` por defecto. Con `false`, solo la tabla. |

**Qué se exporta por defecto es todo el resultado, no la página visible.** Si el usuario quiere solo lo que ve, el frontend debe enviar `page` y `pageSize` actuales.

**Límite:** un PDF no puede superar `1000` filas. Si el conjunto filtrado es mayor, la respuesta es `400` con `errors.filtros` pidiendo que se acoten los filtros; el servidor **nunca recorta en silencio**. Con `page` y `pageSize` el límite es el propio `pageSize` (máximo `100`).

**`page` sin `pageSize`** (o al revés) responde `400` con el error en el campo que falta.

**Gráficos con página:** si se exporta una sola página, la tabla contiene esa página pero los gráficos siguen calculados sobre todo el resultado; el PDF lo indica en su cabecera.

### Listados: `GET /api/exportaciones/listados/{recurso}`

Acepta los filtros del listado equivalente (sin paginación; exporta todo el conjunto, con el mismo límite de filas):

| `{recurso}` | Equivale a | Filtros |
|---|---|---|
| `personas` | `GET /api/personas` | `nombre`, `tipoPerfil` (el jefe debe enviar `tipoPerfil=coordinador`; sin él recibe `403`, igual que en el listado) |
| `cuentas` | `GET /api/cuentas` | `personaId` |
| `programas` | `GET /api/programas` | `nombre` |
| `asignaturas` | `GET /api/asignaturas` | `nombre` |
| `aulas` | `GET /api/aulas` | `edificio` |
| `matriculas` | `GET /api/matriculas` | `estudianteId`, `programaId` |

El PDF contiene exactamente lo que ese listado le devolvería **a ese usuario**, con su mismo alcance y su orden fijo. Por ejemplo, un coordinador exporta solo las personas y programas que atiende, y un estudiante solo sus propias matrículas.

### Vista personal: `GET /api/exportaciones/mis-datos`

Sin parámetros. Siempre exporta los datos de **quien hace la petición**; no existe forma de pedir los de otra persona.

| Rol | Contenido |
|---|---|
| `estudiante` | Nombre, perfil, usuario, matrículas, clases de los horarios asignados (incluido el histórico), registros propios de asistencia y solicitudes de cambio. |
| `coordinador` | Nombre, perfil, usuario y sus autorizaciones por programa (vigencia, `puedeGenerar`, `puedeValidar`). |
| `jefeDepartamento` | Nombre, perfil y usuario. |
| `administrador` | Datos de la cuenta administrativa (usuario y rol); no tiene persona académica. |

Las secciones académicas se consultan usando la identidad de la sesión. La asistencia incluye registros existentes; no convierte la ausencia de registro en una falta. Los listados y clases mantienen el límite de 1000 filas y rechazan explícitamente resultados que lo superan.

## Permisos

| Endpoint | Administrador | Coordinador | Jefe | Estudiante |
|---|---|---|---|---|
| `GET /api/reportes/...` (datos, gráficos) | `403` | Solo programas que atiende | Todos | `403` |
| `GET /api/exportaciones/reportes/...` | `403` | Solo programas que atiende | Todos | `403` |
| `GET /api/exportaciones/listados/personas` | Todas | Las de su alcance | Solo coordinadores | `403` |
| `GET /api/exportaciones/listados/cuentas` | Sí | `403` | `403` | `403` |
| `GET /api/exportaciones/listados/programas` | Todos | Los que atiende | Todos | `403` |
| `GET /api/exportaciones/listados/asignaturas` | Sí | Sí | Sí | `403` |
| `GET /api/exportaciones/listados/aulas` | Sí | Sí | Sí | Sí |
| `GET /api/exportaciones/listados/matriculas` | Todas | Las de sus programas | `403` | Solo las propias |
| `GET /api/exportaciones/mis-datos` | Sí | Sí | Sí | Sí |

Reglas:

- **Exportar nunca amplía el acceso.** Cada exportación aplica las mismas comprobaciones que la consulta de origen, en el servidor. Ocultar un botón en la interfaz no es un control de permisos.
- Sin sesión válida: `401`. Con sesión pero sin permiso: `403`.
- El alcance del coordinador se aplica **antes** de contar, agregar, ordenar, paginar o exportar. Los gráficos y el PDF de un coordinador nunca incluyen datos de programas que no atiende.
- Como en M6-23, un coordinador que pide un programa que no atiende recibe `403` (aunque el programa no exista), porque el alcance se comprueba antes que la existencia.
- Un estudiante no puede exportar datos ajenos cambiando `estudianteId` u otros filtros: el servidor lo fuerza a sus propios datos o responde `403`, como hace el listado de matrículas.
- Cuando el frontend muestre la sesión (`GET /api/sesion`, campo `rol`), puede mostrar u ocultar botones según la tabla anterior. Debe seguir manejando `403`.

## Errores

| Estado | Cuándo |
|---|---|
| `400` | `ordenarPor` o `direccion` no válidos; filtros inválidos (mismas reglas que M6-23); `page` sin `pageSize` o al revés en una exportación; `{reporte}` o `{recurso}` desconocidos; el conjunto filtrado supera el límite de filas del PDF. |
| `401` | Falta una sesión válida. |
| `403` | Perfil sin permiso sobre ese reporte o recurso, o coordinador que no atiende el programa pedido. |
| `404` | Programa, asignatura o coordinador inexistente cuando el actor tiene alcance global. |
| `500` | Fallo al generar el PDF. No se devuelve un archivo parcial. |

Todas siguen Problem Details (`application/problem+json`).

## Guía para el frontend

1. **Tablas:** cada cabecera ordenable envía `ordenarPor` y `direccion` y vuelve a la página 1. Mostrar en la cabecera la columna y dirección activas, que son las de la última petición.
2. **Columna por defecto:** si el usuario no eligió orden, la tabla refleja el orden por defecto de la sección 1.
3. **Gráficos:** pedir `/graficos` con los mismos filtros que la tabla. Repintar al cambiar filtros, pero **no** al cambiar de página u orden (no dependen de ellos).
4. **Exportar:** el botón envía los filtros y el orden vigentes. Ofrecer, si se quiere, «exportar todo» (sin `page`/`pageSize`) y «exportar esta página» (con ambos).
5. **Descarga:** comprobar el estado antes de abrir el archivo; en `400`, `403` o `500` mostrar el `detail` del Problem Details.
6. **Valores `null`:** `complejidadPromedio`, `nivelComplejidad` y `valor` de los gráficos pueden ser `null`; mostrarlos como «sin datos», no como cero.
7. **Enumeraciones:** llegan en `camelCase` (`pendienteValidacion`); los textos para mostrar los define el frontend o vienen en `etiqueta` en los gráficos.

## Fuera de alcance de esta tarea

- Reportes de asistencia y desempeño (RF38 y RF40–RF42, M6-29). Cuando existan, seguirán este mismo contrato (orden, gráficos y PDF).
- Pantallas de tablas, gráficos y exportación (parte de frontend de M6-24).
- Ordenación de los listados administrativos de M4 (personas, cuentas, programas, etc.): se exportan con su orden fijo actual (decisión 3).
- Exportar a otros formatos (CSV, Excel).
- Programar o enviar PDFs por correo.

## Decisiones

Resueltas en la implementación:

- **Biblioteca de PDF:** el generador es propio, sin dependencias externas (fuentes estándar Helvetica y gráficos dibujados con primitivas), detrás de la interfaz `IGeneradorPdf`. Se puede sustituir por una biblioteca sin cambiar este contrato.
- **Rutas:** `/api/exportaciones/...` y `/graficos`, tal como están en este documento.
- **Límite de filas:** `1000`, con rechazo explícito.
- **Ordenación de listados administrativos:** fuera de esta tarea. Se exportan con su orden fijo.

Siguen siendo propuestas del equipo:

1. **Acentos al ordenar texto.** PostgreSQL y la ordenación en memoria pueden tratar `Álgebra` de forma distinta. Si hace falta uniformarlo, habría que fijar una intercalación.
2. **Vista personal.** `mis-datos` incluye las secciones académicas propias del estudiante sin cambiar la ruta.
3. **Matrículas en PDF.** Muestran nombres de estudiante y programa (la respuesta JSON solo trae identificadores); el cruce se hace con los mismos servicios y el mismo alcance que el listado, pero cuesta una consulta por estudiante o programa distinto (hasta 1000).
4. **Fórmulas de equilibrio y reportes de asistencia (RF38, RF40–RF42, M6-29):** se incorporarán a este mismo contrato cuando existan.

## Implementación

| Pieza | Ubicación |
|---|---|
| Columnas ordenables, validación y orden en memoria | `Application/Reportes/ReporteOrden.cs`, `ReporteOrdenador.cs` |
| Ordenación en base de datos y conteos de gráficos | `Infrastructure/Persistence/ReportesRepository.cs` |
| Datos de gráficos | `Application/Reportes/ReporteGraficos.cs`, `GraficoReporte.cs` |
| Reglas de alcance compartidas por consulta, gráficos y PDF | `Api/Authentication/AccesoReportes.cs` |
| Endpoints | `Api/Controllers/ReportesController.cs`, `ExportacionesController.cs` |
| Exportación y generador de PDF | `Application/Exportaciones/*`, `Infrastructure/Pdf/GeneradorPdfBasico.cs` |

## Pruebas

- **Ordenación:** cada columna en ambas direcciones contra PostgreSQL, enumeraciones por valor del flujo y no alfabético, períodos por fecha de inicio, nulos al final, páginas que reconstruyen el orden completo (`ReportesRepositoryIntegrationTests`), y el resolver y el orden en memoria (`ReporteOrdenTests`).
- **Gráficos:** conteos sobre todo el conjunto filtrado y con el alcance aplicado antes de agregar; categorías vacías, meses intermedios y valores nulos.
- **PDF:** cabecera y final válidos, escape y codificación de caracteres, tablas largas en varias páginas, los tres tipos de gráfico y exportación de cada reporte (`GeneradorPdfBasicoTests`, `ExportacionesServiceTests`).
- **Accesos:** matriz de roles y programas para consultas, gráficos y exportaciones; paridad entre cada consulta y su exportación; listados y exportaciones sin sesión (`ReportesOrdenGraficosExportacionEndpointsTests`).
