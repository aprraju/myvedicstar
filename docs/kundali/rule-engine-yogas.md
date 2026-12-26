# Yogas and Doshas from the MyVedicStar Rule Engine

The Kundali yogas section (`GET /api/v1/kundali/{profileId}/sections/yogas`) shows the Rule Engine's
verdicts and their plain-language interpretation for every rule the engine's active knowledge release
covers. Star's own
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
   - `GET api/v1/knowledge/releases/active` on every read. Findings of the same chart, locale and release
     (id and manifest hash) are reused for up to 2 hours, so a warm read is this one call. A withdrawn
     release stops being served at once, because the engine then no longer names it as active. A fix to
     the engine's own code under the same release can take up to 2 hours to show.
   - `GET api/v1/knowledge/catalog?type=Policy` lists the active release's tradition policies
     (cached 5 minutes per release); the engine evaluates one policy per call.
   - `POST api/v1/evaluations` once per policy, in parallel (contract version `1.0`, scope `Natal`).
   - Nothing else. The per-rule catalog entries (`knowledge/catalog/Rule/{id}`: sources, citations,
     category) are not read, and the findings' `sourceIds` are ignored. A cold read is therefore one
     release call, one catalog call and one evaluation per policy.
4. `KundaliYogaSourceMerger` merges: **where both decide a yoga, the engine's verdict wins**; Star's
   yogas the engine does not cover stay; engine-only yogas are added. Engine rule ids are mapped to
   Star codes in `KundaliYogaCatalogue.RuleEngineRules`; a rule a later release adds without a
   mapping is not shown and is logged (event 7304) until it is mapped.

| Engine state | Shown as |
|---|---|
| Present | `satisfied`, with the release's rendered interpretation |
| Absent | `not-satisfied` |
| Cancelled | `not-satisfied`, with a cancellation line |
| Indeterminate | `indeterminate` ("Cannot be determined"), with the reason in plain words |
| NotApplicable | not shown |

## Content only, no provenance

Owner decision (2026-12-23): "please make sure the backend api does not return From the classical
texts, Source, page folios, transaltion by etc. return only actual text or content".

So each assessment in the response carries only content: name, status and, from the engine, two
optional strings:

- `interpretation`: the text rendered from the release's approved template (present rules only).
- `reason`: why a rule cannot be determined, in Star's plain words (indeterminate only).

How a verdict was reached (family, tested conditions, supporting and opposing placements, exceptions,
cancellations, assessment coverage) is not published either (owner request, 2026-12-24). Star still
holds the conditions and factors internally.

Star does not send, and does not fetch, any provenance: no source or origin label (classical,
modern, calculation), no citation, book, edition, translator, chapter, verse, page or folio, no
source ids, no rule id and no knowledge release. `ruleSetVersion`/`ruleSetVersions` carry Star's own
catalogue version only. The engine keeps its provenance for audit; it is just not part of this
page. The release is still written to Star's log (event 7301) for diagnosis.

The interpretation is the engine's approved text, passed through unchanged. Some templates name the
book in the sentence itself (for example "Brihat Jataka connects this pattern with ...") and the
Kaal Sarp template calls itself a modern definition; rewording those is a knowledge-base content
change in the Rule Engine (a new reviewed release), not a Star change.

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
A successful evaluation logs event 7301 with the release, the number of findings and the duration.
