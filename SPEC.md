# Spec: accounts and transfers (sample domain)

The sample domain exists to carry the security controls; replace it with the real one.

## Users

- A person registers with email and password (12 characters or more) and signs in. The session is
  an HttpOnly, Secure, SameSite=Strict cookie.

## Operations

| Operation | Endpoint | Rules |
| --- | --- | --- |
| List my accounts | `GET /api/accounts` | Only the caller's accounts. |
| Read an account | `GET /api/accounts/{id}` | 404 unless the caller owns it. |
| Open an account | `POST /api/accounts` | Name 1 to 100 characters; initial deposit 0 to 1,000,000 with at most 2 decimals. Audited. |
| Transfer | `POST /api/transfers` + `Idempotency-Key` header | Both accounts owned by the caller and different; amount above 0, at most 1,000,000, 2 decimals; no overdraft; one transaction under row locks; the same key is applied once (a replay returns the first result, a different request with the same key is 409). Audited. |
| Read the audit log | `GET /api/admin/audit` | Admin role only. |

## Out of scope

Transfers to other users, currencies, statements, password reset and email confirmation.
