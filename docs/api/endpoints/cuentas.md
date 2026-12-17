# Cuentas

**Tarea:** cuentas e inicio de sesión, [#83](https://github.com/CuellarMarlon/timeblock/issues/83).  
**Acuerdos:** [identidad y permisos](../../reglas/identidad-y-permisos-m6.md).

Estas operaciones requieren una sesión de **administrador**: sin sesión responden `401` y con otro perfil, `403`. La cuenta administrativa inicial se crea o recupera mediante los comandos locales del [README](../../../README.md#cuenta-administrativa-inicial), no con un endpoint público.

## Crear cuenta de una persona existente

`POST /api/cuentas`

```json
{ "personaId": "uuid", "usuario": "ana", "contrasena": "contraseña inicial" }
```

La persona debe existir y estar activa. Se guarda un hash, no la contraseña original. La respuesta `201` incluye `Location` y datos que no contienen el hash:

```json
{ "id": "uuid", "usuario": "ana", "personaId": "uuid", "activa": true }
```

- `400`: identificador, usuario o contraseña ausentes o inválidos.
- `404`: persona inexistente.
- `409`: persona inactiva, usuario ya utilizado o persona que ya tiene cuenta.

## Listar cuentas

`GET /api/cuentas?page=1&pageSize=20&personaId=<uuid>`

Todos los parámetros son opcionales. `page` comienza en 1, `pageSize` admite
entre 1 y 100 y `personaId` filtra por la persona vinculada antes de paginar.
El listado incluye la cuenta administrativa, cuya `personaId` es `null`.
Se ordena por usuario y, para desempatar, por identificador.

```json
{
  "items": [
    { "id": "uuid", "usuario": "ana", "personaId": "uuid", "activa": true, "esAdministradora": false }
  ],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1
}
```

Responde `400` si la paginación o el identificador son inválidos. No devuelve
contraseñas ni hashes.

## Crear persona y cuenta conjuntamente

`POST /api/cuentas/persona`

```json
{
  "persona": {
    "nombre": "Ana",
    "perfil": { "tipo": "coordinador", "especialidad": "Informática" }
  },
  "usuario": "ana",
  "contrasena": "contraseña inicial"
}
```

El objeto `persona` tiene la misma estructura y validaciones que
`POST /api/personas`, incluidos los perfiles `estudiante`, `coordinador` y
`jefeDepartamento`. El usuario debe ser único. El alta es atómica: persona,
perfil y cuenta se guardan juntos o no se guarda ninguno, también ante un
conflicto de usuario concurrente.

La respuesta `201` incluye `Location` apuntando a `GET /api/cuentas/{id}` y:

```json
{
  "persona": {
    "id": "uuid",
    "nombre": "Ana",
    "perfil": { "tipo": "coordinador", "especialidad": "Informática" },
    "activo": true
  },
  "cuenta": { "id": "uuid", "usuario": "ana", "personaId": "uuid", "activa": true }
}
```

Responde `400` por datos inválidos, `404` si no existe el coordinador indicado
para un estudiante y `409` si el usuario ya está utilizado. La contraseña no
se incluye en la respuesta.

### Integración del panel (#84)

El frontend puede utilizar el listado para mostrar vínculos y abrir la gestión
de una cuenta sin introducir manualmente su ID, y el alta conjunta para crear
persona y cuenta en un solo envío. Al vincular una persona existente, debe
utilizar búsqueda o paginación de `GET /api/personas` en lugar de limitar el
selector a las primeras 100 personas. En ambos formularios debe mostrar los
errores recibidos y limpiar el campo de contraseña tras la respuesta.

## Consultar y administrar

| Método y ruta | Resultado |
| --- | --- |
| `GET /api/cuentas/{id}` | Devuelve identificador, usuario, persona, estado y si es administradora, sin el hash. |
| `PUT /api/cuentas/{id}/estado` | Recibe `{"activa":false}` o `{"activa":true}`; responde `204`. |
| `PUT /api/cuentas/{id}/contrasena` | Recibe `{"nueva":"..."}` y restablece la contraseña; responde `204`. |

Un ID vacío o datos obligatorios inválidos responden `400`; una cuenta inexistente, `404`. Cambiar el estado o restablecer la contraseña actualiza la versión de seguridad e invalida las sesiones anteriores. Repetir el mismo estado sin cambiarlo no invalida sesiones.
