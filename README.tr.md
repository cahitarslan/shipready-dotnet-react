[English](README.md) | Türkçe

# App

PostgreSQL üzerinde ASP.NET Core 10 API ve React (Vite, TypeScript) tek sayfa uygulaması (SPA).
shipready `dotnet-react` yığın paketinden (stack pack) üretildi. Komutlar, klasör yapısı ve
kurallar [CLAUDE.md](CLAUDE.md) dosyasında, alan (domain) tanımı [SPEC.md](SPEC.md) dosyasında,
kararlar [docs/adr](docs/adr) klasöründedir.

## İlk çalıştırma

"Use this template" ya da yeni bir klondan sonra, her makinede bir kez:

```bash
pwsh .shipready/scripts/first-run.ps1   # ya da: bash .shipready/scripts/first-run.sh
docker compose up --build -d            # db, tek seferlik migrate, api (SPA'yı da sunar)
```

first-run araçları ve paketleri kurar (`shipready.json` içindeki `commands.install`), proje hâlâ
şablonun sıfırlardan oluşan `UserSecretsId` değerini taşıyorsa ona kendi kimliğini verir, yerel
sırları (secrets) `~/.shipready-secrets/<UserSecretsId>/` altında üretir (proje dışında, hiçbir
zaman commit edilmez) ve git kancalarını (hooks) kurar. Gerekenler: .NET SDK 10.0.404+,
Node 22.12+, Docker, gitleaks ve lefthook.

<https://localhost:8543> adresini açın (kendinden imzalı sertifika). `http://localhost:8090`
oraya yönlendirir. Bir port kullanılamıyorsa (Windows bazı aralıkları ayırır; bakın:
`netsh interface ipv4 show excludedportrange protocol=tcp`), portu `.env` içinde değiştirin.

## Geliştirme

```bash
docker compose up -d db migrate       # üretimdeki gibi şemalı veritabanı
dotnet run --project src/App.Api      # https://localhost:7443, Development: /docs ve /openapi/v1.json
npm --prefix web run dev              # http://localhost:5173, /api isteklerini API'ye aktarır
```

## Doğrulama

```bash
dotnet test --solution App.slnx && npm --prefix web test   # Docker gerekir (Testcontainers)
pwsh .shipready/scripts/preflight.ps1                       # .shipready/requirements.md karşısında puan
```

## shipready çekirdeğini güncelleme

`.shipready/`, `.claude/hooks/`, `.claude/agents/security-reviewer.md` ve
`.github/workflows/shipready-security.yml` shipready'ye aittir; düzenlemeyin.
`.shipready/VERSION` bu dosyaların hangi shipready commit'inden geldiğini kaydeder. Güncellemek
için daha yeni bir shipready kopyasından `scripts/sync-core.ps1 -Project <bu klasör>`
çalıştırın, `git diff` çıktısını inceleyin ve commit edin.
