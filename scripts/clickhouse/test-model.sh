#!/usr/bin/env bash
set -euo pipefail

service="${CLICKHOUSE_SERVICE:-clickhouse}"
horario="$(node -p 'crypto.randomUUID()')"
programa="$(node -p 'crypto.randomUUID()')"
bloque="$(node -p 'crypto.randomUUID()')"
bloque_otro="$(node -p 'crypto.randomUUID()')"
aula="$(node -p 'crypto.randomUUID()')"
asignatura="$(node -p 'crypto.randomUUID()')"
creador="$(node -p 'crypto.randomUUID()')"

clickhouse() {
  docker compose exec -T "$service" sh -c \
    'clickhouse-client --database "$CLICKHOUSE_DB" --multiquery' "$@"
}

cleanup() {
  clickhouse <<SQL >/dev/null 2>&1 || true
ALTER TABLE fact_asistencia_ocupacion DELETE WHERE id_horario = toUUID('$horario') SETTINGS mutations_sync = 1;
SQL
}
trap cleanup EXIT

clickhouse < scripts/clickhouse/init/fact_asistencia_ocupacion.sql.in

clickhouse <<SQL
INSERT INTO fact_asistencia_ocupacion
(id_programa, id_horario, id_bloque, id_asignatura, id_coordinador_creador,
 fecha, periodo_inicio, periodo_fin,
 id_aula, edificio, capacidad_aula, hora_inicio_minuto, hora_fin_minuto,
 tipo_actividad, nivel_complejidad, estudiantes_asignados, presentes, ausentes,
 tardanzas, ausencias_justificadas, sin_registro, version_snapshot)
VALUES
(toUUID('$programa'), toUUID('$horario'), toUUID('$bloque'), toUUID('$asignatura'),
 toUUID('$creador'), '2026-09-07',
 '2026-09-01', '2026-12-31', toUUID('$aula'), 'Edificio A', 30, 480, 570,
 'teoria', 'medio', 10, 6, 2, 1, 0, 1, 1),
(toUUID('$programa'), toUUID('$horario'), toUUID('$bloque'), toUUID('$asignatura'),
 toUUID('$creador'), '2026-09-07',
 '2026-09-01', '2026-12-31', toUUID('$aula'), 'Edificio A', 30, 480, 570,
 'teoria', 'medio', 10, 7, 1, 1, 0, 1, 2),
(toUUID('$programa'), toUUID('$horario'), toUUID('$bloque'), toUUID('$asignatura'),
 toUUID('$creador'), '2026-09-14',
 '2026-09-01', '2026-12-31', toUUID('$aula'), 'Edificio A', 30, 480, 570,
 'teoria', 'medio', 8, 5, 1, 1, 1, 0, 1),
(toUUID('$programa'), toUUID('$horario'), toUUID('$bloque_otro'), toUUID('$asignatura'),
 toUUID('$creador'), '2030-01-07',
 '2030-01-01', '2030-12-31', toUUID('$aula'), 'Edificio B', 50, 600, 690,
 'practica', 'alto', 2, 1, 0, 0, 0, 1, 1);
SQL

if clickhouse >/dev/null 2>&1 <<SQL
INSERT INTO fact_asistencia_ocupacion
(id_programa, id_horario, id_bloque, id_asignatura, id_coordinador_creador,
 fecha, periodo_inicio, periodo_fin,
 id_aula, edificio, capacidad_aula, hora_inicio_minuto, hora_fin_minuto,
 tipo_actividad, nivel_complejidad, estudiantes_asignados, presentes, ausentes,
 tardanzas, ausencias_justificadas, sin_registro, version_snapshot)
VALUES
(toUUID('$programa'), toUUID('$horario'), toUUID('$bloque_otro'), toUUID('$asignatura'),
 toUUID('$creador'), '2026-09-21', '2026-09-01', '2026-12-31', toUUID('$aula'),
 'Edificio A', 30, 480, 570, 'teoria', 'medio', 1, 2, 0, 0, 0, 0, 3);
SQL
then
  printf 'El modelo aceptó conteos de asistencia inconsistentes.\n' >&2
  exit 1
fi

clickhouse <<SQL
SELECT throwIf(count() != 3, 'La clave de origen no deduplicó la relectura del mismo snapshot')
FROM fact_asistencia_ocupacion FINAL
WHERE id_horario = toUUID('$horario');

SELECT throwIf(sum(estudiantes_asignados) != 18 OR sum(presentes) != 12
    OR sum(ausentes) != 2 OR sum(tardanzas) != 2
    OR sum(ausencias_justificadas) != 1 OR sum(sin_registro) != 1,
    'Los agregados del bloque/franja/edificio/período no coinciden con los datos conocidos')
FROM fact_asistencia_ocupacion FINAL
WHERE id_horario = toUUID('$horario') AND id_bloque = toUUID('$bloque')
  AND edificio = 'Edificio A' AND periodo_inicio = '2026-09-01'
  AND hora_inicio_minuto = 480 AND hora_fin_minuto = 570;

SELECT throwIf(count() != 1 OR sum(estudiantes_asignados) != 2 OR sum(presentes) != 1
    OR sum(sin_registro) != 1 OR any(edificio) != 'Edificio B'
    OR any(periodo_inicio) != '2030-01-01' OR any(hora_inicio_minuto) != 600,
    'Las dimensiones de edificio, período y franja no separan sesiones distintas')
FROM fact_asistencia_ocupacion FINAL
WHERE id_horario = toUUID('$horario') AND id_bloque = toUUID('$bloque_otro');

SELECT throwIf(sum(sin_registro) != 2 OR sum(ausentes) != 2,
    'La falta de registro se debe mantener separada de las ausencias confirmadas')
FROM fact_asistencia_ocupacion FINAL
WHERE id_horario = toUUID('$horario');
SQL

printf 'El modelo ClickHouse pasó las verificaciones de clave, deduplicación, dimensiones y estados.\n'
