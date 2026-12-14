# MyVedicStar API

Identity, email, settings, Vedic profiles and Kundali. Deployed as `ca-myvedicstar-api-prod` behind the gateway prefix
`/myvedicstar/api/v1`; local address `http://localhost:5289`.

Since December 2026 the related code lives in separate repositories:

| Repository | Contents | Star uses it as |
| --- | --- | --- |
| `aprraju/myvedicday` | Panchang, traditions, festivals, Muhurta, location resolution, GeoNames lookups | HTTP: `GET /traditions` and `GET /locations/timezone` (`MyVedicDayApi:BaseUrl`) |
| `aprraju/myvedicstar-astronomy` | Ephemeris, sun and moon events, SPICE provider | `MyVedicStar.Astronomy.*` packages |
| `aprraju/myvedistar-common` | Hosting pipeline, rate limits, caching, AI explanations | `MyVedicStar.Hosting`, `ApiProtection`, `Caching`, `Ai.*` packages |

Settings calls the MyVedicDay API with the signed-in user's bearer token. In production that goes through the
gateway (`https://apim-myvedicstar-prod-xw4t.azure-api.net/myvedicday/`); in development it goes to the local Day
host on `http://localhost:5275/`.

Authenticated `POST /api/v1/auth/login` and `POST /api/v1/auth/logout` add session auditing through Entity Framework and PostgreSQL. User persistence is enabled; configure the database connection and apply the migration before deployment. See [registration and audit configuration](docs/auth-auditing.md).

Use the SDK selected by `global.json`. Private packages require `GITHUB_TOKEN` with package read access; see `nuget.config`.

```powershell
dotnet run --project src/MyVedicStar.API --launch-profile shared
dotnet test MyVedicStar.slnx --configuration Release
./tests/deployment/DeploymentContract.Tests.ps1
```

Use a disposable PostgreSQL database for `MYVEDICSTAR_TEST_POSTGRES`. The `shared` profile name is retained for local launch compatibility. The app has `/health/live` and `/health/ready`. See [deployment instructions](deploy/README.md) for image tags and rollback, and [cache configuration](docs/hybrid-cache.md).
