# App

An ASP.NET Core API with a React front end: users sign in, open accounts and move money between
their own accounts. Generated from the shipready `dotnet-react` stack pack; the domain is a
placeholder to replace, the security controls and their tests are not.

This project uses shipready. Requirements live in `.shipready/requirements.md`, the definition of
done in `.shipready/definition-of-done.md`, the spec in `SPEC.md`, decisions in `docs/adr/`.
New security controls follow `.shipready/docs/STACK-PACK-GUIDE.md` (secure default and test per
requirement). Do not edit `.shipready/`, `.claude/hooks/` or
`.github/workflows/shipready-security.yml`; they are replaced when shipready core is updated.

## Commands

The same commands are in `shipready.json`; hooks, preflight and CI read them from there.
Keep this list and that file in sync.

| Purpose | Command |
| --- | --- |
| Install dependencies | `dotnet tool restore && dotnet restore App.slnx && npm ci --prefix web` |
| First run on a machine (install, secrets, git hooks) | `pwsh .shipready/scripts/first-run.ps1` (or `bash .shipready/scripts/first-run.sh`) |
| Create local secrets only | `pwsh scripts/setup-secrets.ps1` (or `bash scripts/setup-secrets.sh`) |
| Build | `dotnet build App.slnx && npm --prefix web run build` |
| Lint and format check | `dotnet format App.slnx --verify-no-changes && npm --prefix web run lint` |
| Format (write) | `dotnet format App.slnx` |
| Unit tests (web) | `npm --prefix web test` |
| All tests (needs Docker) | `dotnet test --solution App.slnx && npm --prefix web test` |
| New migration | `dotnet ef migrations add <Name> --project src/App.Infrastructure --startup-project src/App.Api --output-dir Persistence/Migrations` |
| Pending model changes | `dotnet ef migrations has-pending-model-changes --project src/App.Infrastructure --startup-project src/App.Api` |
| Run the whole stack | `docker compose up --build -d` then `https://localhost:8543` |
| Run locally | `docker compose up -d db migrate`, then `dotnet run --project src/App.Api` and `npm --prefix web run dev` |
| Smoke test (stack running) | `npm --prefix web run test:e2e` |
| Preflight (PowerShell) | `pwsh .shipready/scripts/preflight.ps1` |
| Preflight (bash) | `bash .shipready/scripts/preflight.sh` |

## Project layout

- `src/App.Domain/`: entities and business rules; depends on nothing (ArchitectureTests).
- `src/App.Application/`: use cases (`AccountService`) and the ports they need.
- `src/App.Infrastructure/`: EF Core, PostgreSQL, Identity store, audit trail, migrations.
- `src/App.Api/`: endpoints, authentication, authorization, rate limits, headers, pipeline.
- `tests/App.Tests/`: one named test per control (see `shipready.json` `controls`); PostgreSQL
  runs in Testcontainers.
- `web/`: Vite + React + TypeScript SPA, served by the API from `wwwroot` in the container.
- `db/init/`: creates the `app_owner` and `app_runtime` roles on first database start.
- `docs/adr/`: decisions.

## Rules

### Tests

- Never weaken, skip, delete or loosen a failing test to make code pass. Fix the code. If a test
  is wrong, say so, explain why, and change it in a separate commit that says so.
- Every security control ships with a test that fails when the control is removed. Map the test
  to its requirement ID in `shipready.json` under `controls`.
- A bug fix starts with a test that reproduces the bug.
- Do not mock away the thing under test (authorization, transactions, validation). Integration
  tests use the real database through Testcontainers.

### Secrets

- Secrets never enter the repository: not in code, config, compose files, fixtures, docs,
  commit messages or test data. Committed config holds placeholders only.
- Database passwords come from files in `SECRETS_DIR` (`~/.shipready-secrets/<UserSecretsId>/`,
  outside the project; Compose secrets read from `/run/secrets`) or dotnet user-secrets in
  development. Never write a connection string with a password.
- Never put a credential in client-side code. The SPA authenticates with the HttpOnly session
  cookie; `web/src/security/bundle.test.ts` fails the build if the bundle holds one.
- Do not read or edit `.env` files or anything under `~/.shipready-secrets/`. Ask the user instead.
- If you find a secret in the repository, stop and tell the user; it must be rotated, not just deleted.

### Security defaults

- Every endpoint requires a signed-in user unless it says `AllowAnonymous` (fallback policy).
  Load resources by ID together with the owner ID; another user's resource is a 404 (ADR 0001).
- State-changing requests need the `X-XSRF-TOKEN` header (`AntiforgeryValidationMiddleware`).
- Money-like and multi-step operations go through `IUnitOfWork.ExecuteInTransactionAsync`, lock
  rows with `LockOwnedAsync`, and take an `Idempotency-Key`.
- Changes to `IAuditedEntity` types must add an audit record (`IAuditTrail.Record`); the
  `AuditGuardInterceptor` refuses to save them otherwise.
- The app connects as `app_runtime` and never migrates; new tables need grants in a migration.
- Rate limiting, HTTPS with HSTS and security headers are on by default; OpenAPI and `/docs` exist
  in Development only. Errors are RFC 9457 problem details without internals.

### Workflow

- Read `SPEC.md` before changing behaviour. If the change contradicts it, stop and ask.
- Record a significant decision as an ADR in `docs/adr/` using the template.
- Small commits with Conventional Commit messages. Never bypass hooks (`--no-verify`).
- Run preflight before declaring work done, and report its result honestly: list every `fail`,
  `could not run` and `manual` row. Do not say "done" while preflight fails.
- Say plainly what you did not verify. Never claim a command passed unless you ran it.

## Project-specific notes

- Namespaces are `App.*`; rename the solution when the project gets a real name.
- Behind a reverse proxy that terminates TLS, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` so
  HTTPS redirection, HSTS and per-IP rate limits see the real scheme and client address.
