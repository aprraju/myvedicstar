# Kundali acceptance pass — 2026-12-13

Scope: walk the 24 stories in api#10 against the actual product behaviour, per owner directive.
Merges were NOT re-verified (done previously). This tests behaviour.

## Environment actually exercised

- UI repo `/mnt/disk/repos/myvedicstar-ui`, branch `main` at `e9024ba`.
- **Playwright e2e against the production build** (`vite build && vite preview`), backend mocked with fixtures.
  This is the closest thing to a real acceptance run available: no live API exists on this host
  (nothing listening on :5000, no API process), so a browser walk of the true stack was not possible.
- Full e2e suite: **135 passed (2.0m)** across desktop-chromium and mobile-chromium.

## Principal finding: the Kundali feature has NO end-to-end coverage

```
$ ls e2e/*.spec.ts
account-management  entra-pkce  foundation  geonames
mobile-dashboard  mobile-festivals  mobile-good-time
public-experience  tablet-layout

$ grep -rln '/kundali' e2e/
(no output)
```

There are nine e2e specs and **not one navigates to the Kundali route**. The route exists and is wired
(`router.tsx:103 path: routes.kundali` → lazy `KundaliPage`, behind `protectedPage`), so this is a gap in
test coverage of the product's largest feature area, not a routing defect.

**Consequence for acceptance — stated plainly:** **merged is not accepted.** The 24-story "delivered" claim in
api#10 is a claim about merged code, not about working software. No story can be marked accepted on
behavioural evidence, because no behavioural evidence exists for the route: component and unit tests are
not acceptance evidence for a page nobody opens in a browser.

**The missing artefact is specific:** e2e navigation to `/kundali`. Nine specs exist; none performs a
goto or visit to that route. The only two occurrences of "Kundali" in the whole e2e suite are comments
(mobile-dashboard.spec.ts:136 and :182, about the #79 More-first navigation decision).

## What IS verified, and how far it goes

| Story | Verified by | Level |
|---|---|---|
| KUN-13 transits | backend tests + facade regression (mutation-proven) | unit |
| KUN-15 compare | 32 component tests in `features/kundali/compare/` | component |
| KUN-17 reports | `features/kundali/reports/` component tests | component |
| KUN-11 ashtakavarga, KUN-12 bala, KUN-20 capabilities | section tests | component |
| KUN-22/23/24 caching, propagation, deletion | `features/kundali/caching/` tests | component |

None of the above exercises the page as a user meets it: profile selected → section rendered → error
handled → data persisted across a reload.

## Stories whose acceptance genuinely cannot be claimed

All 24, for the same reason — with two specific behaviours that are the likeliest to fail first if an
e2e pass is written:

1. **KUN-22 stale-result rejection across a reload.** Component tests cover the revision logic; nothing
   proves a real browser reload does not show a superseded result.
2. **KUN-23 deletion cascade against live UI state.** Deletion is covered at the API and unit level; no
   test proves the UI drops dependent sections and revoked shares after a delete.

## Recommended next action

Write **one** `e2e/kundali.spec.ts` covering the spine: authenticated entry → profile select → overview
renders → one section with real fixture data → failure path shows the correct cause. That single spec
converts the largest block of api#10 from "component-tested" to "accepted".

I have not written it yet — it needs an authenticated fixture strategy (`entra-pkce.spec.ts` shows the
pattern) and an owner decision on whether mocked-fixture e2e counts as acceptance, given no live API is
available on this host.
