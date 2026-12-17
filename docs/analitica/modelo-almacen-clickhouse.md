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

El esquema (tabla vigente y tabla de staging) está en
`scripts/clickhouse/init/fact_asistencia_ocupacion.sql.in`. Ambas usan
`ReplacingMergeTree(version_snapshot)`, partición mensual por fecha y una clave
de orden con dimensiones estables y la identidad de sesión. El snapshot completo
se escribe en staging y solo al terminar se publican ambas tablas con
`EXCHANGE TABLES`, que requiere la base ClickHouse `Atomic`. Si falla la extracción
o la carga, el almacén mantiene intacta la foto vigente; la siguiente ejecución
vacía staging y reintenta. Una carga completa también retira sesiones que ya no
existen en PostgreSQL.

Las peticiones idempotentes (`TRUNCATE` de staging e inserciones con la misma
versión) reintentan errores HTTP transitorios. El `EXCHANGE` de publicación no
se reintenta en la misma llamada: si ClickHouse lo aplicó pero se perdió la
respuesta, repetirlo podría intercambiar la foto anterior de vuelta. El estado
queda marcado como error y el siguiente ciclo construye y publica otra foto.

Una relectura/corrección del mismo hecho debe llevar una versión mayor. Como la
compactación de MergeTree es asíncrona, las consultas que requieran una vista
deduplicada exacta usan `FINAL`.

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

Para verificar el recorrido real PostgreSQL → ETL → ClickHouse con bases de
pruebas aisladas (incluye primera carga, publicación atómica, fallo del destino,
preservación de la foto publicada, recuperación e idempotencia), ejecutar:

```bash
bash scripts/clickhouse/test-sync.sh
```

El script crea bases temporales únicas de PostgreSQL y ClickHouse, aplica las
migraciones y el modelo, ejecuta una prueba de API con sesiones reales y elimina
ambas bases temporales al terminar. Requiere los servicios Compose iniciados y
las herramientas .NET de pruebas restauradas.

## Sincronización periódica (M6-30, #111)

La sincronización incluye las imparticiones completas de horarios `APROBADO`,
el estado final usado para asignar estudiantes; así, borradores/cancelaciones no
se cuentan como ocupación histórica. La asistencia se agrega contra las
asignaciones vigentes en la fecha de cada sesión.

La API puede ejecutar la sincronización al iniciar y repetirla con el intervalo
configurado (`Analitica:Sincronizacion:IntervaloMinutos`, 1440 por defecto).
Queda deshabilitada por defecto; se activa mediante configuración, como se indica
en el README. La carga completa procesa las imparticiones completas en lotes,
agrega en PostgreSQL estudiantes elegibles y los cuatro estados, y escribe cada
lote en staging con una versión monotónica obtenida de PostgreSQL.

El origen se relee completo porque `BLOQUE_EN_HORARIO` y `HORARIO_ESTUDIANTE` no
tienen una marca de modificación general. Al completar todos los lotes, ClickHouse
intercambia staging con la tabla vigente; reintentar el mismo snapshot conserva
una sola fila lógica por clave fuente y no duplica agregados. Una carga completa
vacía también elimina hechos que ya no existen en la fuente.

La tabla PostgreSQL `SINCRONIZACION_ANALITICA` registra estado, último intento,
última actualización exitosa, versión, filas y error. Un advisory lock evita que
dos instancias ejecuten simultáneamente la carga completa. Si la propia conexión
a PostgreSQL falla antes de registrar el error, el HostedService deja la
excepción en el log de la API. El HostedService continúa con el siguiente ciclo
tras un fallo; el writer reintenta las operaciones idempotentes ante respuestas
HTTP transitorias.

Los agregados históricos para RF38, RF40 y RF41 se consultan desde ClickHouse;
PostgreSQL aporta solo nombres de dimensiones para presentar resultados. RF42
permanece en PostgreSQL por depender de las solicitudes y del grupo actual. La
prueba `bash scripts/clickhouse/test-sync.sh` recorre la carga real y consulta el
reporte a través de la API usando el snapshot ClickHouse.

En esas consultas ClickHouse calcula los agregados por horario/complejidad, la
correlación de Pearson y el ranking top-10. PostgreSQL no vuelve a recorrer las
filas individuales de asistencia para esos tres informes. El reporte RF42
conserva en PostgreSQL el cruce entre solicitud, estudiante y grupo actual; el
almacén no guarda identidades ni grupos.

Los filtros de origen incluyen solo imparticiones completas de horarios
`APROBADO`, que es el estado final que permite las asignaciones de estudiantes.
Una operación destructiva sobre datos operacionales debe revisarse con cuidado:
una sincronización completa elimina del warehouse los hechos cuya clave ya no
está en PostgreSQL.

La cadencia y el tamaño de lote son configurables; la carga completa vuelve a
leer el historial en PostgreSQL en cada ciclo, por lo que sus tiempos y costo
deben medirse con datos reales durante M6-26. La sincronización separada no forma
parte del request path de los reportes.
