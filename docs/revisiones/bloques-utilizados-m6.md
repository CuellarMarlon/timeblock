# Consistencia histórica de bloques utilizados

Análisis y solución propuesta para la [issue #109](https://github.com/CuellarMarlon/timeblock/issues/109) (M6-28), a partir del [diseño de la base de datos](../Diseño%20de%20la%20Base%20de%20Datos.pdf), las [bajas de #66](bajas-y-eliminacion-m4.md) y el punto 7 del [plan de M6](../planificacion/plan-m6.md). La solución debe confirmarse con el equipo en la revisión del PR.

## Problema

`BLOQUE_CONTENIDO` (§7.2.9) guarda una sola fila por bloque, sin versiones ni fechas de cambio. Los horarios (`BLOQUE_EN_HORARIO`) y todo lo que se apoya en ellos, como asistencia, solicitudes y reportes, solo guardan el identificador del bloque. Por tanto, la clasificación vigente del bloque es la única que se puede consultar al interpretar un horario pasado.

Eso afecta a los datos de clasificación de RF09:

| Dato              | Qué depende de él                                                                                |
| ----------------- | ------------------------------------------------------------------------------------------------ |
| Asignatura        | Cobertura por asignatura al generar (#71), RII03, RF36 y RF39 por asignatura.                    |
| Complejidad       | Complejidad promedio del horario al generar (#71) y reportes RF36 y RF38–RF41.                   |
| Tipo de actividad | Clasificación de RF09 y clave de duplicidad (RF11).                                              |
| Descripción       | Texto que identifica el bloque para las personas; también forma parte de la clave de duplicidad. |

Si se cambia la asignatura o la complejidad de un bloque ya programado, un horario generado con una complejidad media podría dejar de cumplirla. La cobertura por asignatura dejaría de corresponder a los bloques elegidos, y los reportes de semestres anteriores cambiarían sin que haya cambiado lo que se impartió.

## Alternativas consideradas

1. **Permitir cualquier cambio** (comportamiento de M4): reescribe la historia sin dejar rastro.
2. **Guardar versiones o copiar la clasificación en cada impartición:** conserva la historia, pero añade relaciones o atributos que el diseño no tiene y obliga a cambiar los reportes. Sería una modificación formal del diseño.
3. **Conservar la clasificación de los bloques utilizados:** no cambia el esquema del diseño y encaja con #66, donde lo que ya está en uso se conserva y se da de baja en lugar de modificarlo.

## Solución propuesta

Se aplica la alternativa 3.

- Un bloque incluido en **algún horario**, de cualquier programa y en cualquier estado, no puede cambiar su asignatura, tipo de actividad ni complejidad. La API responde `409`.
- La **descripción** sí puede corregirse, por ejemplo para arreglar una errata, y se sigue comprobando la duplicidad. La identidad del bloque es su identificador; la descripción no interviene en los criterios de generación ni en las clasificaciones de los reportes.
- Para usar otra clasificación se crea un **bloque nuevo** y, si el anterior ya no debe usarse, se marca como inactivo (#66). Los horarios anteriores conservan el bloque original.
- Un bloque que todavía no se utiliza puede cambiar cualquier dato, como en M4.
- Basta con estar en un horario: asistencia, solicitudes y reportes dependen de `BLOQUE_EN_HORARIO`, así que quedan cubiertos.

## Protección en PostgreSQL

El trigger `TR_BLOQUE_CONTENIDO_ClasificacionUtilizada` (migración `ProtegerClasificacionBloquesUtilizados`) rechaza el cambio con el prefijo `BLOQUE_UTILIZADO:`, que la API traduce a `409`. Protege también los cambios simultáneos:

- Al incluir un bloque en un horario, `timeblock_relacion_activa` (#66) toma `FOR SHARE` sobre la fila del bloque, que choca con el `UPDATE`.
- Si el horario confirma primero, el cambio espera y el trigger ve la nueva asociación: se rechaza.
- Si el cambio confirma primero, el horario espera y recibe el bloque ya modificado. Es correcto, porque el cambio ocurrió antes de usarlo.

`BloquesUtilizadosIntegrationTests` prueba los dos órdenes, el `UPDATE` directo en SQL y los cambios permitidos. Sin el trigger fallan la carrera y el `UPDATE` directo.

## Fuera de alcance

- Quién puede editar un bloque: según #67, solo su creador. Lo aplicará M6-04 (#85).
- Interpretar la descripción como parte de la historia: si el equipo decide que tampoco debe cambiar en bloques utilizados, basta con añadirla a la comprobación y al trigger.
