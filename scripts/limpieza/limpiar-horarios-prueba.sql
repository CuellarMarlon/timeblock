-- Limpieza puntual de horarios de prueba y sus asociaciones (M6-10, #91).
--
-- Borra SOLO las filas de HORARIO cuyos identificadores se indican y sus
-- imparticiones en BLOQUE_EN_HORARIO. No toca personas, autorizaciones,
-- programas, asignaturas, bloques, aulas ni FECHA (las fechas son compartidas).
-- No identifica por sí misma qué es "de prueba": quien la ejecuta debe pasar los
-- identificadores que haya comprobado y NO debe usarla con datos no identificados
-- como prueba.
--
-- Por defecto SIMULA: muestra qué borraría y deshace la transacción.
--
--   Simulación:
--     psql "$TIMEBLOCK_CONNECTION" -v ids="'uuid-1','uuid-2'" -f scripts/limpieza/limpiar-horarios-prueba.sql
--   Borrado real (después de revisar la simulación):
--     psql "$TIMEBLOCK_CONNECTION" -v ids="'uuid-1','uuid-2'" -v confirmar=si -f scripts/limpieza/limpiar-horarios-prueba.sql

\set ON_ERROR_STOP on

\if :{?ids}
\else
  \echo 'Falta -v ids="''uuid-1'',''uuid-2''": indica los horarios de prueba a limpiar.'
  \quit
\endif

BEGIN;

CREATE TEMP TABLE horarios_a_limpiar ON COMMIT DROP AS
SELECT "idHorario" FROM "HORARIO" WHERE "idHorario" IN (:ids);

\echo 'Horarios encontrados:'
SELECT h."idHorario", h."periodoAcademico", h."estadoHorario", h."fechaCreacion"
FROM "HORARIO" h JOIN horarios_a_limpiar l USING ("idHorario") ORDER BY h."fechaCreacion";

\echo 'Imparticiones asociadas que se borrarían:'
SELECT count(*) AS imparticiones
FROM "BLOQUE_EN_HORARIO" b JOIN horarios_a_limpiar l USING ("idHorario");

DELETE FROM "BLOQUE_EN_HORARIO" WHERE "idHorario" IN (SELECT "idHorario" FROM horarios_a_limpiar);
DELETE FROM "HORARIO" WHERE "idHorario" IN (SELECT "idHorario" FROM horarios_a_limpiar);

\if :{?confirmar}
  \echo 'Confirmado: se borran los horarios indicados.'
  COMMIT;
\else
  \echo 'Simulación: no se borró nada. Agrega -v confirmar=si para borrar.'
  ROLLBACK;
\endif
