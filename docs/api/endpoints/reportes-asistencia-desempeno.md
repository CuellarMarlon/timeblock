# Reportes de asistencia y desempeño

**Estado:** API, tablas, gráficos, filtros y exportación PDF integrados para el
cierre funcional de M6.

Las celdas históricas de desempeño, correlación y bloques con inasistencia
(RF38, RF40 y RF41) se agregan desde ClickHouse. El comparativo de solicitantes
(RF42) sigue consultando PostgreSQL porque necesita unir solicitudes y el grupo
actual del estudiante, dimensión que no se conserva en el almacén analítico.

## Endpoint

`GET /api/reportes/asistencia-desempeno?programaId=uuid&periodoAcademico=01-09-2026%20-%2031-01-2027&desde=2026-09-01&hasta=2026-12-31`

Filtros: `programaId` obligatorio; `periodoAcademico`, `horarioId`, `desde` y
`hasta` opcionales. Las fechas son inclusivas. La respuesta contiene:

- `desempenoHorarios`: registros por horario y complejidad (RF38).
- `correlaciones`: Pearson por programa y período y desglose de desempeño (RF40).
- `diezBloquesMayorInasistencia`: hasta diez bloques ordenados por tasa descendente (RF41).
- `comparacionSolicitantes`: tasa de solicitantes frente al grupo por programa y período (RF42).

Los informes de bloque quedan limitados al programa consultado. Las tasas se
devuelven como porcentajes de 0 a 100; un valor `null` representa que no hay
registros suficientes para calcular la tasa.

Acceso: jefe de departamento para todos los programas; coordinador para los
programas atendidos actualmente. Estudiantes y administradores reciben `403`;
sin sesión válida se responde `401`. El alcance se incorpora en la consulta de
horarios antes de obtener las asistencias.

## Reglas acordadas

- Una observación de asistencia es un registro explícito de un estudiante para
  una impartición. La falta de registro se cuenta por separado y nunca se
  interpreta como ausencia confirmada (RI27).
- La tasa de asistencia es `(presentes + tardanzas) / registros × 100`.
- La tasa de inasistencia es `ausentes / registros × 100`. Solo `ausente` es
  ausencia confirmada. Las ausencias justificadas se muestran por separado y
  forman parte del denominador de ambas tasas.
- Sin registros, las tasas son `null`, no cero. Los registros faltantes no
  forman parte del denominador.
- La correlación es el coeficiente de Pearson entre complejidad (bajo = 1,
  medio = 2, alto = 3) y tasa de asistencia por impartición con registros. Si
  hay menos de dos observaciones o alguna variable no varía, es `null`.
- Para RF42, el grupo es el grupo actual almacenado en el perfil del estudiante.
  Se comparan estudiantes del mismo grupo, programa y período; cada estudiante
  cuenta una vez por programa y período, aunque haya solicitado más de un cambio.
  El grupo histórico no puede reconstruirse porque el modelo no guarda versiones.

Los permisos de coordinador y jefe se aplican antes de consultar/agregar datos,
según [Identidad y permisos para M6](../../reglas/identidad-y-permisos-m6.md).
