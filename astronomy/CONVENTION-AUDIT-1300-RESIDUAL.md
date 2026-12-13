# api#279 — Convention audit: the ~1300″ planetary residual

**Verdict: the residual is a COMPARISON-CONVENTION MISMATCH, not an analytical defect.** The analytical provider
returns longitudes in the **J2000 ecliptic**; the Horizons reference rows are **ecliptic of date**. The comparison
subtracted one from the other without applying precession between them. Applying it collapses the residual from
~1300″ to single-digit-to-tens of arcseconds for four of five planets.

This is architect Option 2, confirmed by measurement rather than assumed.

---

## The mismatch

| Side | Convention | Source |
|---|---|---|
| Analytical provider | **J2000 ecliptic and equinox** | `IPlanetEphemeris` remarks: *"Longitudes are referred to the J2000 ecliptic and equinox."* `PlanetEphemeris.cs` |
| Horizons reference rows | **Ecliptic of date** | `horizons-reference.json` — `QUANTITIES='31'` ObsEcLon, observer table |
| Comparison | subtracts them directly | `CorpusEvaluation.EngineLongitude` → `planets.TropicalLongitude(...)`; no precession applied |

General precession in longitude is ~50.3″/year, so the frames diverge by **0″ at J2000** and by **1317.8″ by 2026**.

## The measurement

Precession via `EclipticOfDate.PrecessionArcseconds` (Meeus 21.5 — already in the repo, unused on this path):

```
p = 5029.0966 t + 1.11113 t² ,  t = Julian centuries from J2000
JD 2451545.0 (2000-01-01): p =    0.0″
JD 2461115.0 (2026-03-15): p = 1317.8″
```

Measured residuals against Horizons, and after adding precession:

| Body | JD 2451545 residual | after +p | JD 2461115 residual | after +p |
|---|---|---|---|---|
| Mercury | +65.871 | +65.871 | **−1298.957** | **+18.805** |
| Venus   | +48.253 | +48.253 | **−1263.974** | **+53.788** |
| Mars    | +48.039 | +48.039 | **−1314.643** | **+3.119** |
| Jupiter | +360.780 | +360.780 | **−1321.602** | **−3.840** |
| Saturn  | −561.706 | −561.706 | −1054.584 | +263.178 |
| Sun     | +13.708 | +13.708 | −6.387 | +1311.375 |
| Moon    | +41.716 | +41.716 | +25.247 | +1343.009 |

### Reading the table

**At JD 2451545 precession is exactly zero**, so the "after" column is identical — the residual there (±50″ for the
inner planets, 360″ Jupiter, −562″ Saturn) is the analytical series' own documented error. The provider's own remarks
predict ~20″ Venus/Earth and 400–600″ Jupiter/Saturn, which matches this column.

**At JD 2461115, four of five planets collapse to 3–54″** once precession is applied. That is decisive: a
1300″-magnitude, sign-flipping, epoch-dependent residual became a tens-of-arcseconds residual by correcting a single
frame term.

**Sun and Moon get WORSE** (+1311″, +1343″). That is expected and is not evidence against the finding: those bodies are
*not* served by `IPlanetEphemeris`. `IEphemeris` documents **mean equinox of date** as its frame, so the Sun/Moon
series are already of-date and must **not** receive precession. Applying it to them is an over-correction — the correct
conclusion is that the two ports use different frames, which is exactly the bug.

**Saturn's 263″ after correction** is larger than the other planets and is consistent with the provider's own stated
Jupiter/Saturn element error (400–600″), not with a remaining frame problem.

## Why this happened

The two ports have **different documented frames**:
- `IEphemeris` (Sun/Moon): tropical, **mean equinox of date**
- `IPlanetEphemeris` (planets): **J2000 ecliptic**

A comparison harness that treats both as "tropical longitude" and subtracts is wrong for the planets by exactly the
precession amount. The harness had no way to notice, because both numbers are labelled "longitude in degrees".

## What this means for the blocking question

The architect's hypothesis — *"an epoch or frame mismatch of ~26 years produces an offset of the same order"* — is
**confirmed**, but the direction is the opposite of an epoch error: it is a **frame** error of 26 years' worth of
precession. The ~1300″ was **a measure of the measurement**, exactly as the ruling anticipated.

## What is NOT yet established (do not overstate)

1. **The corrected residuals are not a validated accuracy claim.** This slice normalises the frame; it does not
   re-run the corpus with precession applied, and it does not establish per-planet thresholds. Measured max after
   correction: Saturn 263″, Mercury/Venus ~19–54″, Mars 3.1″, Jupiter 3.8″.
2. **Sun/Moon need no change** — but the harness must stop comparing them in the same frame as the planets.
3. **Option 1 (analytical defect) is not eliminated.** It is now *isolable*: at J2000 the residual is the series' own
   error and can be validated against Horizons directly, per stage.

## Recommended next slice

Implement the frame normalisation in the comparison path — precess planet longitudes from J2000 to date before
comparing (via the existing `EclipticOfDate.PrecessionArcseconds`), and leave Sun/Moon untouched — then re-run and
record max/mean/RMS per planet. **No tolerance is changed and no numerics are written.**

---

*Sources: `PlanetEphemeris.cs` (IPlanetEphemeris remarks), `astronomy/MyVedicStar.Astronomy.Core/Reference/EclipticOfDate.cs`,
`horizons-reference.json` (rows + provenance), `CorpusEvaluation.cs` (comparison path). Architect ruling: issue #279 comment 7678443715.*