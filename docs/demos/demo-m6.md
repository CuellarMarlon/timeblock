# Demostración integral de M6

## Alcance y entorno

Este recorrido registra datos, crea cuentas demo, prueba autenticación y permisos,
genera y valida horarios, asigna estudiantes, registra asistencia, gestiona una
solicitud, consulta reportes y exporta PDF. Con ClickHouse habilitado también
espera y verifica los agregados históricos. La carga de datos se hace por la API.

Ejecutarlo únicamente contra una base **de demostración descartable**, no contra
datos reales. El script usa nombres conocidos y un período semestral reproducible;
no borra información preexistente.

## Preparar una base aislada

1. Arrancar PostgreSQL y ClickHouse con Compose.
2. Crear una base PostgreSQL de demostración distinta de `timeblock`, aplicar las
   migraciones y crear una cuenta administrativa con credenciales de demo.
3. Configurar la API para esa base mediante `ConnectionStrings:Timeblock` o
   `ConnectionStrings__Timeblock`; configurar CORS para el origen local del
   frontend y ejecutar la API con el perfil HTTP.
4. Para la etapa OLAP, preparar un database ClickHouse separado con las tablas
   del almacén. Activar `Analitica:Sincronizacion:Habilitada`; para esta demo se
   recomienda configurar un intervalo corto. La opción de origen ClickHouse debe
   apuntar al database aislado.
5. Ejecutar el frontend en otra terminal.

No usar credenciales de desarrollo o producción en la demostración. El script
requiere las credenciales de la cuenta administradora y una contraseña para
cuentas demo, por variables de entorno. Opcionalmente se pueden fijar usuarios y
contraseñas específicos para cada perfil con variables
`TIMEBLOCK_DEMO_<PERFIL>_USUARIO` y `TIMEBLOCK_DEMO_<PERFIL>_CONTRASENA`.

## Cargar y recorrer

Ejemplo en Bash, desde la raíz del repositorio:

```bash
export TIMEBLOCK_DEMO_ADMIN_USUARIO='admin-demo'
read -r -s -p 'Contraseña de la administradora demo: ' TIMEBLOCK_DEMO_ADMIN_CONTRASENA
export TIMEBLOCK_DEMO_ADMIN_CONTRASENA
read -r -s -p 'Contraseña para las cuentas demo: ' TIMEBLOCK_DEMO_CONTRASENA
export TIMEBLOCK_DEMO_CONTRASENA
node scripts/demo/cargar-datos-demo.mjs --api http://localhost:5131
unset TIMEBLOCK_DEMO_ADMIN_CONTRASENA TIMEBLOCK_DEMO_CONTRASENA
```

En PowerShell se pueden definir las mismas variables con `$env:...` y ejecutar el
script con `node`. Al terminar, iniciar sesión con las cuentas demo impresas por
el script y recorrer las pantallas de estudiante, coordinador, jefe y
administrador. El script carga dos programas y horarios, aprueba ambos,
asigna estudiantes y registra estados variados de asistencia. Crea y rechaza una
solicitud de cambio, verifica los cinco reportes y exportaciones permitidas.

Para esperar hasta 120 segundos a que ClickHouse publique los datos y comprobar
el reporte histórico con ese snapshot:

```bash
TIMEBLOCK_DEMO_ESPERAR_SINCRONIZACION=1 node scripts/demo/cargar-datos-demo.mjs --api http://localhost:5131
```

Las contraseñas existentes de cuentas demo no se restablecen: si la carga ya
existe, proporcionar sus contraseñas actuales. En una base descartable se puede
recrear la base de demo si se necesitan credenciales nuevas; nunca ejecutar
limpiezas destructivas sobre una base compartida.

## Comprobaciones y evidencia

- El script es repetible y registra qué entidades ya existían.
- Verifica respuestas esperadas de generación, validación, revisión,
  asignaciones, asistencia, solicitudes, reportes y PDF.
- `bash scripts/clickhouse/test-sync.sh` crea y elimina bases temporales propias,
  y prueba carga inicial, agregados, fallo del destino, conservación del snapshot,
  recuperación, idempotencia y lectura del reporte mediante ClickHouse.
