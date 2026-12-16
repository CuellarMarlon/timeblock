# Contrato común de la API

Este documento contiene las convenciones que comparten los grupos de endpoints; cada módulo tiene su propio documento en `endpoints/`.

**Estado:** borrador para revisión conjunta de backend y frontend. Las decisiones de IDs, perfiles, normalización de bloques, autorización para horarios y autenticación ya fueron acordadas. Las convenciones HTTP, paginación y formas exactas de los DTO deben mantenerse sincronizadas con OpenAPI durante la implementación.

Los endpoints de [sesión](endpoints/sesion.md) y [cuentas](endpoints/cuentas.md) implementan la autenticación de #83. Los módulos existentes comprueban identidad y permisos según #85; las [reglas de horarios de M6](../reglas/reglas-negocio-m6.md), las asignaciones y las consultas de horarios del estudiante siguen pendientes de implementación.

## Convenciones

- Prefijo: `/api`.
- Transporte: HTTP con cuerpos y respuestas JSON.
- Propiedades JSON: `camelCase`.
- Identificadores: UUID, generados por el servidor al crear recursos.
- Fechas sin hora: `YYYY-MM-DD`.
- Marcas de tiempo: ISO 8601 en UTC, por ejemplo `2026-10-12T14:30:00Z`. La precisión es de microsegundos, la que conserva PostgreSQL en `timestamp with time zone`: el servidor descarta las fracciones menores antes de responder o guardar, así la respuesta de creación y las consultas posteriores devuelven el mismo instante.
- En los listados se propone usar `page` (por defecto `1`) y `pageSize` (por defecto `20`, máximo `100`).
- Las operaciones de creación responden `201 Created`, con el recurso creado y su URI en `Location`.
- Consultas y actualizaciones correctas responden `200 OK`; las asociaciones `PUT` idempotentes pueden responder `204 No Content`.
- Las bajas y eliminaciones de M4 se detallan en [los acuerdos de la issue #66](../revisiones/bajas-y-eliminacion-m4.md) y en los documentos de cada módulo.

## Estado de registros

Personas, programas, asignaturas y bloques incluyen `activo` en sus respuestas y se crean activos. Cada recurso admite `PUT /api/{recurso}/{id}/estado` con cuerpo `{"activo": false}` para inactivar o `{"activo": true}` para reactivar. Las consultas conservan los registros inactivos para permitir el acceso a sus relaciones anteriores. Las nuevas relaciones con registros inactivos se rechazan con `409`; inactivar no elimina ni modifica relaciones existentes.

## Errores

Las respuestas de error usan Problem Details (`application/problem+json`). Los errores de validación pueden incluir el objeto `errors` por campo.

```json
{
  "type": "about:blank",
  "title": "La solicitud contiene datos inválidos",
  "status": 400,
  "detail": "Revisa los campos indicados.",
  "errors": {
    "edad": ["La edad debe ser mayor que cero."]
  }
}
```

| Código | Uso                                                                                                         |
| -----: | ----------------------------------------------------------------------------------------------------------- |
|  `200` | Consulta o actualización correcta.                                                                          |
|  `201` | Recurso creado.                                                                                             |
|  `204` | Asociación idempotente completada sin cuerpo.                                                               |
|  `400` | JSON, parámetros o datos inválidos.                                                                         |
|  `401` | Falta una sesión válida o las credenciales son incorrectas.                                                |
|  `403` | La cuenta autenticada no tiene permiso, o la autorización de negocio del coordinador no permite la operación. |
|  `404` | El recurso indicado no existe.                                                                              |
|  `409` | Duplicado o conflicto con una regla de integridad.                                                          |
|  `500` | Error inesperado; no incluir detalles internos ni secretos.                                                 |

## Respuestas de listados

Propuesta inicial pendiente de ratificación: `page` por defecto `1`; `pageSize` por defecto `20`, máximo `100`.

La implementación rechaza con `400` los valores fuera de rango (`page` menor que `1`, `pageSize` menor que `1` o mayor que `100`) en lugar de corregirlos silenciosamente.

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalItems": 0
}
```

Los filtros disponibles se describen en el documento de cada módulo.

## Perfiles

Una persona tiene exactamente un perfil: estudiante, coordinador o jefe de departamento. El perfil se envía como una unión discriminada por `tipo`.

## Valores de enumeraciones

Los valores se envían como cadenas sin tildes:

- `tipoActividad`: `teoria`, `practica`, `laboratorio`.
- `nivelComplejidad`: `bajo`, `medio`, `alto`.
- `tipoPerfil`: `estudiante`, `coordinador`, `jefeDepartamento`.
- `estadoHorario`: `generado` para los horarios constituidos durante M4, y `aprobado` desde M6-15, el único estado que se asigna a estudiantes. En la base de datos corresponden a `GENERADO` y `APROBADO`. El resto de estados del diseño llegan con M6-13 y M6-14.

## Alcance M4

Incluye personas y perfiles, autorizaciones de coordinadores por programa, programas, asignaturas, matrícula, bloques de contenido y horarios con una fecha para cada bloque (en M4 se armaban manualmente; desde M6-10 solo se crean con el generador).

No incluye consultas analíticas en ClickHouse. La generación, revisión, validación, asignaciones, asistencia, solicitudes de cambio y reportes se incorporan mediante los contratos de M6. La generación automática, regeneración y corrección están en [Generación de horarios](endpoints/generacion-horarios.md). La programación completa de imparticiones con hora y aula y la detección de solapamientos de aula (M6-07, #88) están en [Horarios](endpoints/horarios.md). Los reportes de horarios y bloques de M6-23 están en [Reportes de horarios y bloques](endpoints/reportes-horarios-bloques.md), la asistencia está descrita en [Asistencia](endpoints/asistencia.md), y las solicitudes de cambio de M6-19 y M6-20 (creación, consulta, gestión, resolución y cancelación) en [Solicitudes de cambio de horario](endpoints/solicitudes-cambio.md).

## Documentos por grupo

- [Personas, perfiles y autorizaciones](endpoints/personas-y-perfiles.md)
- [Programas y asignaturas](endpoints/programas-y-asignaturas.md)
- [Matrículas](endpoints/matriculas.md)
- [Bloques de contenido](endpoints/bloques.md)
- [Horarios](endpoints/horarios.md)
- [Generación de horarios](endpoints/generacion-horarios.md)
- [Revisión del jefe y regeneración vinculada](endpoints/revisiones.md)
- [Reportes de horarios y bloques](endpoints/reportes-horarios-bloques.md)
- [Tablas, gráficos y exportación a PDF](endpoints/reportes-tablas-graficos-pdf.md)
- [Sesión](endpoints/sesion.md)
- [Cuentas](endpoints/cuentas.md)
- [Aulas](endpoints/aulas.md) (M6-06, API, pantalla y permisos)
- [Asistencia](endpoints/asistencia.md) (M6-17 y M6-18, registro, consulta y permisos)
- [Asignaciones de horarios](endpoints/asignaciones.md) (M6-15)
- [Solicitudes de cambio de horario](endpoints/solicitudes-cambio.md) (M6-19 y M6-20)

## Decisiones de modelo que afectan al contrato

1. Los UUID se generan en el servidor.
2. Los perfiles de persona son excluyentes.
3. La duplicidad técnica de bloques se define por asignatura, tipo de actividad y descripción normalizada: quitar espacios al inicio/final, colapsar espacios consecutivos e ignorar mayúsculas; los acentos se conservan. Detectar que dos descripciones distintas representan el mismo contenido se deja para una etapa posterior.
4. Para crear el horario se exige una autorización vigente del coordinador para el programa, con `puedeGenerar = true`. El horario conserva la fecha de inicio de la autorización usada, junto con coordinador y programa.
5. Durante M4, “borrador” es una descripción conceptual y no un estado persistido. El horario se almacena con estado `GENERADO`, que significa que está constituido. No se registra ni se distingue si se armó manualmente o mediante el algoritmo.
6. M4 utiliza `BLOQUE_EN_HORARIO` para asociar horario, bloque y fecha, mediante la clave `(idHorario, idBloque, fecha)`. La fecha es obligatoria. En M4, `horaInicio`, `horaFin`, `periodoImp` e `idAula` pueden estar todos sin valor. Cuando se complete la impartición, los cuatro deben estar informados y debe cumplirse `horaInicio < horaFin`. Desde M6-07, la API permite completarla al crear el horario (`periodoImp` es el periodo del horario) e impide los solapamientos de aula y dentro del mismo horario. `cantTotalBloques` representa imparticiones, incluidas las repeticiones en fechas diferentes.

Las convenciones de rutas, paginación y códigos de respuesta se deben mantener sincronizadas con el documento OpenAPI cuando se implementen los endpoints.

# Matrículas

## GET /api/matriculas

Lista todas las matrículas con filtros opcionales y paginación.

Parámetros de consulta (todos opcionales):

- `estudianteId` (uuid): solo las matrículas de ese estudiante.
- `programaId` (uuid): solo las matrículas de ese programa.
- `page` (desde 1) y `pageSize` (hasta 100).

Si se indican ambos filtros, devuelve las matrículas que cumplen los dos
(a lo sumo una). El frontend lo usa también para detectar duplicados.

Respuesta `200`: `PagedResult<MatriculaResponse>`
(`items`, `page`, `pageSize`, `totalItems`), con
`MatriculaResponse = { estudianteId, programaId }`.

## Corrección y baja de matrículas

Se puede desmatricular con `DELETE /api/programas/{programaId}/matriculas/{estudianteId}` y matricular nuevamente a la pareja correcta. Son operaciones independientes: no existe un cambio de matrícula atómico ni se conserva historial de bajas en M4.

Desde M6-15, la baja se rechaza con `409` si el estudiante tiene asignaciones de horario activas en ese programa; deben cerrarse antes. Véase [asignaciones](endpoints/asignaciones.md#desmatriculación).
