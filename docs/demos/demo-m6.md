# Datos de demostración

El script `scripts/demo/cargar-datos-demo.mjs` carga datos a través de la API, crea cuentas de ejemplo y recorre generación, validación y revisión de horarios, asignaciones, asistencia, solicitudes, reportes y exportación a PDF.

## Preparación

1. Prepara una base PostgreSQL de demostración independiente y aplica las migraciones siguiendo el [README](../../README.md).
2. Configura la API para usar esa base, crea una cuenta administradora de demostración y arranca la API con el perfil HTTP.
3. Para consultar la interfaz, inicia también el frontend.

El script crea datos persistentes; usa una base de demostración descartable. Si quieres comprobar la sincronización analítica, configura también un almacén ClickHouse independiente y habilita la sincronización como se explica en el [modelo analítico](../analitica/modelo-almacen-clickhouse.md).

## Ejecución

Desde la raíz, en Bash:

```bash
export TIMEBLOCK_DEMO_ADMIN_USUARIO='admin-demo'
read -r -s -p 'Contraseña de la administradora demo: ' TIMEBLOCK_DEMO_ADMIN_CONTRASENA
export TIMEBLOCK_DEMO_ADMIN_CONTRASENA
read -r -s -p 'Contraseña para las cuentas demo: ' TIMEBLOCK_DEMO_CONTRASENA
export TIMEBLOCK_DEMO_CONTRASENA
node scripts/demo/cargar-datos-demo.mjs --api http://localhost:5131
unset TIMEBLOCK_DEMO_ADMIN_CONTRASENA TIMEBLOCK_DEMO_CONTRASENA
```

Se pueden configurar usuarios y contraseñas por perfil con `TIMEBLOCK_DEMO_<PERFIL>_USUARIO` y `TIMEBLOCK_DEMO_<PERFIL>_CONTRASENA`. El script no restablece contraseñas de cuentas existentes; si ya existen, proporciona sus credenciales actuales.

Para esperar hasta 120 segundos a la sincronización con ClickHouse y comprobar el reporte histórico, define `TIMEBLOCK_DEMO_ESPERAR_SINCRONIZACION=1` al ejecutar el script.
