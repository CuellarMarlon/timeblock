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

Crear persona y cuenta en un único proceso, junto con el listado administrativo de cuentas, se aborda en #84.

## Consultar y administrar

| Método y ruta | Resultado |
| --- | --- |
| `GET /api/cuentas/{id}` | Devuelve identificador, usuario, persona, estado y si es administradora, sin el hash. |
| `PUT /api/cuentas/{id}/estado` | Recibe `{"activa":false}` o `{"activa":true}`; responde `204`. |
| `PUT /api/cuentas/{id}/contrasena` | Recibe `{"nueva":"..."}` y restablece la contraseña; responde `204`. |

Un ID vacío o datos obligatorios inválidos responden `400`; una cuenta inexistente, `404`. Cambiar el estado o restablecer la contraseña actualiza la versión de seguridad e invalida las sesiones anteriores. Repetir el mismo estado sin cambiarlo no invalida sesiones.
