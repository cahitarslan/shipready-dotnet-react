# 0003. Migrations run as a separate step with an owner role; the app uses a runtime role

- Status: accepted
- Requirements: SR-02, SR-17 (append-only audit), least privilege

## Context

An app that migrates on startup must connect with DDL rights, so a SQL injection or a stolen
connection string can drop tables or rewrite the audit trail. Several instances starting at once
can also race on the same migration.

## Decision

- `db/init/01-roles.sh` creates `app_owner` (owns the database and schema) and `app_runtime`.
- Migrations run with `dotnet App.Api.dll migrate` as `app_owner`: the compose `migrate` service,
  a CI or release job, never the web process.
- The `RuntimeRoleGrants` migration grants `app_runtime` only the DML it needs: no DDL, no DELETE
  on business tables, only SELECT and INSERT on `AuditLog`. A trigger rejects UPDATE and DELETE
  on `AuditLog` for every role.
- Every new table needs its grants in the migration that creates it.

## Consequences

- Tests prove the runtime role cannot run DDL or delete audit rows (`AuditTests`).
- A deployment has one more step (run `migrate` before rolling out the new version), which also
  gives a natural place for the rollback rehearsal (SR-26).
