# Cuentas: lo que el panel de administración asume

Tarea M6-03. Complementa [cuentas.md](endpoints/cuentas.md), que describe lo
implementado en M6-02 (#83).

## Qué hace hoy el panel (`/cuentas`, solo administrador)

- Crear la cuenta de una persona existente: `POST /api/cuentas`.
- Consultar una cuenta por su identificador: `GET /api/cuentas/{id}`.
- Activar o desactivar: `PUT /api/cuentas/{id}/estado`.
- Restablecer la contraseña: `PUT /api/cuentas/{id}/contrasena`.

La contraseña solo se envía en el momento; el formulario la vacía al enviar y
no se vuelve a mostrar. La interfaz oculta `/cuentas` a quien no es
administrador, pero el control real es de la API (`401` sin sesión, `403` sin
permiso).

## Pendiente del backend (#84)

El panel no puede cumplir por completo los criterios de M6-03 hasta que existan:

1. **Listado de cuentas.** `GET /api/cuentas`, paginado, con filtro opcional
   `personaId`, que devuelva `CuentaResumen`
   (`id`, `usuario`, `personaId`, `activa`, `esAdministradora`).
   Hoy, tras crear una cuenta, su identificador solo está disponible en la
   respuesta del `POST`; si se pierde, no hay forma de recuperarlo desde la
   interfaz. Con el listado, el panel mostraría los vínculos y qué personas
   tienen cuenta.
2. **Alta de persona y cuenta en un único proceso**, atómica (sin altas
   parciales). Hoy hay que crear la persona y después su cuenta en dos
   llamadas.
