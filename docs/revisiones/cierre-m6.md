# Matriz de cierre M6

La línea base inicial fue `d5335f6`; la verificación de cierre se ejecuta en la
rama integradora local `integracion/cierre-m6`. **Pendiente de verificar** indica
que aún falta evidencia individual, no que necesariamente falte implementación.
Actualizar resultados y limitaciones conforme se complete la fase de
[`plan-cierre-funcional-m6.md`](../planificacion/plan-cierre-funcional-m6.md).

## Requerimientos funcionales

| Requisito | Alcance | Estado y evidencia de cierre |
| --- | --- | --- |
| RF01 | Personas | Implementado; endpoints, panel administrativo y pruebas de personas (`PersonasEndpointsTests`, `PersonasPanel.test.tsx`). |
| RF02 | Perfiles y atributos | Implementado; contratos de personas, validaciones de Domain/API y pruebas de perfiles. |
| RF03 | Coordinador asignado | Implementado; perfil estudiante, persistencia y consulta de persona. |
| RF04 | Autorizaciones | Implementado; vigencia, permisos separados, administración y pruebas de integración/concurrencia. |
| RF05 | Programas | Implementado; catálogo API/UI y pruebas de catálogo. |
| RF06 | Asignaturas | Implementado; catálogo, asociación/desasociación y pruebas de integridad. |
| RF07 | Matrículas | Implementado; alta, consulta, baja protegida y pruebas PostgreSQL/API. |
| RF08 | Registrar bloques | Implementado; creador, descripción, API/UI y pruebas. |
| RF09 | Clasificar bloques propios | Implementado; identidad de sesión y restricción del creador en API/persistencia. |
| RF10 | Bloques por programa | Implementado; asociación y RII03 con pruebas de concurrencia. |
| RF11 | Duplicidad de bloques | Implementado; normalización/índice único y pruebas del dominio/BD/API. |
| RF12 | Criterios de generación | Implementado; formulario y contrato de parámetros del generador. |
| RF13 | Generación automática | Implementado; búsqueda de dominio, autorización RII01, errores y pruebas. |
| RF14 | Datos generados | Implementado; parámetros persistidos, respuesta y consulta de horarios. |
| RF15 | Bloques de otros coordinadores | Implementado; bloques asociados a programa utilizables por coordinador autorizado. |
| RF16 | Imparticiones | Implementado; fecha/hora/aula en `BLOQUE_EN_HORARIO` y restricciones. |
| RF17 | Solapamientos | Implementado; exclusión PostgreSQL y pruebas concurrentes. |
| RF18 | Revisión por jefe | Implementado; registro inmutable y endpoints UI/API. |
| RF19 | Aprobación o regeneración | Implementado; flujo de revisión y criterios de regeneración. |
| RF20 | Relación con revisión | Implementado; clave a revisión y sustituto atómico. |
| RF21 | Validación autorizada | Implementado; autorización concreta histórica y validación transaccional. |
| RF22 | Estados y registros | Implementado; transiciones, validaciones, revisiones y restricciones SQL. |
| RF23 | Asignación a matriculados | Implementado; asignación múltiple y restricciones de matrícula/estado. |
| RF24 | Asignaciones incompatibles | Implementado; vigencias semiabiertas y RII08 con bloqueo. |
| RF25 | Horarios propios por programa | Completo; `MisHorariosPage`/`GET /api/mis-horarios/{id}`. Pruebas frontend, API, sesión/PostgreSQL y asignación histórica; recorrido demo automatizado. |
| RF26 | Horarios por coordinador | Implementado; filtro de programas atendidos antes de consultar. |
| RF27 | Disponibilidad y ocupación | Implementado; endpoints/pantalla y medición RNF01 en `docs/rendimiento/disponibilidad.md`. |
| RF28 | Registrar asistencia | Implementado; impartición y vigencia comprobadas por RII05. |
| RF29 | Consultar asistencia | Implementado; alcance estudiante/coordinador/jefe, incluye ausencia de registro. |
| RF30 | Solicitudes de cambio | Implementado; creación propia con asignación vigente y motivo. |
| RF31 | Apoyo adicional | Implementado; coordinadores elegibles y cambio de apoyo. |
| RF32 | Resolver solicitudes | Implementado; revisión, estados, resultado y resolutor autenticado. |
| RF33 | Cambio de asignaciones | Implementado; transacción de cierre y nueva asignación, pruebas de fallo. |
| RF34 | Consultar solicitudes propias | Implementado; alcance por identidad y pruebas de API/UI. |
| RF35 | Horarios generados | Completo; API/UI, programa obligatorio, filtros, orden, paginación y PDF. Probado y recorrido demo. |
| RF36 | Bloques más impartidos | Completo; se adapta la respuesta de lista; filtros, ranking, orden, gráficos y PDF. Probado y recorrido demo. |
| RF37 | Horarios validados | Completo; coordinador obligatorio, fechas/programa, orden y PDF. Probado y recorrido demo. |
| RF38 | Desempeño por horario | Completo; agregado ClickHouse por horario/complejidad, interfaz y PDF; integración real PostgreSQL/ClickHouse. |
| RF39 | Comparación de programas | Completo; varios programas, respuesta lista, distribuciones anidadas, equilibrio, orden y PDF. |
| RF40 | Correlación | Completo; Pearson en ClickHouse; `null` no se convierte a cero; interfaz/gráfico/PDF. |
| RF41 | Mayor inasistencia | Completo; top diez calculado en ClickHouse con programa, creador y tasa; interfaz/gráfico/PDF. |
| RF42 | Solicitantes y grupos | Completo según acuerdo: grupo actual; cruce PostgreSQL, interfaz y PDF. No hay historial de grupos. |
| RF43 | Tablas y gráficos | Completo; tablas/gráficos de reportes principales y de asistencia, validado con pruebas. |
| RF44 | Ordenación | Completo; tablas principales, subtablas anidadas y asistencia; nulos al final. |
| RF45 | Exportación PDF | Cinco PDFs cubren las seis demandas (el de asistencia agrupa RF38 y RF40–RF42); demo aislada verifica descarga por coordinador y jefe y denegación al estudiante. Todos los perfiles cuentan con exportaciones autorizadas; la vista personal del estudiante incluye horarios, asistencia y solicitudes, con prueba de contenido propio y exclusión de datos ajenos. |
| RF46 | Sincronización histórica | Completo; prueba E2E `scripts/clickhouse/test-sync.sh`: agregados, fallo, snapshot, recuperación e idempotencia. |

