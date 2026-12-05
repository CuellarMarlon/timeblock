# Personas, perfiles y autorizaciones

**Requisitos relacionados:** RF01–RF04, RI01–RI04.  
**Convenciones comunes:** [Contrato de la API](../contrato-api.md).

## Acceso

Se requiere sesión. El administrador gestiona personas y autorizaciones. Cada persona puede consultar su propio perfil. Un coordinador puede consultar estudiantes matriculados en sus programas atendidos y coordinadores con quienes comparte un programa vigente; el listado se filtra antes de paginar. El jefe puede listar coordinadores para identificar creadores, pero no el directorio completo. Los coordinadores pueden consultar solo sus propias autorizaciones; los cambios corresponden al administrador.

## Crear una persona con un perfil

`POST /api/personas`

El perfil se crea junto con la persona para evitar personas sin perfil o personas con perfiles múltiples. El `tipo` determina los campos de `perfil`.

### Estudiante

```json
{
  "nombre": "Ana Pérez",
  "perfil": {
    "tipo": "estudiante",
    "edad": 20,
    "grupo": "C311",
    "coordinadorId": "uuid"
  }
}
```

### Coordinador

```json
{
  "nombre": "Luis García",
  "perfil": {
    "tipo": "coordinador",
    "especialidad": "Bases de datos"
  }
}
```

### Jefe de departamento

```json
{
  "nombre": "María Rodríguez",
  "perfil": {
    "tipo": "jefeDepartamento"
  }
}
```

Respuesta `201 Created`:

```json
{
  "id": "uuid",
  "nombre": "Ana Pérez",
  "perfil": {
    "tipo": "estudiante",
    "edad": 20,
    "grupo": "C311",
    "coordinadorId": "uuid"
  }
}
```

## Consultar y actualizar personas

| Método y ruta | Resultado |
|---|---|
| `GET /api/personas` | Lista paginada; filtro opcional `nombre` y `tipoPerfil`. |
| `GET /api/personas/{personaId}` | Persona y su único perfil. |
| `PUT /api/personas/{personaId}` | Actualiza los datos comunes de la persona. |
| `PUT /api/personas/{personaId}/perfil` | Actualiza los campos del perfil existente; no cambia su tipo. |

El `PUT` de perfil requiere el mismo tipo que ya tiene la persona. Ejemplo de actualización de perfil de estudiante:

```json
{
  "tipo": "estudiante",
  "edad": 21,
  "grupo": "C312",
  "coordinadorId": "uuid"
}
```

Para coordinador, el cuerpo usa `{"tipo":"coordinador","especialidad":"..."}`; para jefe de departamento, `{"tipo":"jefeDepartamento"}`.

El identificador y el tipo de perfil no se cambian con `PUT`. Una conversión de perfil requiere una regla explícita y queda fuera del contrato M4 inicial.

`DELETE /api/personas/{personaId}` elimina una persona sin dependencias junto con su perfil en una transacción. Responde `204` al eliminar, `404` si no existe, `400` para UUID vacío y `409` si tiene registros relacionados. Si hay conflicto, conserva tanto la persona como su perfil.

## Autorizaciones de coordinador por programa

| Método y ruta | Resultado |
|---|---|
| `POST /api/coordinadores/{coordinadorId}/autorizaciones` | Crea una autorización. |
| `GET /api/coordinadores/{coordinadorId}/autorizaciones` | Lista autorizaciones; filtros opcionales por `programaId` y vigencia. |
| `PUT /api/coordinadores/{coordinadorId}/autorizaciones/{programaId}/{fechaInicio}` | Actualiza fin de vigencia y permisos. |
| `DELETE /api/coordinadores/{coordinadorId}/autorizaciones/{programaId}/{fechaInicio}` | Elimina una autorización que ningún horario utiliza. |

Request:

```json
{
  "programaId": "uuid",
  "fechaInicio": "2026-10-12",
  "fechaFin": null,
  "puedeGenerar": true,
  "puedeValidar": false
}
```

La clave lógica es coordinador + programa + fecha de inicio. `fechaFin` puede ser nula; si existe, no puede ser anterior a `fechaInicio`. Los extremos son inclusivos y se utiliza la fecha UTC del servidor. Para el mismo coordinador y programa no se permiten períodos superpuestos; sí pueden ser consecutivos.

Al eliminar una autorización, la API responde `204`; si no existe, `404`, y si está vigente o un horario la referencia, `409`. Para terminar la atención sin borrar el historial, se actualiza la fecha de fin a hoy conservando los permisos actuales: seguirá vigente hasta el final de hoy en UTC. La fecha de inicio se indica como `YYYY-MM-DD`. Eliminar la autorización no elimina al coordinador ni al programa.

Cuando se cambian los permisos de una autorización vigente, el `PUT` cierra el período actual al final de hoy y crea otro desde mañana con los permisos y la fecha de fin solicitados. Responde con el nuevo período. La autorización anterior conserva sus indicadores y las referencias de los horarios. El cierre y la creación son atómicos.

Si no cambian los permisos, el `PUT` actualiza la fecha de fin de la misma autorización, sin permitir terminarla retroactivamente. Si el período todavía no ha comenzado, puede editarse directamente. No se editan períodos vencidos. Si se solicita cambiar permisos y terminar el período hoy, se responde `409`: se puede cerrar hoy conservando los indicadores y, si se necesita, crear otro período desde mañana.

Si ya existe un período desde mañana, se debe editar ese período directamente; si otro período se cruza con el solicitado, la operación responde `409` y no altera el período anterior. Si un horario usa la autorización, sigue impidiéndose cualquier cambio que invalide la fecha de su creación. Las operaciones concurrentes se protegen en PostgreSQL.

`puedeGenerar` y `puedeValidar` son independientes. Una autorización vigente con ambos en falso sigue permitiendo atender el programa. `VALIDACION` todavía no existe: #94 deberá conservar y proteger también las autorizaciones usadas para validar.

### Datos existentes antes de migrar

La migración `AutorizacionesSinSolapes` se detiene si encuentra períodos superpuestos y no modifica esas filas. Se pueden localizar con esta consulta de solo lectura:

```sql
SELECT a."idCoordinador", a."idPrograma",
       a."fechaInicio" AS inicio_a, a."fechaFin" AS fin_a,
       b."fechaInicio" AS inicio_b, b."fechaFin" AS fin_b
FROM "COORDINADOR_EN_PROGRAMA" a
JOIN "COORDINADOR_EN_PROGRAMA" b
  ON a."idCoordinador" = b."idCoordinador"
 AND a."idPrograma" = b."idPrograma"
 AND a."fechaInicio" < b."fechaInicio"
 AND daterange(a."fechaInicio", a."fechaFin", '[]') &&
     daterange(b."fechaInicio", b."fechaFin", '[]');
```

Cada conflicto debe revisarse antes de aplicar la migración, respetando los horarios que ya referencian esas autorizaciones. No se corrige el historial automáticamente.

## Validaciones

- `nombre`, `grupo`, `especialidad` y los campos obligatorios del perfil no pueden estar vacíos.
- La edad debe ser mayor que cero.
- `coordinadorId` debe referir a una persona con perfil de coordinador.
- El programa de una autorización debe existir.
- Una persona solo puede tener un perfil.
- Si el estudiante requiere coordinador al crearse, se debe crear primero el coordinador.

## Errores esperados

- `400`: perfil desconocido, datos incompletos, edad no positiva o fechas inválidas.
- `404`: persona, coordinador o programa inexistente.
- `409`: persona ya registrada o perfil ya existente para esa persona.
