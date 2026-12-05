#!/usr/bin/env bash
# Creates the local secrets this project needs. Safe to run again: existing values are kept.
# Bash equivalent of scripts/setup-secrets.ps1 (see that file for what each value is for).
# Requires: openssl (Git Bash ships it), optionally dotnet for user-secrets.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
# Secrets live OUTSIDE the working tree, in a folder named after the project's UserSecretsId.
project_id=$(sed -nE 's#.*<UserSecretsId>([^<]+)</UserSecretsId>.*#\1#p' "$root/src/App.Api/App.Api.csproj")
[ -n "$project_id" ] || { echo "no UserSecretsId in src/App.Api/App.Api.csproj" >&2; exit 1; }
# The template ships the all-zero ID; a project made from it gets its own on the first run, so two
# projects on one machine never share a secrets folder or user-secrets store.
if [ "$project_id" = "00000000-0000-0000-0000-000000000000" ]; then
  if command -v uuidgen >/dev/null 2>&1; then project_id=$(uuidgen | tr 'A-Z' 'a-z')
  else project_id=$(od -An -N16 -tx1 /dev/urandom | tr -d ' \n' | sed -E 's/(.{8})(.{4})(.{4})(.{4})(.{12})/\1-\2-\3-\4-\5/'); fi
  sed -i.bak -E "s#<UserSecretsId>[^<]*</UserSecretsId>#<UserSecretsId>$project_id</UserSecretsId>#" "$root/src/App.Api/App.Api.csproj"
  rm -f "$root/src/App.Api/App.Api.csproj.bak"
  echo "set a new UserSecretsId in src/App.Api/App.Api.csproj"
fi
dir="$HOME/.shipready-secrets/$project_id"
mkdir -p "$dir"
chmod 700 "$dir" 2>/dev/null || true

# 32 random bytes from the OS CSPRNG, hex encoded: 256 bits, safe in any config syntax.
new_secret() { openssl rand -hex 32 | tr -d '\r\n'; }  # native Windows openssl ends lines with CRLF

echo "secrets folder: $dir"
for name in postgres_superuser_password db_owner_password db_runtime_password https_certificate_password; do
  if [ -f "$dir/$name" ]; then
    echo "keep    $name"
  else
    new_secret > "$dir/$name"
    chmod 600 "$dir/$name" 2>/dev/null || true
    echo "created $name"
  fi
done

if [ -f "$dir/https.pfx" ]; then
  echo "keep    https.pfx"
else
  # Self-signed, localhost only, one year. The private key is written to a temporary directory
  # outside the project and removed right after it is packed into the password-protected PFX.
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
  # Git Bash: openssl is a native Windows program. MSYS_NO_PATHCONV keeps "/CN=localhost" intact,
  # so file paths are converted explicitly with cygpath instead.
  native() { if command -v cygpath >/dev/null 2>&1; then cygpath -m "$1"; else printf '%s' "$1"; fi; }
  MSYS_NO_PATHCONV=1 openssl req -x509 -newkey rsa:2048 -sha256 -days 365 -nodes \
    -keyout "$(native "$work/key.pem")" -out "$(native "$work/cert.pem")" -subj "/CN=localhost" \
    -addext "subjectAltName=DNS:localhost,IP:127.0.0.1" \
    -addext "extendedKeyUsage=serverAuth" 2>/dev/null
  MSYS_NO_PATHCONV=1 openssl pkcs12 -export -keypbe AES-256-CBC -certpbe AES-256-CBC -macalg sha256 \
    -inkey "$(native "$work/key.pem")" -in "$(native "$work/cert.pem")" \
    -out "$(native "$dir/https.pfx")" -passout "file:$(native "$dir/https_certificate_password")"
  echo "created https.pfx (self-signed, localhost)"
fi

if [ ! -f "$root/.env" ]; then
  cp "$root/.env.example" "$root/.env"
  echo "created .env from .env.example"
fi
# Compose reads SECRETS_DIR from .env; Docker on Windows needs C:/... rather than /c/...
compose_dir="$dir"
command -v cygpath >/dev/null 2>&1 && compose_dir=$(cygpath -m "$dir")
grep -v '^SECRETS_DIR=' "$root/.env" > "$root/.env.tmp" || true
echo "SECRETS_DIR=$compose_dir" >> "$root/.env.tmp"
mv "$root/.env.tmp" "$root/.env"
echo "set SECRETS_DIR in .env"

if command -v dotnet >/dev/null 2>&1; then
  if dotnet user-secrets set "Database:Password" "$(cat "$dir/db_runtime_password")" --project "$root/src/App.Api" >/dev/null; then
    echo "stored Database:Password in dotnet user-secrets (src/App.Api)"
  else
    echo "warning: dotnet user-secrets failed; set Database:Password yourself for dotnet run" >&2
  fi
else
  echo "warning: dotnet not found; skipped user-secrets" >&2
fi
