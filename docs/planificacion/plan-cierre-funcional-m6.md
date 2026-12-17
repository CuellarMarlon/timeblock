# Plan de cierre funcional de M6

## Objetivo y flujo

Completar y verificar RF01–RF46 y las RI, RII y RNF aplicables frente a
`docs/Diseño de la Base de Datos.pdf`, los acuerdos de M5 y la issue #107.
La mejora visual general de UI/UX queda para después; aquí se incorporan solo
los controles necesarios para cumplir los requisitos.

Partir de `develop` con una rama integradora local `integracion/cierre-m6`.
Crear una rama local desde ella para cada fase, realizar los commits necesarios
y fusionar localmente cada fase en la integradora, sin pull requests. Solo
fusionar la integradora en `develop` cuando todo esté verificado al 100 %.
Conservar cambios preexistentes, seguir el estilo de commits del repositorio y
no borrar datos ni usar credenciales versionadas. Confirmar el estado real antes
de actuar: el diagnóstico inicial corresponde a `d5335f6`.

## Fase 0: diagnóstico y trazabilidad

- Revisar estado Git, herramientas, dependencias, issues y diferencias respecto
  a la auditoría. Reproducir los fallos antes de corregirlos.
- Crear una matriz de RF01–RF46, RI01–RI41 aplicables (RI08 no aparece en el
  PDF), RNF01–RNF03 y RII01–RII08. Registrar requisito, implementación, prueba
  o demostración, resultado y limitaciones. Una tabla o endpoint por sí solos
  no demuestran cumplimiento.

## Fase 1: base técnica

- Corregir el import de `RevisionesPage.test.tsx` y cualquier otro error de build.
- Corregir la prueba ambigua de asistencia sin debilitar su comprobación.
- Ejecutar y corregir la suite completa; resolver lint y formato.
- Verificar `pnpm run lint`, `pnpm run format:check`, `pnpm run test:run` y
  `pnpm run build` en `frontend/`.

## Fase 2: horarios del estudiante (RF25)

- Permitir consultar desde la sesión propia el programa y detalle de horarios
  asignados: bloques, asignaturas, fechas, horas y aulas. Respetar la política
  existente de historial y comprobar el acceso por recurso en el servidor.
- No exponer estudiantes ni asistencia ajenos. Completar pantalla, contrato y
  pruebas de acceso propio, ajeno, inexistente y sin sesión.

## Fase 3: reportes de horarios y bloques (RF35–RF37, RF39)

- Revisar los contratos reales: distinguir respuestas paginadas de listas y
  serializar correctamente varios `programaIds`.
- Incorporar filtros obligatorios y opcionales por reporte: programa, período,
  estado, asignatura, complejidad, coordinador, fechas y programas comparados.
- No consultar con filtros obligatorios vacíos. Mantener filtros y alcance
  coherentes en tabla, gráficos y PDF; verificar paginación y orden antes de
  paginar. Probar integración con API real y límites de permisos.

## Fase 4: reportes de asistencia (RF38, RF40–RF42)

- Integrar `GET /api/reportes/asistencia-desempeno` y filtros por programa,
  período, horario y fechas. Mostrar desempeño, correlación, diez bloques con
  mayor inasistencia y comparación de solicitantes con grupos.
- Respetar las fórmulas del contrato: presentes más tardanzas sobre registros;
  ausentes sobre registros; justificaciones separadas; sin registro no equivale
  a ausencia; `null` significa datos insuficientes. Documentar el uso del
  grupo actual y probar acceso y datos conocidos.

## Fase 5: tablas, gráficos y ordenación (RF43–RF44)

- Completar tablas y gráficos para los reportes requeridos. Aplicar los mismos
  filtros y permisos, y calcular gráficos sobre el conjunto correcto.
- Definir columnas ordenables, nulos y desempates; ordenar antes de paginar o
  documentar la semántica para listas completas. Probar varias páginas y nulos.

## Fase 6: exportaciones PDF (RF45)

