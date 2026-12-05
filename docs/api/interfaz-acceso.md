# Interfaz de acceso y sesión

**Tarea:** M6-27. Usa los contratos de [sesion.md](endpoints/sesion.md).

## Pantallas

- `/login`: inicio de sesión. Valida usuario y contraseña, muestra un mensaje
  propio ante `401` (la API no distingue la causa: credenciales, cuenta o
  persona inactiva) y vacía la contraseña tras cada envío. Si ya hay sesión,
  lleva al inicio.
- `/cuenta` ("Mi cuenta"): usuario, nombre y perfil de la sesión; edad y grupo o
  especialidad si la persona puede consultar su propio perfil. Incluye el cambio
  opcional de contraseña.

## Comportamiento

- Sin sesión válida (`401` en `GET /api/sesion`), el layout lleva a `/login`.
- Cerrar sesión llama a `DELETE /api/sesion` y lleva a `/login`.
- Cambiar la contraseña cierra la sesión (lo hace la API): se lleva a `/login`
  con un aviso.
- El menú se adapta al perfil, pero **solo refleja permisos**: cada endpoint
  los comprueba en el servidor (`401` sin sesión, `403` sin permiso).

## Requisitos de entorno

Frontend y API deben usar el mismo nombre de host (`localhost` en ambos): la
cookie es `SameSite=Strict`.
