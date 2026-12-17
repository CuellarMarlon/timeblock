# Matriz de cierre M6

Línea base: `d5335f6`. Esta matriz es un inventario inicial, no una certificación.
**Pendiente de verificar** significa que falta evidencia integral actualizada;
no significa necesariamente que no exista implementación. Actualizar evidencia,
resultado y limitaciones conforme se ejecuten las fases de
[`plan-cierre-funcional-m6.md`](../planificacion/plan-cierre-funcional-m6.md).

## Requerimientos funcionales

| Requisito | Alcance | Estado inicial / evidencia por completar |
| --- | --- | --- |
| RF01 | Personas | Pendiente de verificar: API, pantalla e integración. |
| RF02 | Perfiles y atributos | Pendiente de verificar: API, pantalla e integración. |
| RF03 | Coordinador asignado | Pendiente de verificar: perfiles y consulta. |
| RF04 | Autorizaciones | Pendiente de verificar: vigencia, permisos y concurrencia. |
| RF05 | Programas | Pendiente de verificar: API y pantalla. |
| RF06 | Asignaturas | Pendiente de verificar: API y asociación a programas. |
| RF07 | Matrículas | Pendiente de verificar: alta y consulta. |
| RF08 | Registrar bloques | Pendiente de verificar: creador y descripción. |
| RF09 | Clasificar bloques propios | Pendiente de verificar: propiedad y clasificación. |
| RF10 | Bloques por programa | Pendiente de verificar: asociación y RII03. |
| RF11 | Duplicidad de bloques | Pendiente de verificar: unicidad. |
| RF12 | Criterios de generación | Pendiente de verificar: selección y parámetros. |
| RF13 | Generación automática | Pendiente de verificar: generador y autorización. |
| RF14 | Datos generados | Pendiente de verificar: persistencia y consulta. |
| RF15 | Bloques de otros coordinadores | Pendiente de verificar: selección y alcance. |
| RF16 | Imparticiones | Pendiente de verificar: fecha, hora y aula. |
| RF17 | Solapamientos | Pendiente de verificar: PostgreSQL y concurrencia. |
| RF18 | Revisión por jefe | Pendiente de verificar: decisión y observaciones. |
| RF19 | Aprobación o regeneración | Pendiente de verificar: flujo completo. |
| RF20 | Relación con revisión | Pendiente de verificar: horario sustituto. |
| RF21 | Validación autorizada | Pendiente de verificar: autorización histórica. |
| RF22 | Estados y registros | Pendiente de verificar: transiciones y conservación. |
| RF23 | Asignación a matriculados | Pendiente de verificar: flujo y permisos. |
| RF24 | Asignaciones incompatibles | Pendiente de verificar: concurrencia y vigencias. |
| RF25 | Horarios propios por programa | Implementado: `MisHorariosPage` y `GET /api/mis-horarios/{id}`; pruebas frontend, API y PostgreSQL con sesiones reales y asignación histórica. Falta recorrido integral M6. |
| RF26 | Horarios por coordinador | Pendiente de verificar: alcance y otros creadores. |
| RF27 | Disponibilidad y ocupación | Pendiente de verificar: consultas de ambos perfiles. |
| RF28 | Registrar asistencia | Pendiente de verificar: impartición y vigencia. |
| RF29 | Consultar asistencia | Pendiente de verificar: filtros, permisos y falta de registro. |
| RF30 | Solicitudes de cambio | Pendiente de verificar: creación y propiedad. |
| RF31 | Apoyo adicional | Pendiente de verificar: selección autorizada. |
| RF32 | Resolver solicitudes | Pendiente de verificar: estados y resolutor. |
| RF33 | Cambio de asignaciones | Pendiente de verificar: atomicidad y conflictos. |
| RF34 | Consultar solicitudes propias | Pendiente de verificar: estado y resultado. |
| RF35 | Horarios generados | Implementado en la interfaz y API con filtro de programa obligatorio, filtros y ordenación. Falta el recorrido integral M6. |
| RF36 | Bloques más impartidos | Implementado; se adapta la respuesta de lista y se requieren filtros del reporte. Falta el recorrido integral M6. |
| RF37 | Horarios validados | Implementado con coordinador obligatorio, filtros de fecha/programa y ordenación. Falta el recorrido integral M6. |
| RF38 | Desempeño por horario | Agregado por horario/complejidad en ClickHouse y presentado en interfaz con filtros; probado end-to-end con PostgreSQL/ClickHouse. Falta demostración integral por perfil. |
| RF39 | Comparación de programas | Implementado con lista de programas repetida, validación de dos IDs distintos y respuesta de lista adaptada. Falta el recorrido integral M6. |
| RF40 | Correlación | Pearson agregado en ClickHouse; `null` se muestra como falta de datos y la prueba real valida el resultado filtrado. Falta demostración integral. |
| RF41 | Mayor inasistencia | Top diez agregado en ClickHouse con programa, creador y tasa; probado con consulta real. Falta demostración integral. |
| RF42 | Solicitantes y grupos | Implementado en interfaz sobre PostgreSQL; usa el grupo actual según acuerdo documentado. Falta demostración integral. |
| RF43 | Tablas y gráficos | Implementado para reportes de horarios, bloques y asistencia; pendiente comprobación en el recorrido integral. |
| RF44 | Ordenación | Implementado para tablas principales, distribuciones anidadas y tablas de asistencia; pendiente comprobación en el recorrido integral. |
| RF45 | Exportación PDF | Implementado: página `/exportaciones` por perfil, PDF de asistencia y filtros/alcance; verificado con pruebas de aplicación, API y sesión/PostgreSQL. Falta recorrido integral M6. |
| RF46 | Sincronización histórica | Prueba real PostgreSQL→ClickHouse en `scripts/clickhouse/test-sync.sh`: carga inicial, conteos, error del destino, conservación de snapshot, recuperación e idempotencia. Falta el recorrido integral M6. |

