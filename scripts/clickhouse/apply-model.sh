#!/usr/bin/env bash
set -euo pipefail

docker compose exec -T clickhouse sh -c \
  'clickhouse-client --database "$CLICKHOUSE_DB" --multiquery' \
  < scripts/clickhouse/init/fact_asistencia_ocupacion.sql.in
