# Asistencia

**Requisitos relacionados:** RII05 y los acuerdos de asistencia de [Identidad y permisos de M6](../../reglas/identidad-y-permisos-m6.md#asistencia).
**Tareas:** M6-17 (#98), integrada en `develop` mediante el PR #134; M6-18 (#99), pantallas frontend.
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).
**Estado:** contrato implementado por M6-17 y consumido por las pantallas de M6-18. La autorización efectiva siempre se valida en el servidor.

Una asistencia registra el estado de un estudiante en una impartición. La impartición se identifica con horario, bloque y fecha, la clave de `BLOQUE_EN_HORARIO` descrita en [Horarios](horarios.md). Un estudiante tiene como máximo un registro por impartición.

## Estados

`estado` toma uno de estos cuatro valores, enviados como cadenas sin tildes:

- `presente`
- `ausente`
- `tardanza`
- `justificada`

La **falta de registro no es un estado** y no equivale a una ausencia confirmada. Las consultas por impartición la representan con `estado: null`; el listado general solo devuelve registros existentes, así que un estudiante sin registro no aparece en él.

## Endpoints

| Método y ruta                                                                      | Resultado                                                                 |
| ---------------------------------------------------------------------------------- | ------------------------------------------------------------------------- |
| `PUT /api/horarios/{horarioId}/imparticiones/{bloqueId}/{fecha}/asistencias/{estudianteId}` | Registra o modifica la asistencia de un estudiante en una impartición.    |
| `GET /api/horarios/{horarioId}/imparticiones/{bloqueId}/{fecha}/asistencias`       | Lista a los estudiantes con asignación vigente en la impartición, con o sin registro. |
| `GET /api/horarios/{horarioId}/imparticiones/{bloqueId}/{fecha}/asistencias/{estudianteId}` | Consulta directamente la asistencia de un estudiante en una impartición.  |
| `GET /api/asistencias`                                                             | Lista registros con filtros y paginación.                                 |

`fecha` usa el formato `YYYY-MM-DD`. No hay `DELETE`: un registro se corrige con `PUT`.

## Registrar o modificar

`PUT /api/horarios/{horarioId}/imparticiones/{bloqueId}/{fecha}/asistencias/{estudianteId}`

```
{
  "estado": "ausente"
}
```

Respuesta `201 Created`, con la URI del registro en `Location`, si el registro no existía; `200 OK` si se modificó uno existente. En ambos casos:

```
{
  "horarioId": "uuid",
  "bloqueId": "uuid",
  "fecha": "2026-10-20",
  "estudianteId": "uuid",
  "estado": "ausente"
}
```

La operación es idempotente: repetir la misma petición no crea duplicados ni cambia el resultado. El coordinador que registra es la persona autenticada; el cliente no lo envía.

## Consultar una impartición

`GET /api/horarios/{horarioId}/imparticiones/{bloqueId}/{fecha}/asistencias?page=1&pageSize=100`

Devuelve un elemento por cada estudiante con asignación vigente al horario en la fecha de la impartición, haya o no registro. Orden fijo: `nombreEstudiante` y, para desempatar, `estudianteId`.

```
{
  "items": [
    { "estudianteId": "uuid", "nombreEstudiante": "Ana Pérez", "estado": "presente" },
    { "estudianteId": "uuid", "nombreEstudiante": "Luis Gómez", "estado": "ausente" },
    { "estudianteId": "uuid", "nombreEstudiante": "Marta Díaz", "estado": null }
  ],
  "page": 1,
  "pageSize": 100,
  "totalItems": 3
}
```

En el ejemplo, Luis está ausente y Marta todavía no tiene registro: son situaciones distintas y la interfaz debe mostrarlas distintas.

## Consulta directa

`GET /api/horarios/{horarioId}/imparticiones/{bloqueId}/{fecha}/asistencias/{estudianteId}` responde `200 OK`:

```
{
  "horarioId": "uuid",
  "bloqueId": "uuid",
  "fecha": "2026-10-20",
  "estudianteId": "uuid",
  "estado": null
}
```

`estado` es `null` cuando la impartición existe, el estudiante tiene asignación vigente y aún no hay registro. Si no hay asignación vigente en esa fecha, responde `404`.

## Listado general

`GET /api/asistencias?estudianteId=uuid&horarioId=uuid&bloqueId=uuid&fecha=2026-10-20&desde=2026-10-01&hasta=2026-10-31&estado=ausente&page=1&pageSize=20`

- Todos los filtros son opcionales y se combinan con `Y`.
- `fecha` filtra una fecha exacta; `desde` y `hasta` son los extremos inclusivos de un rango. `fecha` no se combina con `desde` ni `hasta` (`400`).
- `estado` debe ser uno de los cuatro valores.
- `page` y `pageSize`: según el [contrato común](../contrato-api.md#respuestas-de-listados).
- Orden fijo: `fecha` descendente y, para desempatar, `horarioId`, `bloqueId` y `estudianteId`. Así la paginación es estable.
- El filtro de acceso se aplica antes de paginar y contar (ver [Permisos](#permisos)).

```
{
  "items": [
    {
      "horarioId": "uuid",
      "bloqueId": "uuid",
      "fecha": "2026-10-20",
      "estudianteId": "uuid",
      "estado": "ausente"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1
}
```

## Reglas y validaciones

- La impartición debe existir: debe haber una asociación del horario con ese bloque en esa fecha.
- La impartición debe estar completa, con hora de inicio, hora de fin y aula.
- El estudiante debe tener una asignación vigente al horario en la fecha de la impartición (RII05). La vigencia se evalúa para esa fecha, no para la fecha en que se registra. Cerrar una asignación más tarde no invalida los registros de fechas anteriores.
- `estado` es obligatorio y debe ser uno de los cuatro valores. Se ignoran las demás propiedades del cuerpo.
- Existe un único registro por estudiante e impartición. Dos peticiones simultáneas sobre el mismo registro no crean duplicados; prevalece la última confirmada.
- Los registros se conservan si el estudiante se desmatricula o la asignación se cierra, y siguen siendo consultables por quienes tengan permiso.
- Se admiten fechas futuras: el usuario decidió no añadir una restricción temporal adicional a RII05.
- El estado `justificada` corresponde a `AUSENCIA_JUSTIFICADA` en el diseño y la base de datos. `fechaRegistro` se guarda en UTC y cambia cuando cambia el estado; repetir el mismo estado no la modifica.
- La vigencia es semiabierta y cubre la fecha si comparte algún instante del día UTC. Una asignación vacía (`inicio == fin`) no cubre ningún día.

### Concurrencia y conservación

PostgreSQL verifica RII05 incluso para escrituras directas. Los cambios de
asistencia y de asignación se serializan por estudiante; cerrar o eliminar una
asignación se rechaza si deja un registro histórico sin ninguna asignación que
cubra el día. La clave de la impartición está protegida con una clave foránea;
una impartición con asistencia no puede quedar incompleta. La identidad de un
registro no puede cambiarse: solo se corrige su estado.

## Errores esperados

Se comprueba en este orden y se informa el primer problema: sesión (`401`), formato (`400`), existencia del horario (`404`), alcance (`403`), existencia de la impartición y del estudiante (`404`), asignación vigente (`409`).

- `400`: `fecha` con formato inválido, `estado` ausente o con un valor no permitido, parámetros de paginación fuera de rango, `fecha` combinada con `desde` o `hasta`, o `desde` posterior a `hasta`. Los errores de campo van en `errors`:

```
{
  "type": "about:blank",
  "title": "La solicitud contiene datos inválidos",
  "status": 400,
  "detail": "Revisa los campos indicados.",
  "errors": {
    "estado": ["El estado debe ser presente, ausente, tardanza o justificada."]
  }
}
```

- `401`: falta una sesión válida.
- `403`: la cuenta no tiene permiso para la operación o el recurso queda fuera de su alcance (ver [Permisos](#permisos)).
- `404`: el horario, la impartición o el estudiante no existen; en la consulta directa, también cuando no hay asignación vigente en esa fecha. Un identificador con formato inválido no coincide con la ruta y también responde `404`.
- `409`: al registrar, el estudiante no tiene asignación vigente al horario en la fecha de la impartición (RII05).

## Permisos

Los permisos se comprueban en el servidor, no solo ocultando opciones en la interfaz. Un coordinador *atiende* un programa cuando tiene una autorización vigente para él, aunque `puedeGenerar` y `puedeValidar` estén desactivados.

| Operación                       | Administrador | Estudiante                                              | Coordinador                       | Jefe de departamento |
| ------------------------------- | ------------- | ------------------------------------------------------- | --------------------------------- | -------------------- |
| `PUT` (registrar o modificar)   | `403`         | `403`                                                   | Programas que atiende             | `403`                |
| `GET` de una impartición        | `403`         | `403` (expondría a sus compañeros)                      | Programas que atiende             | Todos los programas  |
| `GET` directo                   | `403`         | Solo la propia                                          | Programas que atiende             | Todos los programas  |
| `GET /api/asistencias`          | `403`         | Solo las propias; un `estudianteId` ajeno responde `403` | Programas que atiende, antes de paginar | Todos los programas  |

Un horario de un programa que el coordinador no atiende responde `403`, como en [Horarios](horarios.md). El jefe consulta para revisión y reportes, pero no registra ni modifica. El administrador no registra ni consulta asistencia individual.

## Pantallas

Las pantallas frontend de M6-18 se organizan por perfil:

- **Asistencia de una impartición (coordinador),** ruta `/asistencia/registro`: selecciona un horario y una impartición (bloque y fecha), consulta a los estudiantes con asignación vigente y registra o corrige cada estado con `PUT`. La fila se bloquea mientras se guarda; los errores de permisos (`403`) y de asignación (`409`) se muestran en la fila afectada.
- **Mi asistencia (estudiante),** ruta `/asistencia/mi`: consulta únicamente sus propios registros con filtros de horario, bloque, fecha o rango, y estado. Es de solo lectura. El listado general devuelve registros existentes; no permite inferir que la falta de un registro sea una ausencia.
- **Consulta de asistencia (jefe),** ruta `/asistencia/consulta`: consulta el historial con filtros de estudiante, horario, bloque, fechas y estado. Si especifica horario, bloque y fecha exacta, puede consultar un estudiante directamente (incluido el caso `estado: null`) o listar toda la impartición con estudiantes sin registro. Las combinaciones de filtros del historial usan `/api/asistencias`, que devuelve solo registros existentes. Es de solo lectura.

Las pantallas consultan `/api/sesion` para decidir qué vistas y acciones mostrar. Si no puede comprobarse la sesión, no se habilitan acciones; el servidor vuelve a comprobar el acceso en cualquier caso. La navegación presenta el enlace de registro al coordinador, la consulta propia al estudiante y la consulta global al jefe de departamento.

Cómo se muestra cada estado. Se usa la insignia `.badge` de `ui.css` con un modificador por estado, como `.badge--libre` y `.badge--ocupada`, y los colores salen de los tokens de `index.css`. El tema solo define un color de estado (`--danger`), así que el ámbar y el azul se definen en `estadoAsistencia.css`, sin tocar el tema global. Ningún estado depende solo del color: todos llevan texto y una marca propia antes del texto.

| Valor                 | Texto         | Clase                  | Color                                         | Marca                      |
| --------------------- | ------------- | ---------------------- | --------------------------------------------- | -------------------------- |
| `null` (sin registro) | Sin registrar | `badge--sinRegistro`   | `--text` sin relleno, con borde discontinuo   | Círculo hueco discontinuo  |
| `presente`            | Presente      | `badge--presente`      | `--accent` sobre `--accent-bg` (como `libre`) | Círculo lleno              |
| `ausente`             | Ausente       | `badge--ausente`       | `--danger` sobre `#fbe9e7` (como `ocupada`)   | Cuadrado lleno             |
| `tardanza`            | Tardanza      | `badge--tardanza`      | Ámbar `#8a5a00` sobre `#fbf1dc`               | Medio círculo              |
| `justificada`         | Justificada   | `badge--justificada`   | Azul `#2c5d8a` sobre `#e6eef6`                | Círculo hueco              |

El valor de la clase es el que devuelve `estadoVisual()`:

```tsx
<span className={`badge badge--${estadoVisual(estado)}`}>
  {ETIQUETAS_ESTADO[estadoVisual(estado)]}
</span>
```

El componente que lo use debe importar `estadoAsistencia.css`. Todas las insignias miden lo mismo que las existentes y superan el contraste mínimo AA (4,5:1).

La interfaz nunca presenta «Sin registrar» como «Ausente»: no usa `ausente` como valor por defecto y los contadores de ambos se muestran por separado.

Errores en pantalla: `400` muestra el mensaje de validación; `409` y `403` se muestran en la fila al registrar; `401` informa que la sesión no es válida; `404` indica que el horario, la impartición o el estudiante ya no existen. Los errores de las consultas se presentan con el componente común de error y permiten reintentar.

## Fuera de alcance de esta tarea

- Reportes de asistencia y desempeño (M6-29, #110) y sincronización del histórico analítico (M6-30, #111).
- Justificantes, observaciones y otros datos del registro que no estén en el diseño.
- Eliminar registros de asistencia.

## Decisiones de implementación

- **Fechas futuras:** se admiten; no se añade una restricción temporal en el frontend.
- **Registro por lote:** se realiza una petición `PUT` por estudiante; no existe una operación de guardado por lote.
- **Fecha, autor y observaciones:** el diseño incluye la fecha de registro, pero no el autor ni observaciones. Estos datos no forman parte de los datos expuestos por el contrato.
- **Concurrencia:** las operaciones simultáneas sobre el mismo registro se serializan por estudiante; prevalece la última confirmada.
- **Nombre del estudiante:** el nombre mostrado en la lista corresponde al nombre de persona existente.
