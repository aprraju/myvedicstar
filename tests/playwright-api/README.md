# MyVedicStar API tests

Playwright tests that call the real API over HTTP. They add to the .NET tests and replace none of them.

| Command                  | What it does                                                                                           |
| ------------------------ | ------------------------------------------------------------------------------------------------------ |
| `npm run test:local`     | Builds the API in this checkout, starts it with a throwaway database and sign-in service, and tests it |
| `npm run test:api`       | Tests **live** (the default): reads only, one request at a time and below the API's limits             |
| `npm run test:reference` | Only the reference cases                                                                               |
| `npm run test:smoke`     | One request for each route, with and without sign-in                                                   |
| `npm run report`         | Opens the last report                                                                                  |

`QA_TARGET=local` or `live` chooses the target for any command.

## Setup

Node 24, `openssl`, the .NET 10 SDK, `dotnet tool install -g dotnet-ef --version 10.0.12` and the PostgreSQL programs (`QA_POSTGRES_BIN` is their folder when they are not in `/usr/lib/postgresql`). Local runs need Linux (WSL is enough). `GITHUB_TOKEN` needs `read:packages`, for the .NET packages and for `@aprraju/api-test-kit`:

```bash
export GITHUB_TOKEN=$(gh auth token)
npm install --userconfig <(echo '//npm.pkg.github.com/:_authToken=${GITHUB_TOKEN}')
npm run test:local
```

`QA_WORKERS` sets the parallel tests of a local run (4). `QA_API_DLL` tests an API that is already built, and `QA_MIGRATIONS_SQL` uses database scripts that are already made.

## What a local run starts

Everything listens on this machine only, on ports 5591 to 5594, and is removed afterwards.

- Two copies of the API with production's default settings. One is for the tests; the other has a database that only `side-effects.spec.ts` uses.
- PostgreSQL, with the SQL that production's migrator applies.
- A stand-in for the two MyVedicDay routes that MyVedicStar calls. The default setting is the production address, so the tests replace it.
- Email stays switched off, so no test can send one.

Each test signs in as a new synthetic user.

## Live

Only routes that are proven to save nothing can be called, see `endpoints.manifest.ts`; `side-effects.spec.ts` is the proof. Without `QA_LIVE_TOKEN` (an access token of the synthetic test user) only the "refuses a request without sign-in" tests run. The others are skipped as `awaiting-live-sign-in`, which is not a pass.

## What is tested

- `contract`: every route is in the manifest, answers, and matches the API's own OpenAPI document.
- `access`: no token, bad tokens, and that nobody can read or change another user's data.
- `account`, `profiles`, `kundali`, `email`: saving, conflicts between two sessions, wrong input, and rules that hold for any birth.
- `side-effects`: which `GET` routes write to the database, also after the answer, without a generated Kundali, without a birth time, and for a user who never signed in.
- `reference`: independently calculated cases, see `test-data/expected-results/README.md`.

In the reference cases, a difference listed in `known-differences.json` is reported by its ID and does not fail, but only for the listed answer where the listed value was expected, or in the listed case. A sign in a divisional chart that lies on a boundary is "too close to judge" only when the chart's rule gives exactly that sign within the case's own tolerance. The ascendant in D60 is not checked, because the API says that it does not offer it. Everything else fails.

## Known bugs

Found by these tests, in `support/known-bugs.ts`. A test for S1 or S2 states the right behaviour and is expected to fail with a 500. After any other answer it fails and asks to remove its `expectBug` line. S5 was found with S2 fixed in a private copy; the test for S2 fails on it as soon as S2 is fixed. For S3 and S4 only the listed fields and formats are excused.

|     | Bug                                                                                                                 | Where                                                                                     |
| --- | ------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------- |
| S1  | Retrying a Kundali answers 500 instead of 409 while a generation is waiting, which it always is                     | `KundaliConflictException` has no status                                                  |
| S2  | Deleting a Vedic profile always answers 500, and the profile stays                                                  | `KundaliRepository.DeleteForProfileAsync` starts a transaction outside the retry strategy |
| S3  | Answers leave out empty values that the OpenAPI document calls required                                             | `JsonIgnore` on required properties                                                       |
| S4  | `birth.time` and `birth.localMeanTime` in `basic-details` do not have the documented format                         |                                                                                           |
| S5  | Once S2 is fixed, a deleted profile still leaves its reports, comparisons, alerts and yearly charts in the database | `KundaliRepository.DeleteForProfileAsync` does not remove them                            |

## Not covered

Emails that are really sent, finished PDF reports (they need Azure storage; the tests check the clear failure without it), answers from the rule engine or written by AI, rate limits except email, and `TARA-BALA-MATRIX`, a table that no route of this API gives.
