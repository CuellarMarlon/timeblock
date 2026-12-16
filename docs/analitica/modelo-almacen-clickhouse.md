# Modelo analítico de asistencia y ocupación

**Tarea:** M6-25 (#106). **Estado:** modelo y esquema implementados.
**Diseño de referencia:** PDF, RI41, RNF02 y §7.4.

## Alcance del modelo

El almacén ClickHouse es independiente de PostgreSQL. El modelo implementado es
una tabla de hechos agregada en la granularidad de **una impartición**: una fila
por clave fuente de `BLOQUE_EN_HORARIO`, `(idHorario, idBloque, fecha)`. La fila
contiene la ocupación programada y los conteos de asistencia de los estudiantes
que tenían asignación vigente a esa impartición.

No se guarda el identificador del estudiante en ClickHouse. La asistencia está
agregada por sesión, bloque y dimensiones de análisis. Por ello, esta tabla no
permite reconstruir la trayectoria individual de un estudiante; las consultas
individuales siguen perteneciendo al modelo operacional/API.

## Dimensiones y claves fuente

| Campo analítico | Fuente operacional | Uso |
|---|---|---|
| `id_horario`, `id_bloque`, `fecha` | `BLOQUE_EN_HORARIO` | Clave fuente de la impartición y deduplicación de la fila. |
| `id_programa` | `HORARIO.idPrograma` | Comparaciones y alcance por programa. |
| `id_asignatura` | `BLOQUE_CONTENIDO.idAsignatura` | Agrupación del contenido impartido. |
| `id_coordinador_creador` | `BLOQUE_CONTENIDO.idCoordinadorCreador` | Atribución del bloque creador. |
| `periodo_inicio`, `periodo_fin` | Fechas extraídas de `periodoImp` del horario/impartición | Filtro y agrupación por período; se almacenan como fechas, no como texto ordenable. |
| `id_aula`, `edificio`, `capacidad_aula` | `BLOQUE_EN_HORARIO` y `AULA` | Ocupación por aula y edificio. |
| `dia_semana`, `hora_inicio_minuto`, `hora_fin_minuto` | Fecha y horas de `BLOQUE_EN_HORARIO` | Día ISO (lunes = 1) y minutos desde medianoche; permite agrupar por franja sin inventar un ancho fijo que el PDF no define. |
| `tipo_actividad`, `nivel_complejidad` | `BLOQUE_CONTENIDO` | Desgloses analíticos por contenido. |
| `estudiantes_asignados` | `HORARIO_ESTUDIANTE`, evaluado para el día de la impartición | Población elegible según la vigencia acordada. |
| Conteos de estados | `ASISTENCIA`, por estudiante, horario, bloque y fecha | Presente, ausente confirmada, tardanza y ausencia justificada. |
| `sin_registro` | Diferencia entre elegibles y registros explícitos | Se conserva aparte; nunca se suma a ausencias. |
| `version_snapshot` | Versión monotónica del lote/snapshot que cargará M6-30 | Resolución determinista de relecturas del mismo hecho. |

La tabla guarda la clave de sesión que identifica la impartición fuente. Los
conteos resumen varios registros `ASISTENCIA`; la correspondencia a cada persona
no se conserva porque la granularidad elegida es agregada.

## Invariantes de carga

Para cada impartición completa se verifica antes de insertar:

```text
estudiantes_asignados = presentes + ausentes + tardanzas
                      + ausencias_justificadas + sin_registro
```

`ausentes` cuenta exclusivamente `AUSENTE`; `AUSENCIA_JUSTIFICADA` queda en su
propio contador. Una sesión sin estudiantes asignados conserva su fila de
ocupación con conteos en cero. Las imparticiones incompletas, sin hora o aula,
no pertenecen a este hecho de ocupación programada.

Ejemplo de consulta agregada, deduplicando primero las relecturas y agrupando
por programa, período, bloque, edificio y franja:

```sql
SELECT
    id_programa,
    periodo_inicio,
    periodo_fin,
    id_bloque,
    edificio,
    dia_semana,
    hora_inicio_minuto,
    hora_fin_minuto,
    count() AS imparticiones,
    sum(estudiantes_asignados) AS estudiantes_asignados,
    sum(presentes) AS presentes,
    sum(ausentes) AS ausentes_confirmados,
    sum(tardanzas) AS tardanzas,
    sum(ausencias_justificadas) AS ausencias_justificadas,
    sum(sin_registro) AS sin_registro
FROM fact_asistencia_ocupacion FINAL
GROUP BY id_programa, periodo_inicio, periodo_fin, id_bloque, edificio,
         dia_semana, hora_inicio_minuto, hora_fin_minuto;
```

## Almacenamiento y relecturas

El esquema está en `scripts/clickhouse/init/fact_asistencia_ocupacion.sql.in`.
Usa `ReplacingMergeTree(version_snapshot)`, partición mensual por fecha y clave
de orden que contiene programa/período (estables para el horario) y la identidad
de la sesión. Aula y horas no forman parte de la clave de reemplazo, por lo que
una corrección de aula/franja de la misma sesión puede sustituir su fila. Una
relectura/corrección del mismo hecho debe llevar una versión mayor. Como la
compactación de MergeTree es asíncrona, las consultas que requieran una vista
deduplicada exacta usan `FINAL` hasta que M6-30 defina una estrategia equivalente
con `argMax`/versiones.

En una instalación nueva, Compose monta `scripts/clickhouse/init` y el
entrypoint aplica el esquema al inicializar el volumen. Para un volumen existente
(como el de desarrollo), aplicar el DDL sin borrar datos:

```bash
bash scripts/clickhouse/apply-model.sh
```

No es necesario eliminar volúmenes ni reinicializar PostgreSQL.

## Verificación

Con ClickHouse arriba, ejecutar desde la raíz:

```bash
bash scripts/clickhouse/test-model.sh
```

La prueba inserta una impartición, la reingesta con una versión posterior y una
segunda sesión; comprueba la deduplicación, sumas conocidas, dimensiones de día,
franja, edificio y período, y que `sin_registro` se mantenga separado de
`ausentes`. Los datos de prueba usan un `id_horario` aleatorio y se eliminan al
finalizar.

## Lo que queda para M6-30 (#111)

Este entregable crea el esquema y prueba consultas sobre datos de muestra. No
implementa el proceso periódico que extrae de PostgreSQL, calcula elegibles y
conteos, asigna `version_snapshot`, reintenta lotes ni registra errores/última
actualización. Eso corresponde a RF46 y M6-30.