- `TIMEBLOCK_TEST_CONNECTION` debe apuntar a otra base de pruebas independiente
  para la suite backend.
- La medición RNF01 vigente usa TestServer, PostgreSQL real, 100 solicitudes y
  concurrencia de 10. No incluye navegador, red de producción, grandes volúmenes
  ni varias instancias; repetir esas condiciones antes de extrapolar.

## Registro de ejecución automatizada

### Corrección de exportación personal

Se repitió el recorrido desde la fase `fase/cierre-m6-11-exportaciones-completas`
con PostgreSQL y ClickHouse descartables y sincronización habilitada. Los cinco PDF
de reportes (que cubren las seis demandas de la orientación) respondieron para
coordinador y jefe; las cinco peticiones del estudiante fueron rechazadas con 403.
La exportación personal del estudiante respondió correctamente y se verificó su
contenido y aislamiento frente a otro estudiante mediante una prueba de sesiones
reales y PostgreSQL. El recorrido también obtuvo los nueve rechazos esperados.
La suite backend sumó 1.147 pruebas aprobadas, sin omisiones. Esta ejecución no
incluyó un recorrido visual de la interfaz.

Ejecución en entorno local aislado el **17-12-2026**, desde la fase local de cierre
M6, con bases PostgreSQL y ClickHouse temporales; ambas se eliminaron al terminar.
No se usaron datos de la instancia normal de desarrollo.

| Comprobación | Resultado |
| --- | --- |
| Recorrido de `cargar-datos-demo.mjs` con sesiones reales | Correcto: 47 entidades, dos horarios aprobados, asignaciones y asistencia, solicitud creada/revisada/rechazada, reportes y PDF por perfil. |
| Rechazos esperados | 9 de 9 dieron el estado esperado (400, 404, 409, 409, 400, 403, 409, 409, 405; incluye matrícula repetida y bloque duplicado). |
| ClickHouse en el recorrido | Reportes RF38/RF40/RF41 recibieron snapshot, mostraron resultados y el PDF de asistencia respondió PDF. |
| Suite backend con `TIMEBLOCK_TEST_CONNECTION` | Domain 288, Application 378, Infrastructure 170, API 311: 1.147 aprobadas, 0 fallidas, 0 omitidas. |
| Suite frontend | 58 archivos, 457 pruebas aprobadas, 0 fallidas. |
| Frontend lint, formato y build | Correctos. |
| `scripts/clickhouse/test-model.sh` | Correcto: claves, deduplicación, dimensiones y conteos. |
| `scripts/clickhouse/test-sync.sh` | Correcto: carga completa, agregados, fallo de destino, snapshot conservado, recuperación, idempotencia y consulta de reportes desde ClickHouse/API. |
| RNF01, 100 solicitudes concurrentes, lotes de 10 | Sin caché: p50 66,4 ms, p95 180,0 ms, max 242,1 ms. Con caché: p50 38,6 ms, p95 48,9 ms, max 50,8 ms. |

Los resultados verifican el escenario local aislado, no una instalación productiva.
La medición RNF01 no incluye red real, navegador, volúmenes grandes o varias
instancias. Las credenciales demo y el usuario son temporales de la prueba; no se
registran aquí.

## Versiones y límites

La ejecución verifica los flujos por API y las vistas mediante pruebas frontend.
No se hizo un rediseño visual: UI/UX queda para una fase posterior.

| Dato | Resultado |
| --- | --- |
| Integración anterior | `integracion/cierre-m6` fusionada localmente en `develop`, commit `e59752e`; #107 se reabrió para verificar la corrección de exportación. |
| Versiones | .NET SDK 10.0.401, Node 24.21.0, pnpm 12.10.1, PostgreSQL 18.6, ClickHouse 26.8.1. |
| Suite backend | 1.147 aprobadas, 0 fallidas, 0 omitidas con base aislada. |
| Suite frontend | 457 aprobadas en 58 archivos; lint, formato y build correctos. |
| RNF01 | Medición en TestServer y base local; sin navegador/red real, varias instancias ni volumen productivo. |
| RF42 | Usa el grupo actual del estudiante; no existe historial de grupos en el modelo. |
