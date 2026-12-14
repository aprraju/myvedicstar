# MyVedicStar and MyVedicDay

| API | Owns | Deployment solution | Default local address |
| --- | --- | --- | --- |
| Star | Identity, email, settings, profiles, Kundali and GeoNames | `MyVedicStar.Deployment.slnx` | `http://localhost:5289` |
| Day | Panchang, traditions, festivals, Muhurta and location resolution | `MyVedicDay.Deployment.slnx` | `http://localhost:5275` |

Each host loads its own settings, publishes its own OpenAPI document and requires the existing API audience. The two apps share middleware source and library projects. Neither host references or starts the other.

Authenticated `POST /api/v1/auth/login` and `POST /api/v1/auth/logout` add session auditing through Entity Framework and PostgreSQL. User persistence is enabled; configure the database connection and apply the migration before deployment. See [registration and audit configuration](docs/auth-auditing.md).

Use the SDK selected by `global.json`. Private packages require `GITHUB_TOKEN` with package read access; see `nuget.config`.

```powershell
dotnet run --project src/MyVedicStar.API --launch-profile shared
dotnet run --project src/MyVedicDay.Api --launch-profile http
dotnet test MyVedicDay.sln --configuration Release
dotnet test MyVedicStar.slnx --configuration Release
dotnet test tests/MyVedicStar.Host.Tests.Integration --configuration Release
./tests/deployment/DeploymentContract.Tests.ps1
```

Use a disposable PostgreSQL database for `MYVEDICSTAR_TEST_POSTGRES`. The `shared` profile name is retained for local Star launch compatibility. Both apps have `/health/live` and `/health/ready`. See [deployment instructions](deploy/README.md) for image tags and rollback.

See [Day documentation](docs/day/README.md) and [cache configuration](docs/hybrid-cache.md). Configure GeoNames using `GeoNames__Enabled` and `GeoNames__Username` with an account enabled for web services.
