# Bloques de contenido

**Requisitos relacionados:** RF08–RF11, RF15, RI09–RI11, RII03; M6-28 (#109) para los bloques ya utilizados en horarios.  
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).

Un bloque contiene una descripción, una asignatura, el coordinador creador, un tipo de actividad, una complejidad y cero o más programas donde puede utilizarse.

Se requiere sesión de coordinador. El listado incluye sus propios bloques y los asociados a programas que atiende, con filtrado previo a la paginación. Solo el creador puede editar, cambiar el estado o eliminar su bloque; para asociarlo o desasociarlo también debe atender el programa. Al crear, `coordinadorId` debe coincidir con la persona autenticada. Un recurso o programa fuera de alcance responde `403`.

## Endpoints

| Método y ruta | Resultado |
|---|---|
| `POST /api/bloques` | Crea un bloque con sus asociaciones iniciales a programas. |
| `GET /api/bloques` | Lista bloques; filtros opcionales `programaId`, `asignaturaId`, `coordinadorId`, `tipoActividad`, `nivelComplejidad`. |
| `GET /api/bloques/{bloqueId}` | Consulta bloque y programas asociados. |
| `PUT /api/bloques/{bloqueId}` | Actualiza descripción, actividad, complejidad o asignatura. |
| `DELETE /api/bloques/{bloqueId}` | Elimina un bloque sin registros relacionados. |
| `PUT /api/bloques/{bloqueId}/programas/{programaId}` | Asocia el bloque con un programa; idempotente. |
| `DELETE /api/bloques/{bloqueId}/programas/{programaId}` | Desvincula el bloque de un programa si ningún horario de ese programa lo utiliza. |

Crear bloque:

```json
{
  "descripcion": "Introducción a las bases de datos",
  "tipoActividad": "teoria",
  "nivelComplejidad": "medio",
  "asignaturaId": "uuid",
  "coordinadorId": "uuid",
  "programasIds": ["uuid"]
}
```

Respuesta `201 Created`:

```json
{
  "id": "uuid",
  "descripcion": "Introducción a las bases de datos",
  "tipoActividad": "teoria",
  "nivelComplejidad": "medio",
  "asignaturaId": "uuid",
  "coordinadorId": "uuid",
  "programasIds": ["uuid"]
}
```

## Reglas y validaciones

- `tipoActividad`: `teoria`, `practica` o `laboratorio`.
- `nivelComplejidad`: `bajo`, `medio` o `alto`.
- Descripción, asignatura, coordinador y tipo de actividad son obligatorios.
- La asignatura y el coordinador deben existir; el coordinador debe tener el perfil correspondiente.
- Para asociar un bloque a un programa, la asignatura del bloque debe pertenecer al programa (RII03).
- El creador se guarda para atribución funcional y el `coordinadorId` recibido debe coincidir con la persona autenticada.
- Bloques creados por otro coordinador se pueden utilizar si están asociados al programa (RF15).
- Un bloque incluido en algún horario conserva su asignatura, tipo de actividad y complejidad; solo puede corregirse su descripción. Para otra clasificación se crea un bloque nuevo y, si procede, se inactiva el anterior. Véase [bloques utilizados](../../revisiones/bloques-utilizados-m6.md).

## Duplicidad técnica

La clave lógica de duplicidad es asignatura + tipo de actividad + descripción normalizada. La normalización acordada para M4:

1. Quitar espacios iniciales y finales.
2. Reemplazar cada secuencia de espacios en blanco por un espacio.
3. Comparar sin distinguir mayúsculas y minúsculas.
4. Conservar los acentos.

La normalización y la restricción de unicidad deben aplicarse en el dominio/persistencia, no solo en el formulario. La detección semántica de descripciones distintas con contenido parecido queda fuera de M4.

## Notas de implementación

- `PUT /api/bloques/{bloqueId}/programas/{programaId}` responde `204 No Content`, también cuando la asociación ya existía. Repetirla no crea duplicados ni produce error.
- `DELETE /api/bloques/{bloqueId}` responde `204` al eliminar, `404` si no existe y `409` si tiene relaciones. Un UUID vacío responde `400`.
- `DELETE /api/bloques/{bloqueId}/programas/{programaId}` responde `204` al desvincular, `404` si la relación no existe y `409` si un horario del programa utiliza el bloque. No elimina el bloque ni el programa. UUID vacíos responden `400`.
- `PUT /api/bloques/{bloqueId}` acepta cualquiera de `descripcion`, `tipoActividad`, `nivelComplejidad` y `asignaturaId`. Los datos que no se envíen se conservan y debe enviarse al menos uno. Cambiar la asignatura exige que todos los programas asociados al bloque la incluyan (RII03). Enviar el mismo valor que ya tiene no cuenta como cambio.
- `GET /api/bloques` usa la paginación común (`page`, `pageSize`) y ordena por descripción normalizada. Los filtros informados se combinan con "y". Un `programaId` atendido sin bloques devuelve una página vacía; uno fuera del alcance responde `403`.
- La asignatura se valida antes que los programas, y estos antes que la duplicidad. Si un bloque en horarios cambia de clasificación, la existencia de la nueva asignatura (`404`) se comprueba antes que su uso (`409`).
- PostgreSQL rechaza también los cambios de clasificación de bloques utilizados que lleguen a la vez que el alta de un horario.
- La identidad y el perfil del coordinador se comprueban antes de ejecutar el caso de uso.

## Errores esperados

- `400`: enum inválido, descripción vacía o asociación incompatible.
- `401`: falta una sesión válida.
- `403`: el perfil, la autoría o el programa no permiten la operación.
- `404`: asignatura, coordinador, programa o bloque inexistente.
- `409`: bloque duplicado, relación duplicada/conflictiva o cambio de asignatura, tipo de actividad o complejidad de un bloque utilizado en horarios.
