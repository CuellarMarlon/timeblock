# Documentación de Timeblock

- [Diseño de la base de datos](Diseño%20de%20la%20Base%20de%20Datos.pdf): requisitos, modelo y restricciones.
- [Arquitectura](arquitectura.md): componentes y organización del proyecto.
- [Contrato de la API](api/contrato-api.md): comportamiento de M4 y enlaces a los endpoints.
- [Disponibilidad de aulas y horarios](api/endpoints/disponibilidad.md): consulta por fecha y franja, permisos y caché.
- [Validación de horarios](api/endpoints/validacion-horarios.md): estados, autorizaciones y protección histórica.
- [Asistencia](api/endpoints/asistencia.md): registro, consulta por perfil, estados, permisos y vigencia de la asignación para RII05.
- [Solicitudes de cambio](api/endpoints/solicitudes-cambio.md): creación, consulta y apoyo (#100); bandeja, revisión, aprobación con RII07, rechazo y cancelación (#101), con su protección ante operaciones simultáneas.
- [Rendimiento de disponibilidad](rendimiento/disponibilidad.md): carga, entorno y resultados de la medición de #93.
- [Revisión del jefe y regeneración vinculada](api/endpoints/revisiones.md): revisión, sustituto vinculado, integridad y puntos abiertos de #95.
- [Reportes de horarios y bloques](api/endpoints/reportes-horarios-bloques.md): horarios generados, bloques más impartidos, validaciones y comparación de programas de #104.
- [Reportes de asistencia y desempeño](api/endpoints/reportes-asistencia-desempeno.md): desempeño por complejidad, correlación, bloques con mayor inasistencia y comparación de solicitantes (#110).
- [Modelo analítico en ClickHouse](analitica/modelo-almacen-clickhouse.md): granularidad, claves fuente, agregados e instalación del esquema (#106).
- [Tablas, gráficos y exportación a PDF](api/endpoints/reportes-tablas-graficos-pdf.md): ordenación de columnas, datos para gráficos y exportación a PDF de reportes, listados y vista personal de #105.
- [Generador semestral: diseño y rendimiento](rendimiento/generacion-semestral.md): garantías, límites y mediciones de #90.
- [Identidad y permisos para M6](reglas/identidad-y-permisos-m6.md): cuentas, perfiles y alcance de acceso acordados en #67.
- [Reglas de horarios para M6](reglas/reglas-negocio-m6.md): generación, validación, revisión y asignación acordadas en #71.
- [Revisión de cobertura de M5](revisiones/cobertura-diseno-m5.md): comparación del diseño con la versión de M4 revisada en #68.
- [Bajas y eliminación de M4](revisiones/bajas-y-eliminacion-m4.md): decisiones de #66 y su evolución para M6.
- [Bloques utilizados en M6](revisiones/bloques-utilizados-m6.md): qué datos de un bloque se conservan cuando ya está en horarios (#109).
- [ESQUEMA_LLAVE en M6](revisiones/esquema-llave-m6.md): referencias, significado de sus filas, opciones para alimentarla y alcance de la pérdida nula de unión (#102).
- [Demostración de M4](demos/demo-m4.md): guion, ensayo y registro de observaciones.
- [Demostración integral de M6](demos/demo-m6.md): carga reproducible por API, flujo por perfiles, resultados de integración y limitaciones.
- [Plan de M6](planificacion/plan-m6.md): tareas creadas, dependencias y acuerdos de planificación pendientes en #69.
- [Evaluaciones](evaluaciones/): documentos de las evaluaciones del proyecto.

Los acuerdos de M6 describen trabajo futuro; consultar la revisión de cobertura y el código para distinguirlos de lo ya implementado.
