# Render startup configuration

The cryptocurrency HTTP client has been removed. No cryptocurrency-specific
services, controllers, jobs, frontend calls, packages or database models were found.
`ExternalServices__Crypto` is no longer required and can be removed from Render
after this change is deployed. Password/token cryptography remains in use.

## Complete environment checklist

The main `appsettings.json` is ignored and absent from a clean Git checkout. Render
must supply the settings below; local User Secrets do not populate production.
Use the existing secrets privately, never copy them into this document or Git.

| Environment variable | Requirement |
| --- | --- |
| `DATABASE_URL` | Existing PostgreSQL URL, or a complete Npgsql connection string. Takes precedence over the fallback below, even if malformed or empty. Preserve credentials and required TLS verification. |
| `ConnectionStrings__DefaultConnection` | Alternative only when `DATABASE_URL` is absent. Not necessary when a valid `DATABASE_URL` is present. |
| `HashHelper__SecretKey` | Required; at least 32 UTF-8 bytes. Preserve the existing production pepper: changing it breaks existing password/token verification. |
| `Jwt__Key` | Required; at least 32 UTF-8 bytes. Preserve the existing production signing key. |
| `Jwt__Issuer` | Required; `EarnTrackerApi` for the documented setup. |
| `Jwt__Audience` | Required; `EarnTrackerWeb` for the documented setup. |
| `PayPal__ClientId` | Required for the retained PayPal integration; existing provider credentials. |
| `PayPal__ClientSecret` | Required for PayPal OAuth; existing provider secret. |
| `PayPal__BaseUrl` | Required; `https://api-m.sandbox.paypal.com/` for the existing Sandbox integration. Use credentials for that environment; do not switch to live as part of this repair. |
| `PayStack__ClientSecret` | Required for the retained Paystack integration; existing test secret for the current test setup. |
| `PayStack__BaseUrl` | Required; `https://api.paystack.co/`. |
| `AllowedOrigins__0` | Required for the intended browser CORS policy: `https://earn-tracker-chi.vercel.app`. Without this setting the code falls back to localhost, which is unsuitable for direct production browser calls. Add further approved origins using consecutive indexes. |
| `ASPNETCORE_ENVIRONMENT` | Set `Production`; disables development documentation and development-only behavior. |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | Set `true` for the documented Render HTTPS proxy setup; HTTPS redirection remains enabled. |
| `PORT` | Supplied by Render; a valid port binds the API to `0.0.0.0`. Do not hard-code a replacement. |

Optional: `Jwt__MaxAge` defaults to 10 minutes (valid range 1–1440);
`Jwt__MaxRefreshAge` defaults to 20 minutes (at least MaxAge, at most 43200).
Logging levels have framework defaults; no logging API key, queue, scheduler, or
other external API URL is required. Serilog writes to console and local `logs/`;
the container must allow that path to be written.

PayPal and Paystack remain required because their authenticated controller routes
are still in use. Configuration validation checks presence and URL syntax; it does
not verify provider credentials or make provider requests during startup.

## Deployment review

- Existing Render web service: Docker, root `src/EarnTrackerApi`, Dockerfile
  `Dockerfile`, entrypoint `dotnet EarnTrackerApi.dll`, .NET 10 runtime. No separate
  custom start command is needed when using this Dockerfile. Health path `/health`.
- Confirm the existing PostgreSQL instance is available and that its internal
  endpoint is appropriate for the API's Render network/region. Do not recreate it.
- Review the effective `DATABASE_URL` for the earlier malformed Boolean setting.
  The parser rejects invalid settings with a redacted diagnostic; never enable
  certificate trust bypass to work around it.
- Startup still applies pending EF migrations before listening. Review pending
  migrations and backups before authorizing deployment. This change adds no model
  or migration changes and does not run production migrations.
- `/health` is process health, not ongoing database readiness. Following a separately
  approved deployment, inspect startup logs and test a safe authenticated read.
- Frontend proxy precedence is `EARNTRACKER_API_URL`, `NEXT_PUBLIC_API_BASE_URL`,
  `NEXT_PUBLIC_API_URL`, then localhost. Set the existing Vercel production backend
  URL appropriately; its deployed value has not been verified in this work.

## Local validation boundary

Startup regression tests clear configuration sources, supply only retained services,
validate dependency-injection scopes/registrations, resolve authentication, tracking
and provider services, and invoke the real production pipeline. An EF connection
interceptor stops before the first database connection. This demonstrates startup
passes the former crypto failure and reaches database initialization without opening
a socket, sending payment requests, or applying schema changes. It does not prove
that production PostgreSQL or provider credentials work.

No commit, push, deployment or live configuration change is performed by this work.

Validation on 2026-11-28: dependency restore succeeded; Release solution build
passed with zero warnings and zero errors; all 33 tests passed with zero skipped
(27 parser tests and 6 startup/configuration tests). The initial smoke-test harness
encountered Windows Event Log write restrictions; it now uses console logging in
the isolated test host. Production logging code is unchanged.

Ready for review and commit/push. Redeployment requires the configuration checklist
and existing migration review above; production success is not yet verified.
