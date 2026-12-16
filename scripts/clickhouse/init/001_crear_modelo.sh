#!/usr/bin/env bash
set -euo pipefail

clickhouse-client \
  --host 127.0.0.1 \
  --user "${CLICKHOUSE_USER:-default}" \
  --password "${CLICKHOUSE_PASSWORD:-}" \
  --database "${CLICKHOUSE_DB:-default}" \
  --multiquery < /docker-entrypoint-initdb.d/fact_asistencia_ocupacion.sql.in
