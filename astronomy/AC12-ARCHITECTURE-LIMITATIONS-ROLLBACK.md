# Astronomy engine — architecture, limitations and rollback (AC-12, api#274)

**This is an index, not a duplicate.** AC-12 asks for one document covering architecture, configuration, supported
ranges, limitations, deployment, validation results and migration/rollback. Each of those already exists as a
maintained artefact, and copying their content here would create a second source of truth that drifts. This page says
where each answer lives, and states the limits that must not be lost.

Last verified against `main` at `3266057`.

---

## 1. Architecture

The engine is a standalone solution, `astronomy/MyVedicStar.Astronomy.slnx`, with separated projects: **Core**
(ports, value types, capability boundary), **Jpl.Provider** (CSPICE P/Invoke), **Coordinates**, **Events**, **Houses**,
**Tests**.

**The port is unchanged.** `IEphemeris` (`src/MyVedicDay.Astronomy.Calculation/Ephemeris.cs`) still has its four
methods taking Julian Day **UT** and returning tropical, mean-equinox-of-date values. The SPICE provider sits behind
that port; it is not a parallel interface. Consumers — Panchang, Festivals, Muhurta, Kundali — did not change.

→ `astronomy/SolutionDependencies.md`, `astronomy/FR-06-PROVIDER-MIGRATION.md`

## 2. Configuration and provider selection

| Key | Values | Default |
|---|---|---|
| `Astronomy:Provider` | `analytical`, `spice`, `compare` | `analytical` |

An absent, empty or whitespace-only key resolves to `analytical` — the same as an explicit `analytical`, asserted by
`ProviderCutoverGuardTests`. **An unknown value is a startup failure, never a silent fallback.**

→ `astronomy/FR-06-CUTOVER-RECORD.md` §1, §5

## 3. Supported date range

**1900-01-01 to 2100-12-31** (`SupportedDates.MinYear`/`MaxYear`), matching what the ephemeris and ΔT model are
verified for. The AST-09 corpus is generated inside this span deliberately: measuring outside the engine's own claim
would fail for scope rather than accuracy.

## 4. Validation results — read this before quoting any accuracy figure

**The accuracy target is NOT met, and this document does not claim otherwise.**

- `astronomy/AST-09-MEASURED-STATE.md` — what the corpus actually proves, with per-instant residuals.
- `astronomy/horizons-reference.json` — the measured rows against JPL Horizons (DE441), with provenance and the
  known convention gap (aberration) recorded, plus the rejected derivations.
- `astronomy/horizons-corpus-spec.json` — the **enumerated** 10,000-case matrix. This is **not a measurement**; its
  `$comment` says so, and a test asserts it cannot be read as one.

Measured state: planets miss the 1″ target by roughly **1300″** at the tested epochs; the Sun sits at ~13.7″ and ~6.4″
against 1″. The shortfall is documented, not waived, and no tolerance has been widened to make a suite green.

## 5. Known limitations (state these, do not document them away)

1. **SPICE body numerics are unwritten.** `GetTropicalLongitude` throws a typed `NotImplementedException`. On a host
   *with* the toolkit the engine still cannot produce body positions.
2. **Equatorial/parallax on SPICE refuses rather than approximating.** A zero would move moonrise/moonset with no
   evidence trail, so the adapter raises instead.
3. **The analytical provider is not deleted.** It is the permanent rollback path and remains selectable.
4. **The default is `analytical`.** SPICE is opt-in per host until its numerics exist and are validated.

→ `astronomy/FR-06-CUTOVER-RECORD.md` §3 ("What has NOT been proven")

## 6. Deployment

CSPICE is built from pinned, checksum-verified sources at **image build** time — never downloaded at runtime — and
kernels are mounted read-only. Toolkit version, URLs and SHA-256 hashes live **only** in
`deploy/scripts/provision-spice.sh`; the CI and deploy paths both call it, and a test forbids either from restating
the pin.

→ `astronomy/PACKAGING.md` (packages, consumer proof, image contents)

## 7. Rollback

Rollback is **configuration-only**: set `Astronomy:Provider` to `analytical`. No redeploy, no data migration.

The analytical provider stays in the tree permanently precisely so this is a proven capability rather than an untested
claim — it is the only rollback path in the scenario (provider failure) where it matters.

→ `astronomy/FR-06-CUTOVER-RECORD.md` §5

## 8. Licensing and provenance

→ `astronomy/FR-08-LICENSING-EVIDENCE.md`, `astronomy/FR-08-DEPENDENCY-INVENTORY.md`,
`astronomy/THIRD-PARTY-NOTICES.md`

No Swiss Ephemeris / SwissEphNet / `.se1` artefact appears in production dependencies; a test asserts their absence by
name.

---

## What this document does not do

It does not restate the numbers — it points at the artefacts that are generated or measured, because a hand-copied
figure goes stale silently. It does not claim the accuracy target is met, because it is not. And it does not claim the
default is flipped, because it is not: `FR-06-CUTOVER-RECORD.md` records the deferral and the reason.
