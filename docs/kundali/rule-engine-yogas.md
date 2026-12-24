# Yogas and Doshas from the MyVedicStar Rule Engine

The Kundali yogas section (`GET /api/v1/kundali/{profileId}/sections/yogas`) shows the Rule Engine's
verdicts, with their sources, for every rule the engine's active knowledge release covers. Star's own
yoga rules still run on every read: they decide the yogas the engine does not cover, and they are the
whole answer whenever the engine is off or gives no answer.

## Flow

1. `KundaliFacade.GetYogasAsync` calculates the chart and Star's own verdicts, as before.
2. `KundaliYogaSourcing` (Business) builds the engine's facts with `KundaliRuleEngineChartBuilder`:
   one D1 chart, per graha the sign, sidereal longitude, whole-sign house (only when the ascendant is
   published), retrograde, combustion (Star's dignity rules), nakshatra and pada. A withheld value is
   sent as `Missing` with a reason (`UNVALIDATED_REFERENCE`, or `BIRTH_TIME_UNKNOWN` for houses
   without an exact birth time). No name, date, time, place or profile id is sent.
3. `IKundaliRuleEngine` (Business port) is implemented by `RuleEngineClient` (Integration):
   - `GET api/v1/knowledge/catalog?type=Policy` lists the active release's tradition policies
     (cached 5 minutes); the engine evaluates one policy per call.
   - `POST api/v1/evaluations` once per policy, in parallel (contract version `1.0`, scope `Natal`).
   - `GET api/v1/knowledge/catalog/Rule/{ruleId}?variant=` per rule for its citations (book title,
     chapter/verse/page) and whether it is a modern definition; cached per release for 12 hours.
4. `KundaliYogaSourceMerger` merges: **where both decide a yoga, the engine's verdict wins**; Star's
   yogas the engine does not cover stay; engine-only yogas are added. Engine rule ids are mapped to
   Star codes in `KundaliYogaCatalogue.RuleEngineRules`; a rule a later release adds without a
   mapping is not shown and is logged (event 7304) until it is mapped.

| Engine state | Shown as |
|---|---|
| Present | `satisfied`, with the release's rendered interpretation and citations |
| Absent | `not-satisfied` |
| Cancelled | `not-satisfied`, with a cancellation line |
| Indeterminate | `indeterminate` ("Cannot be determined"), with the reason in plain words |
| NotApplicable | not shown |

Each assessment carries an additive `source` object: `kind` (`rule-engine` or `star`), `basis`
(`classical`, `modern` for a modern definition such as Kaal Sarp, or `calculation`), `release`,
`ruleId`, `interpretation`, `reason` and `citations[]`. `ruleSetVersions` lists the knowledge
release next to Star's catalogue version.

Not changed: remedies and the Ashtakoota Manglik comparison still read Star's own yoga rules.

## Authentication and configuration

Star calls the engine's internal ingress over HTTPS with an app-only token from its managed identity
(`AZURE_CLIENT_ID`) for the engine's scope. The engine authorizes on its app roles; Star's identity
holds `Evaluation.Invoke` and `Knowledge.Read`. No secret and no user token is involved; the token is
never logged.

| Setting | Meaning |
|---|---|
| `RuleEngine__BaseUrl` | The engine's base address. Absent: the engine is not used on that host. |
| `RuleEngine__Scope` | `api://{engine app id}/.default`. Required with a base URL. |
| `RuleEngine__Enabled` | Feature flag, default `true`. `false` turns the engine off without a redeploy of code. |
| `RuleEngine__Timeout` | Budget for one yogas read's engine calls, default 5 s. |
| `RuleEngine__FailureCooldown` | After a failure the engine is skipped for this long, default 30 s. |

Production values are in `deploy/environments/prod.json`.

## Failure behaviour

The page never fails because of the engine. Every failure (flag off, unreachable, timeout, 401/403,
503 `CatalogUnavailable`, an unreadable body) returns Star's own yogas and logs one warning
(event 7302, with the reason and HTTP status, never a chart fact); a failure also opens the cooldown.
A missing citation costs only that rule's citation line (event 7305). A successful evaluation logs
event 7301 with the release, the number of findings and the duration.
