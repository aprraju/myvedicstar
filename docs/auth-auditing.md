# User registration and session auditing

`POST /api/v1/auth/login` and the existing `POST /api/v1/auth/userinfo` use the same business workflow. Both require the existing bearer authentication and API scope, and return exactly `id`, `name`, `email`, `firstName`, and `lastName`. `name` is the stored display name; it is never built by joining first and last name. Identity comes from the validated issuer plus the provider's stable ID: the configured directory ID claim for Entra, and `sub` for Google, Apple, and Facebook. Provider enablement and token validation policies are unchanged.

The first request registers an active account with a database-generated UTC creation time. Later requests synchronize name and email from the same resolved claims used by UserInfo, while preserving internal ID, creation time, and active status. Changes update UpdatedUtc; identical profile requests leave it unchanged. Inactive accounts receive 403 and no profile update or login audit event. `id` and `email` come from the token; `name`, `firstName`, and `lastName` are the stored values returned by the same upsert, so no extra query is made. An unavailable real name resolves to null; email can fall back to an email-shaped preferred_username. Existing column length limits still apply when saving unusually long claims.

The web client calls login on every page load, so a repeated request in a session that is already audited is answered by one read-only query (`IUserRepository.FindUnchangedSessionSignInAsync`): when the account is active, its login for this session hash is recorded and the token would change no stored value, the stored names are returned with no transaction, no audit insert and no account-defaults call. Any difference (a new session, changed claims, an unrecorded session) takes the full path below, and an inactive account still receives 403. Account defaults are therefore ensured once per session; if that best-effort step failed, it is retried at the next session's first login.

EF Core handles registration and auditing in one PostgreSQL transaction. Unique indexes prevent duplicate accounts under concurrent registration and duplicate audit events across requests or API replicas. `myvedicstar.loginaudit` contains `AuditId`, `UserId`, `Time` (UTC), and `Type` (1 for login, 99 for explicit logout), plus the existing client IP and a session hash. Audit history is preserved, and foreign keys prevent deleting referenced users.

## Display name

The display name comes from the claims listed in `Authorize:UserIdentityClaims:Name` (`name` by default), which Entra External ID now issues. Placeholder (`unknown`) and email-shaped values are ignored. It is stored in `myvedicstar."User"."DisplayName"` (up to 256 characters, Entra's limit) next to `given_name` and `family_name`. Sign-in applies two rules:

- A token without a usable display name never clears a stored one.
- After the user edits their profile, sign-in only fills a missing display name. An edited display name stays authoritative even while it is waiting to reach Entra.

`PATCH /api/v1/auth/profile` accepts `displayName` with the other fields. It is trimmed, limited to 256 characters, cannot contain control characters, and cannot be blank, because Entra requires one. `GET`/`PATCH profile` return `displayName`.

### Keeping the database and Entra consistent

The database is the source of truth. A save commits the edited values together with per-attribute pending flags (`FirstNameSyncPending`, `LastNameSyncPending`, `DisplayNameSyncPending`) before Microsoft Graph is called. The Graph update then runs under a PostgreSQL row lock, sends only the pending attributes (`givenName`, `surname`, `displayName`), and clears their flags only after Graph succeeds. If Graph fails or times out, the save still succeeds and returns `nameSyncPending: true`. Sign-in never overwrites the edited names. `POST /api/v1/auth/profile/sync`, or the next save, resends the same idempotent PATCH. If Graph succeeds but clearing the flags fails, the retry only repeats a write Graph has already applied.

## Session identity

If supplied, `X-Auth-Session-Id` must be a UUID generated once for each login session. Send the same value to login, UserInfo, and logout, including after refreshing tokens. It is an idempotency key scoped to the authenticated account, never a source of user identity. Otherwise, the API uses the validated token's `sid`, then `auth_time`, then `iat`. Only the hash of that identifier is stored; access tokens, refresh tokens, and passwords are never stored in user or audit rows.

For tokens containing `sid` or stable `auth_time`, existing clients need no changes to avoid duplicate UserInfo audits across refreshes. If neither is available, the `iat` fallback deduplicates repeated calls using the same token, but renewed tokens may create another login event. Those clients should use the optional session header to maintain accurate session history.

Call `POST /api/v1/auth/logout` with a valid bearer token before clearing client credentials. It returns 204 and appends one logout event per session; retries return 204 without another event. Unknown registered accounts receive 404. This endpoint audits explicit logout; the client must continue its existing provider sign-out and credential cleanup. It does not revoke bearer tokens or infer logout from token expiration, browser closure, or lost connectivity.

## Database configuration and migration

`FeatureFlags:UserPersistence` is enabled in Star defaults and the production deployment manifest. Production enables `Database:UseManagedIdentity`, builds its connection from `Database:Host`, `Name`, `Username`, `Port` (default 5432), and `SslMode`, and uses Entra tokens as connection passwords. `Database:ManagedIdentityClientId` selects a user-assigned identity, falling back to the existing `AZURE_CLIENT_ID`; without either, the system-assigned identity is used. TLS is required. The identity must be registered as a PostgreSQL Entra principal and granted schema/table access. Tokens are acquired only when opening physical connections and cached/refreshed by the Azure SDK; they are never stored in configuration or user/audit tables. `Database:MinimumConnections` (default 6) connections are opened at startup and kept open while idle, so a page that asks for several things at once does not wait for new database sign-ins; count every replica against the server's connection limit. With `Warmup:Enabled` (on in production) the API also runs read-only lookups for an account that does not exist and the main Kundali sections for a made-up birth before it accepts requests, waiting at most `Warmup:MaximumWait` (20 seconds); a failure is logged and never stops the start.

For local password authentication, leave `Database:UseManagedIdentity=false` and supply `Database:ConnectionString` through user secrets or `Database__ConnectionString` through a secret. Development applies pending EF migrations on startup. Production must apply them before deploying this version. The following command is for the password-based migration path; the managed-identity migration job must also acquire an Entra token and use an identity with migration permissions.

```powershell
dotnet ef database update --project src/MyVedicStar.Authorize.Data --connection $env:Database__ConnectionString
```

The migration renames `UserLogin` to `loginaudit`, preserving its rows and timestamps. Existing accounts are assigned the current production Entra tenant issuer, `https://cbece845-e124-4de7-89d3-96a71abb7b83.ciamlogin.com/cbece845-e124-4de7-89d3-96a71abb7b83/v2.0`. Deployments with existing accounts from a different tenant must correct that backfill before applying the migration. Downgrading after adding accounts with matching external IDs across providers requires resolving those identities first, because the old schema supported only globally unique external IDs.

MyVedicDay source, controllers, and contracts are unchanged. Web/mobile UserInfo callers retain the same URL, method, authentication, and JSON response. No web or mobile source projects are present here for device/browser end-to-end testing.

## Validation

Run the Authorize unit/integration suites and the shared-host integration suite. Set `MYVEDICSTAR_TEST_POSTGRES` to an admin connection for a disposable PostgreSQL instance to exercise migrations, upgrade preservation, foreign keys, UTC timestamps, inactive accounts, transaction rollback, and concurrent registration/audit idempotency. Database tests create and remove their own databases.
