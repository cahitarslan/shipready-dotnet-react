# 0002. Same-origin cookie session instead of tokens or keys in the browser

- Status: accepted
- Requirements: SR-03, SR-04, SR-05

## Context

A browser client that holds an API key or a bearer token in JavaScript exposes it to every
script on the page and to anyone who reads the bundle. Static keys also cannot say who acted.

## Decision

- ASP.NET Core Identity with individual accounts; the session is a `__Host-` cookie that is
  HttpOnly, Secure and SameSite=Strict, protected by ASP.NET Core data protection (keys stored in
  the database so all instances share them).
- The SPA is served from the same origin as the API (from `wwwroot` in production, through the
  Vite proxy in development). No CORS, no token endpoint, nothing secret in JavaScript.
- Cookies are sent automatically, so state-changing requests also need an antiforgery token in
  the `X-XSRF-TOKEN` header. The SPA reads it from `GET /api/auth/antiforgery`; it is bound to
  the signed-in user and useless to another site.

## Consequences

- Third-party or machine clients need their own identity (a service account with a separate
  scheme) if they ever appear; a shared static key is never added.
- Expired, tampered or foreign cookies are rejected by data protection (tested in
  `AuthenticationTests`).
