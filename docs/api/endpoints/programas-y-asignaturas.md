# Programas académicos y asignaturas

**Requisitos relacionados:** RF05–RF06, RI05–RI06.
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).

Se requiere sesión. El administrador gestiona el catálogo; coordinadores y jefes pueden consultarlo. El listado de programas de un coordinador se limita a los programas que atiende antes de paginar; una consulta directa o de asignaturas de otro programa responde `403`. El estudiante no tiene acceso general al catálogo.

## Programas académicos

| Método y ruta | Resultado |
|---|---|
| `POST /api/programas` | Crea un programa. |
| `GET /api/programas` | Lista programas; filtro opcional `nombre`. |
| `GET /api/programas/{programaId}` | Consulta un programa. |
| `PUT /api/programas/{programaId}` | Actualiza nombre y plan de estudios. |
| `DELETE /api/programas/{programaId}` | Elimina un programa sin registros relacionados. |
| `GET /api/programas/{programaId}/asignaturas` | Lista las asignaturas asociadas. |

Crear programa:

```json
{
  "nombre": "Ingeniería Informática",
  "planEstudio": "Plan 2024"
}
```

Respuesta `201 Created`:

```json
{
  "id": "uuid",
  "nombre": "Ingeniería Informática",
  "planEstudio": "Plan 2024"
}
```

## Asignaturas

| Método y ruta | Resultado |
|---|---|
| `POST /api/asignaturas` | Crea una asignatura. |
| `GET /api/asignaturas` | Lista asignaturas; filtro opcional `nombre`. |
| `GET /api/asignaturas/{asignaturaId}` | Consulta una asignatura. |
| `PUT /api/asignaturas/{asignaturaId}` | Actualiza el nombre. |
| `DELETE /api/asignaturas/{asignaturaId}` | Elimina una asignatura sin registros relacionados. |
| `PUT /api/programas/{programaId}/asignaturas/{asignaturaId}` | Asocia la asignatura al programa; idempotente. |
| `DELETE /api/programas/{programaId}/asignaturas/{asignaturaId}` | Desvincula una asignatura de un programa. |

Crear asignatura:

```json
{
  "nombre": "Bases de Datos II"
}
```

Asociar asignatura:

```http
PUT /api/programas/{programaId}/asignaturas/{asignaturaId}
```

Respuesta para una asociación creada o ya existente: `204 No Content`.

## Validaciones

- Nombre y plan de estudio son obligatorios para un programa.
- El nombre de asignatura es obligatorio.
- Programa y asignatura deben existir antes de asociarlos.
- La relación programa-asignatura no puede repetirse.
- El identificador de programa y asignatura no se cambia mediante `PUT`.

## Errores esperados

- `400`: campos obligatorios vacíos o inválidos.
- `404`: programa o asignatura inexistente.
- `409`: duplicidad según restricciones del modelo de datos.

Eliminar un programa devuelve `204` si se elimina, `404` si no existe y `409` si tiene registros relacionados. UUID vacío devuelve `400`.

Eliminar una asignatura devuelve `204` si se elimina, `404` si no existe y `409` si tiene registros relacionados. UUID vacío devuelve `400`.

Se puede desvincular una asignatura de un programa si no hay bloques de esa asignatura asociados al programa (RII03). La operación conserva el programa y la asignatura y responde `204`. Si la relación no existe, responde `404`; si hay bloques que impiden retirarla, responde `409`. Un UUID vacío responde `400`; un identificador con formato inválido no coincide con la ruta y responde `404`.

Las demás operaciones de baja y eliminación se implementan progresivamente según los acuerdos de la issue #66.
