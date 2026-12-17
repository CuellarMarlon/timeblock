#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
cd "$root"
if [[ ! -f .env ]]; then
  printf 'Falta .env. Cópialo desde .env.example y arranca Docker Compose.\n' >&2
  exit 1
fi
# shellcheck disable=SC1091
source .env

sufijo="$$"
postgres_db="timeblock_sync_test_${sufijo}"
clickhouse_db="timeblock_sync_test_${sufijo}"
cleanup() {
  docker compose exec -T postgres psql -U "$POSTGRES_USER" -d postgres \
    -c "DROP DATABASE IF EXISTS $postgres_db WITH (FORCE)" >/dev/null 2>&1 || true
  docker compose exec -T clickhouse sh -c \
    'clickhouse-client --user "$CLICKHOUSE_USER" --password "$CLICKHOUSE_PASSWORD" --query "$1"' \
    sh "DROP DATABASE IF EXISTS $clickhouse_db SYNC" >/dev/null 2>&1 || true
}
trap cleanup EXIT

docker compose exec -T postgres psql -U "$POSTGRES_USER" -d postgres \
  -c "CREATE DATABASE $postgres_db" >/dev/null
docker compose exec -T clickhouse sh -c \
  'clickhouse-client --user "$CLICKHOUSE_USER" --password "$CLICKHOUSE_PASSWORD" --query "$1"' \
  sh "CREATE DATABASE $clickhouse_db ENGINE = Atomic" >/dev/null
docker compose exec -T clickhouse sh -c \
  'clickhouse-client --user "$CLICKHOUSE_USER" --password "$CLICKHOUSE_PASSWORD" --database "$1" --multiquery' \
  sh "$clickhouse_db" < scripts/clickhouse/init/fact_asistencia_ocupacion.sql.in

export TIMEBLOCK_TEST_CONNECTION="Host=localhost;Port=${POSTGRES_PORT:-5432};Database=$postgres_db;Username=$POSTGRES_USER;Password=$POSTGRES_PASSWORD"
export TIMEBLOCK_TEST_CLICKHOUSE_DATABASE="$clickhouse_db"
export TIMEBLOCK_TEST_CLICKHOUSE_ENDPOINT="http://localhost:${CLICKHOUSE_HTTP_PORT:-8123}"
export TIMEBLOCK_TEST_CLICKHOUSE_USERNAME="$CLICKHOUSE_USER"
export TIMEBLOCK_TEST_CLICKHOUSE_PASSWORD="$CLICKHOUSE_PASSWORD"
export ClickHouse__Endpoint="$TIMEBLOCK_TEST_CLICKHOUSE_ENDPOINT"
export ClickHouse__Database="$TIMEBLOCK_TEST_CLICKHOUSE_DATABASE"
export ClickHouse__Username="$CLICKHOUSE_USER"
export ClickHouse__Password="$CLICKHOUSE_PASSWORD"
export DOTNET_USE_POLLING_FILE_WATCHER=1

dotnet test backend/tests/Timeblock.Api.Tests/Timeblock.Api.Tests.csproj \
  --filter FullyQualifiedName~SesionesReales_RespetanAlcanceRII05EstadosYFaltaDeRegistro
