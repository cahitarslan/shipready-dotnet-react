#!/usr/bin/env pwsh
<#
.SYNOPSIS
    Creates the local secrets this project needs. Safe to run again: existing values are kept.

.DESCRIPTION
    Writes random values to a per-project folder OUTSIDE the working tree,
    ~/.shipready-secrets/<UserSecretsId>/, used by compose.yaml as Compose secrets:
      postgres_superuser_password  db_owner_password  db_runtime_password
      https_certificate_password   https.pfx (self-signed certificate for localhost)
    Keeping them outside the project means no scanner, backup or "git add -A" ever sees them.
    Copies .env.example to .env (non-secret ports) when .env is missing, records the folder in
    .env as SECRETS_DIR (a path, not a secret), and stores the runtime
    database password in dotnet user-secrets so "dotnet run" can reach the compose database.
    Nothing it writes is committed. Bash equivalent: scripts/setup-secrets.sh.

.EXAMPLE
    pwsh scripts/setup-secrets.ps1
#>
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$csproj = Join-Path $root 'src/App.Api/App.Api.csproj'
if (-not ((Get-Content -LiteralPath $csproj -Raw) -match '<UserSecretsId>([^<]+)</UserSecretsId>')) { throw "no UserSecretsId in $csproj" }
$projectId = $Matches[1]
# The template ships the all-zero ID; a project made from it gets its own on the first run, so two
# projects on one machine never share a secrets folder or user-secrets store.
if ($projectId -eq '00000000-0000-0000-0000-000000000000') {
    $projectId = [guid]::NewGuid().ToString()
    $text = (Get-Content -LiteralPath $csproj -Raw) -replace '<UserSecretsId>[^<]*</UserSecretsId>', "<UserSecretsId>$projectId</UserSecretsId>"
    [IO.File]::WriteAllText($csproj, $text, [Text.UTF8Encoding]::new($false))
    Write-Host "set a new UserSecretsId in src/App.Api/App.Api.csproj"
}
$dir = Join-Path $HOME ".shipready-secrets/$projectId"
New-Item -ItemType Directory -Force -Path $dir | Out-Null

function New-SecretValue {
    # 32 random bytes from the OS CSPRNG, hex encoded: 256 bits, safe in any config syntax.
    return [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)).ToLowerInvariant()
}

function Set-SecretFile([string]$Name) {
    $path = Join-Path $dir $Name
    if (Test-Path -LiteralPath $path) { Write-Host "keep    $Name"; return }
    [IO.File]::WriteAllText($path, (New-SecretValue), [Text.UTF8Encoding]::new($false))
    Write-Host "created $Name"
}

Write-Host "secrets folder: $dir"

foreach ($name in 'postgres_superuser_password', 'db_owner_password', 'db_runtime_password', 'https_certificate_password') {
    Set-SecretFile $name
}

$pfx = Join-Path $dir 'https.pfx'
if (Test-Path -LiteralPath $pfx) {
    Write-Host 'keep    https.pfx'
} else {
    # Self-signed, localhost only, valid for one year; for local HTTPS in compose, never production.
    $key = [Security.Cryptography.RSA]::Create(2048)
    $request = [Security.Cryptography.X509Certificates.CertificateRequest]::new(
        'CN=localhost', $key, [Security.Cryptography.HashAlgorithmName]::SHA256, [Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $san = [Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
    $san.AddDnsName('localhost')
    $san.AddIpAddress([Net.IPAddress]::Loopback)
    $request.CertificateExtensions.Add($san.Build())
    $usages = [Security.Cryptography.OidCollection]::new()
    [void]$usages.Add([Security.Cryptography.Oid]::new('1.3.6.1.5.5.7.3.1'))  # server authentication
    $request.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509EnhancedKeyUsageExtension]::new($usages, $false))
    $cert = $request.CreateSelfSigned([DateTimeOffset]::UtcNow.AddDays(-1), [DateTimeOffset]::UtcNow.AddYears(1))
    $password = (Get-Content -LiteralPath (Join-Path $dir 'https_certificate_password') -Raw).Trim()
    [IO.File]::WriteAllBytes($pfx, $cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $password))
    Write-Host 'created https.pfx (self-signed, localhost)'
}

$envFile = Join-Path $root '.env'
if (-not (Test-Path -LiteralPath $envFile)) {
    Copy-Item -LiteralPath (Join-Path $root '.env.example') -Destination $envFile
    Write-Host 'created .env from .env.example'
}
# Compose reads SECRETS_DIR from .env; forward slashes work for Docker on every OS.
$secretsLine = 'SECRETS_DIR=' + $dir.Replace('\', '/')
$lines = @(Get-Content -LiteralPath $envFile | Where-Object { $_ -notmatch '^SECRETS_DIR=' }) + $secretsLine
[IO.File]::WriteAllLines($envFile, [string[]]$lines, [Text.UTF8Encoding]::new($false))
Write-Host "set SECRETS_DIR in .env"

if (Get-Command dotnet -ErrorAction SilentlyContinue) {
    $runtime = (Get-Content -LiteralPath (Join-Path $dir 'db_runtime_password') -Raw).Trim()
    & dotnet user-secrets set 'Database:Password' $runtime --project (Join-Path $root 'src/App.Api') | Out-Null
    if ($LASTEXITCODE -eq 0) { Write-Host 'stored Database:Password in dotnet user-secrets (src/App.Api)' }
    else { Write-Warning 'dotnet user-secrets failed; set Database:Password yourself for dotnet run' }
} else {
    Write-Warning 'dotnet not found; skipped user-secrets'
}
