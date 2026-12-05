#!/usr/bin/env bash
# Runs once, when the PostgreSQL data volume is first created (docker-entrypoint-initdb.d).
# Creates two roles and the application database:
#   app_owner   - owns the database and schema; used only by the migrate step (DDL).
#   app_runtime - used by the running service; gets DML grants from the RuntimeRoleGrants
#                 migration, never DDL, and cannot delete or change audit rows.
# Passwords are read from secret files generated locally by scripts/setup-secrets.*; nothing
# secret is written here. The integration tests run this same script in their container.
set -euo pipefail

owner_password=$(cat /run/secrets/db_owner_password)
runtime_password=$(cat /run/secrets/db_runtime_password)
database="${APP_DB_NAME:-app}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
  -v owner_password="$owner_password" \
  -v runtime_password="$runtime_password" \
  -v database="$database" <<'EOSQL'
CREATE ROLE app_owner LOGIN PASSWORD :'owner_password';
CREATE ROLE app_runtime LOGIN PASSWORD :'runtime_password' NOSUPERUSER NOCREATEDB NOCREATEROLE;
CREATE DATABASE :"database" OWNER app_owner;
REVOKE ALL ON DATABASE :"database" FROM PUBLIC;
GRANT CONNECT ON DATABASE :"database" TO app_runtime;
EOSQL

# PostgreSQL 15+ no longer lets PUBLIC create objects in schema public; make the schema belong to
# the owner and state the restriction explicitly so it holds on any server version.
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$database" <<'EOSQL'
ALTER SCHEMA public OWNER TO app_owner;
REVOKE CREATE ON SCHEMA public FROM PUBLIC;
EOSQL
