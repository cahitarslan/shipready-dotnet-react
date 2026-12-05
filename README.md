English | [Türkçe](README.tr.md)

# App

ASP.NET Core 10 API + React (Vite, TypeScript) SPA on PostgreSQL, generated from the shipready
`dotnet-react` stack pack. Commands, layout and rules are in [CLAUDE.md](CLAUDE.md); the domain
is described in [SPEC.md](SPEC.md); decisions are in [docs/adr](docs/adr).

## First run

After "Use this template" or a fresh clone, once per machine:

```bash
pwsh .shipready/scripts/first-run.ps1   # or: bash .shipready/scripts/first-run.sh
docker compose up --build -d            # db, one-shot migrate, api (serves the SPA)
```

first-run restores tools and packages (`commands.install` in `shipready.json`), gives the project
its own `UserSecretsId` if it still has the template's all-zero one, generates local secrets in
`~/.shipready-secrets/<UserSecretsId>/` (outside the project, never committed) and installs the git
hooks. Needs .NET SDK 10.0.404+, Node 22.12+, Docker, gitleaks and lefthook.

Open <https://localhost:8543> (self-signed certificate). `http://localhost:8090` redirects there.
If a port cannot be bound (Windows reserves ranges; see
`netsh interface ipv4 show excludedportrange protocol=tcp`), change it in `.env`.

## Develop

```bash
docker compose up -d db migrate       # database with the schema, as in production
dotnet run --project src/App.Api      # https://localhost:7443, Development: /docs and /openapi/v1.json
npm --prefix web run dev              # http://localhost:5173, proxies /api to the API
```

## Verify

```bash
dotnet test --solution App.slnx && npm --prefix web test   # needs Docker (Testcontainers)
pwsh .shipready/scripts/preflight.ps1                       # score against .shipready/requirements.md
```

## Updating shipready core

`.shipready/`, `.claude/hooks/`, `.claude/agents/security-reviewer.md` and
`.github/workflows/shipready-security.yml` belong to shipready; do not edit them.
`.shipready/VERSION` records the shipready commit they came from. To update, run
`scripts/sync-core.ps1 -Project <this folder>` from a newer shipready checkout, review `git diff`
and commit.
