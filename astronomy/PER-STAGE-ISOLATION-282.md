# api#282 — per-stage isolation of the planetary residual

Which stage produces the residual, and which stages are not running at all.

**Coverage: all 7 epochs (1901–2099), planets only.** Stated here rather than left to inference, because a stage
conclusion drawn from one epoch is weaker than one drawn across the grid — and "does this stage dominate" is only
answerable across an epoch range, since a constant contribution (a frame offset) and a geometry-dependent one
(light-time, aberration) are indistinguishable at a single epoch.

## Three states, not two

| Planet | max | mean | dominant | frame | light-time | aberration | nutation | sidereal |
|---|---|---|---|---|---|---|---|---|
| Jupiter | 373.2 | 225.6 | ElementSeries | correct | NOT APPLIED | **NOT APPLIED** | NOT APPLIED | NOT APPLIED |
| Mars | 48.0 | 25.6 | ElementSeries | correct | NOT APPLIED | **NOT APPLIED** | NOT APPLIED | NOT APPLIED |
| Mercury | 66.4 | 32.8 | ElementSeries | correct | NOT APPLIED | **NOT APPLIED** | NOT APPLIED | NOT APPLIED |
| Saturn | 1292.0 | 546.8 | ElementSeries | correct | NOT APPLIED | **NOT APPLIED** | NOT APPLIED | NOT APPLIED |
| Venus | 70.6 | 31.1 | ElementSeries | correct | NOT APPLIED | **NOT APPLIED** | NOT APPLIED | NOT APPLIED |

## Aberration is ABSENT — the 20.4898″ is the size of the omission

The planet path applies **no** aberration. `SolarPosition` applies 20.4898″/AU **for the Sun only**;
`KeplerianPlanetEphemeris` has no aberration term at all. So:

- The 20.4898″ figure below is **the size of what is missing**, not a correction that was made.
- It must **never** be read as "aberration is implemented" or "aberration is handled".
- It was **reported, not fixed.** Adding it would move every residual in the table above and destroy the baseline
  established by api#282's first deliverable. A fix is a separate, deliberate change with its own before/after numbers.

This asymmetry — Sun has aberration, planets do not — is an assertion, not a note: a test fails if the planet path ever
starts applying aberration without that explicit decision.

## Why the element series is the dominant stage

The frame stage is **applied and verified**: planets are precessed J2000 → date using
`EclipticOfDate.PrecessionArcseconds`, the same function the reference generator uses. A *missing* frame correction
produces the ~1300″ signature; it is absent from every row.

Every other stage is **not applied** and therefore contributes nothing:

- **Light-time** — no retardation is applied. Its omission scales with the planet's angular speed, largest for
  Mercury. In the earlier Saturn investigation, light-time for Saturn was bounded at ~6.5″, against a 1292″ residual.
- **Nutation** — mean equinox throughout; ~17″, constant across epochs if present on one side only.
- **Sidereal** — tropical only; ayanamsa is applied at the kundali layer, not here.

With frame correct and the others absent, the residual is attributable **by construction** to the element series. That
is what makes the mapping verifiable rather than asserted.

## This verifies the diagnostic mapping in api#285's conventions doc

`astronomy/SPICE-COMPARISON-CONVENTIONS-282.md` proposes: "1300″ means frame, tens of arcseconds means abcorr,
arcseconds that do not improve with a kernel swap are numerics."

- **Frame** — measured as applied-and-correct. The ~1300″ frame signature does **not** appear, correctly, because
  the frame fix (api#281) is in place.
- **Aberration** — measured as **absent**, and its omission is ~20.5″, i.e. "tens of arcseconds" territory for the
  inner planets. The convention doc's "tens of arcsec means abcorr" is consistent with the size of the omission.
- **Element numerics** — dominant for all five planets, and does not shrink with any convention change made here.

So the mapping holds **against the analytical series**: no stage other than the element series can account for the
observed residuals, and the one stage the doc attributes "tens of arcseconds" to is measurably absent.

## Not done, deliberately

- **No aberration fix.** Reported absent and left absent.
- **No threshold, no tolerance change, no SPICE numerics.**
- The per-stage sweep is **attribution of the existing residual**, not an independent re-derivation of each stage in
  isolation from first principles (that would be a second ephemeris implementation to maintain).