## Requerimientos informacionales y restricciones

| Requisitos | Alcance | Estado inicial / evidencia por completar |
| --- | --- | --- |
| RI01–RI07 | Personas, autorizaciones y catálogos | Pendiente de verificar frente al PDF. |
| RI08 | No aparece en el PDF | No aplicable; conservar la discontinuidad de numeración. |
| RI09–RI16 | Bloques, horarios e imparticiones | Pendiente de verificar frente al PDF. |
| RI17–RI24 | Revisión, validación y asignaciones | Pendiente de verificar; RI22 depende de RF25. |
| RI25–RI31 | Asistencia y solicitudes | Pendiente de verificar, incluidos registros faltantes. |
| RI32–RI40 | Reportes, gráficos y exportación | Parcial: completar integración de RF35–RF45. |
| RI41 | Almacén histórico | Pendiente de verificar con datos reales. |
| RNF01 | Disponibilidad < 1 segundo | Medición HTTP real de 100 solicitudes concurrentes en entorno controlado bajo 1 s; pendiente repetir con carga productiva y varias instancias. |
| RNF02 | Almacenamiento y análisis ClickHouse | RF38/RF40/RF41 agregan/correlacionan/top-N en ClickHouse; PostgreSQL aporta nombres y RF42 usa solicitudes/grupos actuales. E2E real verificado; falta medir carga con volumen representativo. |
| RNF03 | Arquitectura y facilidad de prueba | Backend y frontend pasan sus suites completas; falta registrar la demostración integral por perfil. |
| RII01–RII04 | Autorizaciones, compatibilidad y solapes | Pruebas de concurrencia en la suite de backend completa; revisar matriz final de evidencia. |
| RII05–RII08 | Asistencia, solicitudes y asignaciones | Pruebas PostgreSQL/API de la suite completa; revisar matriz final de evidencia. |
| ESQUEMA_LLAVE | Tabla física y pérdida nula | Decisión confirmada: conservar vacía con clave/referencias, no crear filas sin semántica. La propiedad de pérdida nula se limita al esquema formal, no a una instancia operativa de U. |