- Hacer accesibles las exportaciones autorizadas a estudiante, administrador,
  coordinador y jefe sin concederles reportes académicos ajenos.
- Completar PDF de asistencia y comprobar filtros, alcance, tablas y gráficos.
- Contrastar con el equipo qué vistas autorizadas deben exportarse: `mis-datos`
  por sí solo no demuestra que RF45 esté completo. Probar permisos, contenido y
  errores por perfil.

## Fase 7: integración y rendimiento

- Ejecutar la suite completa con `TIMEBLOCK_TEST_CONNECTION` en una base de
  pruebas independiente y migrada; registrar pruebas omitidas y su motivo.
- Con PostgreSQL y ClickHouse reales, comprobar datos conocidos, agregados,
  reprocesamiento, exclusión, estado, errores y recuperación sin publicación
  parcial. No reintentar ciegamente un `EXCHANGE` de resultado ambiguo.
- Medir RNF01 por HTTP real con datos y concurrencia representativos, caché fría
  y caliente; documentar entorno, percentiles y máximo. Para RNF02 verificar
  agregados y carga de ambos motores. El usuario confirmó que RF38, RF40 y RF41
  consultarán ClickHouse para sacar las agregaciones históricas de PostgreSQL;
  RF42 conserva PostgreSQL para cruzar solicitantes con el grupo actual, dato que
  no se almacena en ClickHouse.

## Fase 8: consultas analíticas de ClickHouse (RF38, RF40, RF41, RNF02)

- Decisión del usuario: RF38/RF40/RF41 se consultan en ClickHouse; RF42 conserva
  PostgreSQL para unir solicitudes y el grupo actual del estudiante.
- Implementar un lector ClickHouse en Infrastructure, sin acoplar Application ni
  el dominio al cliente HTTP o a SQL específico del almacén.
- Consultar snapshots agregados para desempeño por horario/complejidad (RF38),
  correlación por programa/período (RF40) y top diez de bloques con inasistencia
  (RF41). Calcular denominadores y `null` con las fórmulas vigentes; preservar la
  diferencia entre ausente y falta de registro.
- Mantener RF42 en PostgreSQL por depender del grupo actual y la identidad del
  solicitante. Documentar esta frontera de datos.
- Probar orden, filtros, permisos, datos conocidos y tolerancia a snapshots
  vacíos o atrasados. Medir que la consulta analítica no cargue el OLTP.

## Fase 9: decisiones pendientes

- Acordar y documentar el significado y alimentación de `ESQUEMA_LLAVE`; no
  inventar combinaciones. Precisar el alcance de la pérdida nula de unión.
- Confirmar si el grupo actual satisface RF42; si se exige historial, acordar el
  modelo y la migración antes de implementarlos.
- Consultar cualquier otra decisión funcional no resuelta y continuar el trabajo
  independiente cuando sea posible.

## Fase 10: demostración y cierre

- Preparar datos reproducibles y recorrer cuentas, generación, validación,
  revisión, asignación, horario del estudiante, asistencia, solicitudes,
  reportes, PDF y sincronización por todos los perfiles.
- Probar accesos denegados, solapamientos, asignaciones inválidas, asistencia
  sin vigencia, solicitud cancelada, exportación no autorizada y fallo ETL.
- Registrar commit, versiones, comandos, resultados, evidencia y limitaciones.
- Actualizar README, plan M6, contratos de horarios, reportes y ClickHouse y la
  matriz. Solo cerrar #107 tras completar y revisar toda la evidencia.

## Criterios de cierre

Todos los RF tienen evidencia individual; RF25 y RF35–RF45 funcionan de extremo
a extremo; backend y frontend compilan y sus suites completas pasan; integración
con PostgreSQL y ClickHouse y recorridos por perfil están verificados; RNF y
decisiones de diseño quedan demostrados o aceptados explícitamente; no quedan
fallos funcionales conocidos sin resolver o clasificar. Registrar resultados
exactos y nunca presentar pruebas omitidas o interrumpidas como aprobadas.
