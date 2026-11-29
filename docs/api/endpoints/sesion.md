# Sesión

**Tarea:** cuentas e inicio de sesión, [#83](https://github.com/CuellarMarlon/timeblock/issues/83).  
**Acuerdos:** [identidad y permisos](../../reglas/identidad-y-permisos-m6.md).  
**Convenciones:** [contrato común](../contrato-api.md).

## Inicio de sesión

`POST /api/sesion`

```json
{ "usuario": "ana", "contrasena": "contraseña del usuario" }
```

Con credenciales correctas responde `200`, crea la cookie de sesión y devuelve:

```json
{
  "cuentaId": "uuid",
  "usuario": "ana",
  "rol": "estudiante",
  "personaId": "uuid",
  "nombre": "Ana Pérez"
}
```

Los roles son `administrador`, `estudiante`, `coordinador` y `jefeDepartamento`. La administradora independiente tiene `personaId` y `nombre` nulos. No se devuelve el hash ni la versión de seguridad. El nombre de usuario se consulta sin espacios al inicio y al final; por ahora se distingue entre mayúsculas y minúsculas. Los espacios de la contraseña sí son significativos.

- `400`: usuario o contraseña ausentes.
- `401`: credenciales incorrectas, cuenta inactiva o persona académica inactiva o inexistente. El fallo no identifica cuál fue la causa.
- `409`: ya hay una sesión válida en el navegador; hay que cerrarla antes de iniciar otra.

Si la petición lleva una cookie cuya cuenta cambió de estado o contraseña, la respuesta puede ser `401` y retirar la cookie; se puede volver a intentar con las credenciales actuales.

## Consulta, cierre y cambio de contraseña

| Método y ruta | Resultado |
| --- | --- |
| `GET /api/sesion` | Devuelve los datos de la sesión actual; `401` si no es válida. |
| `DELETE /api/sesion` | Cierra la sesión actual y responde `204`, también si no había sesión. La cookie anterior deja de servir. |
| `PUT /api/sesion/contrasena` | Recibe `{"actual":"...","nueva":"..."}`. Comprueba la contraseña actual, guarda el nuevo hash y responde `204`. |

Para cambiar la contraseña hace falta una sesión válida. Datos ausentes o contraseña actual incorrecta responden `400`. El cambio invalida las sesiones anteriores de la cuenta y cierra la sesión actual: el usuario debe iniciar sesión con la contraseña nueva. Cambiarla es opcional.

## Funcionamiento de la sesión

La cookie `timeblock.sesion` es `HttpOnly`, `SameSite=Strict` y se envía como segura en HTTPS; fuera de desarrollo se exige `Secure`. La sesión caduca tras **30 minutos de inactividad** y se renueva con el uso. El servidor conserva los tickets en memoria y consulta la cuenta y su versión de seguridad en cada petición autenticada. Desactivar una cuenta o cambiar o restablecer su contraseña invalida sus sesiones en la siguiente petición.

El almacenamiento en memoria es para el alcance actual de una sola instancia: reiniciar la API cierra todas las sesiones. No hay sesión compartida entre instancias.

En desarrollo, el navegador debe enviar credenciales y el origen del frontend debe estar en `Cors:AllowedOrigins`. Usar el mismo nombre de host para frontend y API, por ejemplo `localhost` en ambos; mezclar `localhost` y `127.0.0.1` impide enviar una cookie `SameSite=Strict`. El cliente común usa `credentials: "include"`.

Los endpoints existentes aplican los permisos descritos en sus respectivos contratos. Las funciones que todavía no existen, como la consulta de horarios asignados a estudiantes, incorporarán sus permisos al implementarse.
