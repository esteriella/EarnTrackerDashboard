# Render PostgreSQL configuration repair

## Finding

The supplied deployed exception establishes a configuration parsing failure: Npgsql
received hostname/path text as part of the Boolean `Trust Server Certificate` value.
It fails while constructing connection settings, before a database connection can
be established. This error does not establish database availability or data loss.

The inspected repository converter never concatenates settings and never emits
`Trust Server Certificate` for a normal PostgreSQL URI. Previously, non-URI strings
were passed through without validation. A malformed Npgsql key/value value therefore
reaches EF migration initialization unchanged. The converter also silently ignored
URI SSL modes other than `require`, including `verify-full`.

The live Render value and deployed source revision have not been inspected in this
repair. Neither DATABASE_URL nor a connection-string override is present in the
local process environment. Consequently, the exact origin of the malformed text
(stored configuration versus different deployed code) is not proven. Do not claim
that the current converter corrupts a valid Render URL: tests demonstrate otherwise.

## Repair

`PostgresConnectionString.Normalize` now validates URI and key/value inputs before
EF initialization. URI authority, database path, credentials and query options are
handled independently using System.Uri and NpgsqlConnectionStringBuilder. Encoding
is decoded once; reserved characters in passwords are safely quoted by Npgsql.
Invalid percent escapes, duplicate/unsupported query options, fragments, missing
database paths and invalid ports fail explicitly. Invalid configuration produces a
fixed diagnostic with no input values or original exception attached.

Supported URI query names: `sslmode`, `sslrootcert`, `sslcert`, `sslkey`,
`sslpassword`, `sslnegotiation`, `channel_binding`, `connect_timeout`,
`application_name`, `options`, and `trustservercertificate` (also its spaced form).
Other provider settings can be supplied using a complete Npgsql key/value string;
unsupported libpq-only options are rejected instead of silently discarded.

All six libpq SSL modes are mapped explicitly. `verify-full` becomes Npgsql
`VerifyFull`; `verify-ca` becomes `VerifyCA`. No trust flag is added automatically.
Use certificate validation and the appropriate CA trust configuration; do not repair
this error by enabling certificate trust bypass.

DATABASE_URL retains precedence over ConnectionStrings__DefaultConnection. API
routes, authentication, CORS, and automatic startup migration policy are unchanged.

## Manual Render checks before any deployment

1. Open the existing PostgreSQL service, confirm its state, and use its Connect
   panel as the source of truth for the current endpoint. Do not create a replacement
   database or reset credentials.
2. In the EarnTracker web service's Environment panel inspect `DATABASE_URL`
   privately. Its expected shape is
   `postgresql://<user>:<encoded-password>@<host>:<port>/<database>`.
   Use the existing database's complete Internal Database URL only when the API
   and database share the required Render private network/region. Do not append
   Npgsql semicolon settings to a URI or paste hostname/path text after a Boolean.
3. If the stored value contains the reported malformed trust setting, replace that
   malformed configuration using the existing database's complete URL, preserving
   its credentials. Preserve required TLS options with URI query syntax, such as
   `?sslmode=verify-full` (or `&sslmode=verify-full` after an existing option), and
   provide `sslrootcert` if the certificate requires a CA file. Do not add
   `Trust Server Certificate=true`. Verify certificate hostname compatibility.
   Do not change the fallback connection string expecting it to override DATABASE_URL.
4. In Events, compare the deployed commit with the inspected source. If the stored
   value is a clean URI, investigate a different deployed revision/converter rather
   than changing credentials or guessing at URL edits. Obtain the first exception
   and stack trace with all credential/value text redacted.
5. Review backups and pending migrations separately before approving a redeployment:
   existing startup still automatically applies pending migrations. This repair
   neither starts the API nor invokes migrations against production.
6. After a separately authorized deployment, verify startup logs, `/health`, and a
   safe authenticated read. Existing `/health` reports process health only and does
   not continuously prove database connectivity. A passing parser test is not a
   successful live database connection test.

## Local regression commands

```powershell
dotnet restore src/EarnTrackerApi/EarnTrackerApi.slnx
dotnet build src/EarnTrackerApi/EarnTrackerApi.slnx --configuration Release --no-restore
dotnet test src/EarnTrackerApi/EarnTrackerApi.slnx --configuration Release --no-build --no-restore
```

Tests use synthetic settings only and never open a database connection. They cover
Render endpoints, ports, encoded credentials, SSL modes and certificate paths,
valid key/value settings, malformed input redaction, and the reported Boolean
regression. No production database, credentials, schema or records are changed.

Validation on 2026-11-28: solution restore succeeded; Release build succeeded with
zero warnings and zero errors; all 27 tests passed (zero skipped). `git diff --check`
reported no whitespace errors. Live connectivity and deployed API behavior remain
unverified. Verdict: not ready for an unconditional redeployment until the effective
Render setting/deployed revision and the existing startup migrations are reviewed.