## Requerimientos informacionales y restricciones

| Requisitos | Alcance | Estado y evidencia de cierre |
| --- | --- | --- |
| RI01–RI07 | Personas, autorizaciones y catálogos | Implementados en entidades, esquema, contratos y pruebas completas; la demo crea perfiles, catálogo, permisos y matrículas. |
| RI08 | No aparece en el PDF | No aplicable; conservar la discontinuidad de numeración. |
| RI09–RI16 | Bloques, horarios e imparticiones | Implementados en modelo, persistencia y consultas; demo genera horarios completos; suite PostgreSQL comprueba integridad. |
| RI17–RI24 | Revisión, validación y asignaciones | Implementados y probados; RF25 añade consulta de horarios propios al estudiante. |
| RI25–RI31 | Asistencia y solicitudes | Implementados; distinción falta de registro, estados y relaciones probados con PostgreSQL/API. |
| RI32–RI40 | Reportes, gráficos y exportación | Implementados en reportes API/UI y PDF; permisos y filtros probados. |
| RI41 | Almacén histórico | ClickHouse independiente, claves agregadas, sync E2E, reportes RF38/40/41 leen OLAP. |
| RNF01 | Disponibilidad < 1 segundo | Medición HTTP real de 100 solicitudes concurrentes en entorno controlado bajo 1 s; pendiente repetir con carga productiva y varias instancias. |
| RNF02 | Almacenamiento y análisis ClickHouse | RF38/RF40/RF41 agregan/correlacionan/top-N en ClickHouse; PostgreSQL aporta nombres y RF42 usa solicitudes/grupos actuales. E2E real verificado; falta medir carga con volumen representativo. |
| RNF03 | Arquitectura y facilidad de prueba | Backend 1.147/1.147 y frontend 457/457 pasan; dependencias ClickHouse aisladas en Infrastructure. |
| RII01–RII04 | Autorizaciones, compatibilidad y solapes | Suite completa pasa; triggers/restricciones PostgreSQL incluyen pruebas de concurrencia. |
| RII05–RII08 | Asistencia, solicitudes y asignaciones | Suite completa pasa; endpoints, PostgreSQL y sesión real cubren vigencias/transacciones. |
| ESQUEMA_LLAVE | Tabla física y pérdida nula | Decisión confirmada: conservar vacía con clave/referencias, no crear filas sin semántica. La propiedad de pérdida nula se limita al esquema formal, no a una instancia operativa de U. |
