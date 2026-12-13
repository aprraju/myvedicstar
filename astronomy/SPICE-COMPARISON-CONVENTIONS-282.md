# SPICE planetary numerics — comparison conventions (api#282)

**Status: binding, established before any numeric is compared.** This document is the precondition the architect
attached to numerical validation: a number that is right under one convention and wrong under another is not
yet a numeric. Nothing below may be silently varied per test.

Owner target unchanged: **maximum residual ≤ 1″ per planet** against an independent reference.

---

## 1. Reference source

**JPL Horizons OBSERVER tables, ephemeris DE441**, retrieved through
`https://ssd.jpl.nasa.gov/api/horizons.api`.

This is the only ground truth permitted. **The analytical Keplerian provider is explicitly forbidden as ground
truth** (architect ruling, api#282) — it is the thing being replaced, so agreeing with it would prove nothing.

Fixtures are checked in and tests never call the network. The existing harness
`astronomy/planetary-validation-epochs.json` (35 rows: Mercury–Saturn × 7 epochs sampled 1901..2099) is **reused, not
duplicated**. Its `provenance` block already declares the query and is the normative statement; this document
restates it so the SPICE side can be compared against the same definitions rather than a paraphrase.


## 1a. Validity span of every party — state it before reading any residual

| Party | Effective span | Source |
| --- | --- | --- |
| **JPL DE440 kernel** | 1800-01-01 .. 2200-12-31 | `astronomy/FR-08-DEPENDENCY-INVENTORY.md:51` |
| **JPL DE441 kernel** | extended; nominally begins before year 1, floored at what `DateOnly` can represent | same file, `:52` |
| **Horizons reference rows** | the 7 epochs in the harness, 1901..2099 | `planetary-validation-epochs.json` |
| **Product supported range** | **1800–2050** | owner ruling on api#282 — see the note below |

### The kernel span does NOT widen the product range

DE440's 1800–2200 is what the **file contains**. It is not what the product offers. The product supported range is
**1800–2050** for every provider, SPICE included. **A reader must not conclude from this page that SPICE earns an
extra 150 years** because its kernel reaches 2200: the range is a product decision applied at the same gate for
both providers (`SpiceConfiguration.CoversDate` delegates to `AstronomyCapabilities.IsSupportedDate`), and a SPICE
date outside 1800–2050 is refused exactly as an analytical one is.

That matters for what a residual means. Because the product range (1800–2050) is now *identical* to JPL's
analytical element fit range, the analytical side's old excuse is gone too: the previous note that the two worst
epochs sat outside a 1800–2050 fit no longer describes a case the product can reach. Within the shipped range,
**neither provider has a fit-range reprieve.** A residual at either edge is the numerics or the conventions, and
must be investigated as such.

This asymmetry is stated deliberately: it is the first thing a reader needs, and it changes what a number *means*.

## 2. Reference frame

| Axis | Convention | Note |
| --- | --- | --- |
| Inertial frame for SPICE state | **J2000 / ICRF** | `spkezr_c` frame string `'J2000'`. Not `'ECLIPJ2000'` — see below. |
| Published comparison frame | **Ecliptic of date, apparent** | What Horizons `QUANTITIES='31'` (`ObsEcLon`/`ObsEcLat`) returns. |
| Transformation between them | Precess J2000 ecliptic → ecliptic of date | Uses the same `EclipticOfDate` routine the reference generator uses, so both sides share one transform. |

**Why not ask SPICE directly for ecliptic-of-date?** Because then the transform would be *inside* SPICE and the
comparison could not distinguish "SPICE is wrong" from "our precession call is wrong". Fetching J2000 from
`spkezr_c` and applying one explicit, shared transform keeps the frame stage isolated — which is the
per-stage property api#282 §3 requires.

**Never mixed in one table:** Sun, Moon and Mean Node are mean-equinox-of-*date*. They must never share a table
with J2000-frame planets. That is precisely the api#279 defect (a ~1300″ frame mismatch that cost a day).

## 3. Time scale — the chain, with each offset named and sourced

```
UTC  --(+ leap seconds)-->  TAI  --(+32.184 s, exact)-->  TT  --(+periodic term)-->  TDB  --(x 86400 s)-->  ET
```

| Step | Offset | Source — named, not hardcoded |
| --- | --- | --- |
| UTC → TAI | announced leap seconds | `TimeScales.TaiMinusUtcSeconds`, IERS Bulletin C table. **Not a constant**: a hardcoded leap count is wrong the moment the next one is announced. |
| TAI → TT | **+32.184 s, exact by definition** | `TimeScales`; it is a definition, so no data source is needed or permitted. |
| TT → TDB | periodic term, max ≈1.7 ms | `TimeScales.TdbMinusTtSeconds` (leading periodic term). 1.7 ms is ≈0.00002″ of planetary motion — far below 1″. |
| TDB → ET | `(JD_TDB − 2451545.0) × 86400` | `spkezr_c` takes ephemeris *seconds* since J2000 TDB, not a JD. This is a units change, not a scale change. |
| ΔT (TT − UT1) | Espenak–Meeus polynomials | `TimeScales.DeltaTSeconds`, NASA Five Millennium Canon. Used for UT↔TT where the input is UT. |
| UT1 − UTC | modelled as **zero** | `TimeScales.Ut1MinusUtcSeconds`. Below 0.9 s; stated rather than left implicit. |

**Engine input is `JulianDayUt` (UTC scale).** Unchanged; both ports take it.

### Why this chain is testable

- The conversion is **one named function** (`TimeScales.UtToTdb`) used by both the implementation and the
  validation test. If the test converted independently, a conversion bug would be reproduced by the test and
  the two would agree — agreement would prove nothing.
- `IsLeapSecondTableApplicable` exists, so a date past the announced table is **reported, not extrapolated**:
  the implementation must fail loudly there rather than silently assuming no new leap second.
- Round-trip property: `UtToTdb` then the inverse must return the input within the periodic term's own
  magnitude. That is a test that can fail.

**What is not testable, and why it is still safe:** the assumption UT1−UTC = 0 cannot be falsified by this
harness, because no IERS Earth-orientation data is consumed. It is bounded at <0.9 s, which is ≈0.01″ of
planetary motion — two orders below the 1″ target — so it cannot mask a pass or cause a fail at this
precision. If the target ever tightens below ~0.05″, this assumption becomes live.

## 4. Observer position

| Request | Observer string | Meaning |
| --- | --- | --- |
| `PositionCenter.Geocentric` | `'EARTH'` | Body seen from Earth's centre. |
| `PositionCenter.Heliocentric` | `'SUN'` | Body seen from the Sun's centre. |
| `PositionCenter.Topocentric` | `'<observer>' via `spkposr`/`sitelb_c` | Requires `ObserverLocation`; no implicit location. |

Horizons fixture rows are **geocentric** (`CENTER=500@399`). A heliocentric or topocentric comparison therefore
requires its own reference rows and **must not reuse the geocentric fixture** — comparing a heliocentric SPICE
result against a geocentric Horizons row would produce a residual of up to 180°, which is a convention error of
exactly the class this document exists to prevent.

## 5. Correction settings — the axis that produced the 1300" incident

| Convention | SPICE `abcorr` | Includes |
| --- | --- | --- |
| `PositionConvention.Geometric` | `'NONE'` | Instantaneous position; no light-time, no aberration. |
| `PositionConvention.Apparent` | `'LT+S'` | Light-time + stellar aberration. |

`'LT+S'` is the correct match for Horizons `ObsEcLon` **only because Horizons OBSERVER tables already apply
light-time and aberration**.

### What each wrong choice looks like — so a residual is diagnosable

A convention that is merely declared is not falsifiable. These are the signatures, so a reader can tell **wrong
convention** from **wrong numerics** without re-deriving them:

| Mistake | Residual signature | Why |
| --- | --- | --- |
| Compared a J2000-framed product against an ecliptic-of-date reference (the api#279 defect) | **~1300″**, growing roughly linearly with epoch distance from J2000, ~0 at J2000 | Precession accumulates ~50″/yr; at 26 yr from J2000 that is the observed ~1300″. **This exact number must never appear again.** |
| Used `abcorr='NONE'` against apparent reference | **tens of arcseconds**, planet-dependent, sign varying, **near zero at J2000 only by coincidence of geometry** | Aberration is ~20″ for Earth-orbiting geometry; light-time adds a planet-motion term that scales with that planet's angular speed. Mercury swings widest, Saturn least. |
| Used `abcorr='LT+S'` against geometric reference | same magnitude as above, opposite sign | The correction is applied once but the reference has none. |
| Compared heliocentric SPICE against geocentric Horizons | **up to ~180°** | Different observer entirely. Not a small residual; a different quantity. |
| One day of time-scale error | **~1° for the Moon, arcminutes for Mercury**, arcseconds for outer planets | Angular rate times 86400 s. Detected first on the fastest body, which is why Sun/Moon never share a planet table. |

**The 1″ target is only meaningful in the last row of that table's regime: within tens of arcseconds.** If a
residual is 1300″, no one should be tuning numerics — the frame is wrong. If it is 20″, check `abcorr`. If it is
in the arcseconds and *does not* improve with a kernel swap, it is the numerics.

## 6. Precession, nutation, sidereal

Applied in this order, as separate stages so a residual can be attributed:

1. `spkezr_c` → J2000 inertial Cartesian (geometric or apparent per §5)
2. J2000 ecliptic → **ecliptic of date** (precession; zero at J2000 by construction)
3. Obliquity/rotation to the of-date ecliptic longitude
4. Sidereal conversion only if a sidereal request was made, using the request's explicit `Ayanamsa`

J2000 is the **zero-precession control**: any residual at J2000 cannot be precession, so it isolates the
ephemeris itself. The epoch grid always includes it for this reason.

## 7. Provider identity and accuracy capability

A caller must be able to tell which provider produced a number and what its accuracy is (§5 of the assignment).
That is expressed as, and must remain consistent with, the existing `AstronomyProvenance`:

- `EngineVersion`, `EphemerisSource`, `KernelIdentifier` — from the loaded kernel, not from configuration
- The capability report distinguishes the SPICE provider's declared accuracy from the analytical provider's

## 8. No silent fallback

If high precision is required and SPICE (toolkit or kernel) is unavailable, the call **throws**. It does not
substitute the analytical provider. `SpiceUnavailableException` is the existing mechanism and must remain so.

Consequence for the validation test: the SPICE numeric tests **skip only when the native toolkit is genuinely
absent**, and the skip must be reported as "not executed", never as "passed". A green suite that never ran the
numerics is the silent-downgrade defect wearing a different hat.

## 9. What a passing test means

A SPICE test passes when, **for every epoch in the grid and every planet**:

```
|longitude_spice − longitude_horizons| ≤ 1.0 arcsecond
```

with both sides produced under the conventions above. A test that passes at one epoch, or that compares against
the analytical provider, or that skips silently, does not establish this.

## 10. Open item that is NOT a convention

Whether the shipped DE440/DE441 kernel set meets 1″ across the product range **1800–2050** is an empirical question
harness answers; it is not decided by this document. This document only guarantees that when the harness answers,
it answers the same question on both sides.
