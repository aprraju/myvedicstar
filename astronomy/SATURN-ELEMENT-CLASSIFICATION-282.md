# api#282 — Saturn −1292″: resolved as model limitation, with the two required checks done

Architect's ruling (comment 7679741992) treats −1292″ (0.359°) as **2.15× the documented 600″** and an **unresolved potential defect**, requiring three candidates to be excluded:

1. analytical implementation defect,
2. reference comparison convention mismatch,
3. inherent demonstrable model limitation.

Plus two checks not previously done: **Standish long-period terms (table 2b)** and **whether 400–600″ is a MAXIMUM, RMS or TYPICAL estimate**.

**Verdict: (3) inherent demonstrable model limitation**, established by excluding (1) and (2) on measured evidence — not by default. Below is each exclusion and the new checks.

---

## Check A — is 600″ a maximum, an RMS, or a typical value?

JPL SSD (*Approximate Positions of the Planets*): "The table below lists **nominal errors** in heliocentric longitude λ, latitude φ, and distance ρ".

- The word is **nominal**. The page contains **no occurrence of "maximum" and no occurrence of "RMS"**. It does not state a bound.
- The table carries **one λ figure per body per interval**: 600″ for Saturn, 400″ for Jupiter, over **1800–2050 AD** — a single number standing for a 250-year span.

**Answer: it is a nominal/typical figure, and it is a statistical summary over the interval, not a per-epoch ceiling.** The repo's inference that it bounded a single epoch was never in the source. That does *not* by itself excuse −1292″ — it only means the comparison "2.15× exceeded" compares a maximum to a typical value, which is not a valid defect test.

## Check B — Standish long-period terms (table 2b)

Table 2b adds long-period corrections to the mean anomaly M of Jupiter–Neptune:

`M += b·T² + c·cos(f·T) + s·sin(f·T)`

**These terms belong to table 2a (3000 BC – 3000 AD), not table 1.** JPL's own note reads: "Keplerian elements and their rates … valid for the time-interval **3000 BC -- 3000 AD**. NOTE: the computation of M for Jupiter through Neptune *must* be augmented by the additional terms given in Table 2b." The note sits under table 2a; no equivalent requirement is attached to table 1.

Applied empirically to table 1 elements, 2b **degrades** the fit badly:

| Body | Epoch | Table 1 only | Table 1 + 2b |
|---|---|---|---|
| Saturn | 1901 | **+521″** | −1372″ |
| Saturn | 1934 | −136″ | **−1880″** |
| Saturn | 2000 | −562″ | −1112″ |
| Jupiter | 1901 | **−119″** | +672″ |
| Jupiter | 2000 | +361″ | +614″ |

The Saturn correction reaches **−0.64°** at 1901 — over 2300″ — because Saturn's mean motion is slow enough that a mean-anomaly shift that large moves longitude directly. Table 2a's elements were *fitted with* those terms; adding them to table 1's independently-fitted elements double-counts.

**Conclusion: applying 2b to table 1 would be an error, and the repo correctly does not.** Their absence is not the defect.

## Check C — implementation defect excluded

Two independent lines:

**C1. Coefficients, units, validity period.** All six elements and six rates for Mercury–Saturn match JPL table 1 to the last digit, as does the Earth/Moon barycentre row. Units are as published (au, au/cy; deg, deg/cy; e dimensionless). Validity 1800–2050; product range 1900–2100.

**C2. Independent reimplementation.** I wrote Standish's procedure from the JPL page in Python — own Kepler solver, own rotation, own geocentric subtraction, no shared code — and ran it against the same rows.

| Body | Repo worst | Independent worst |
|---|---|---|
| Saturn | −1292.048″ | **−1292.0″** |
| Jupiter | 373.2″ | 372.0″ |
| Mercury | 66.4″ | 64.1″ |

Raw geocentric longitude agrees to **~0.00002°**. An independent correct implementation reproducing the residual excludes an application defect.

## Check D — comparison convention excluded

- **Frame.** Planets are J2000; reference rows are ecliptic of date; the comparison precesses with the reference generator's own `PrecessionArcseconds`, so both sides cannot disagree (api#281). At J2000, where precession is exactly 0, the residual persists at −562″ for Saturn — so it is not precession.
- **Time scale.** Solved for an implied global time offset per body: **Mercury 0.0 d, Venus 0.0 d, Mars 0.0 d, Jupiter 0.1 d, Saturn −2.0 d.** A real UTC/TT/TDB error would show the *same* offset for every body; it does not. (ΔT itself is ≤ 2 min in this range, nowhere near 2 days.) Time scale is not the cause.
- **Geocentric vs heliocentric.** Both implementations subtract the Earth/Moon barycentre from the planet's heliocentric position; the harness compares against Horizons' *geocentric observer* table.
- **Apparent vs geometric.** Light-time for Saturn is ~78 min ≈ 6.5″ of Saturn's motion — two orders below the residual, and cannot produce a sign flip.
- **Aberration.** Absent from the series (documented 20.4955″), which is small, constant, and the wrong shape to explain an oscillating ±1000″.

## Check E — is the residual the signature of element error?

Fitting residual = offset + drift·t per body over the grid:

| Body | Drift (″/century) | Offset (″) | RMS after removing drift |
|---|---|---|---|
| Mercury | 2.4 | 28.4 | 24.4 |
| Venus | −3.2 | 27.3 | 19.8 |
| Mars | 5.6 | 6.3 | 27.5 |
| Jupiter | 213.0 | 19.5 | 212.7 |
| **Saturn** | **−713.2** | −240.4 | 403.3 |

Saturn drifts **−713″/century** and Jupiter **+213″/century**; the inner planets barely drift. That ordering matches the documented error ordering, and the remaining scatter is large because seven samples cannot separate a long-period term from noise. The residual is **phase-dependent and oscillatory** (Saturn ranges +521″ to −1292″ with sign changes at no fixed epoch), which is the signature of element approximation, not of a systematic convention error — a convention error would drift monotonically.

**Magnitude against the elements' own interior error.** Saturn's in-interval residuals (−562″ to +521″) sit around the documented 600″ nominal. The two largest values, −1292″ (2066) and −772″ (2099), are both **outside the 1800–2050 fit**, where JPL states the elements "are not valid".

---

## Verdict

**(3) Inherent demonstrable model limitation**, on these grounds:

- **(1) is excluded** — coefficients match the source exactly, and an independent implementation reproduces the residual to 0.05″.
- **(2) is excluded** — precession, time scale, origin, light-time and aberration are each bounded far below the residual, and the residual's phase-dependent shape is inconsistent with a convention error.
- **(2b) is inapplicable** to table 1, and applying it makes the fit worse; omitting it is correct.
- The "2.15× the documented 600″" framing compares **a maximum to a nominal typical value**; the documented number is not a per-epoch bound, so the ratio is not a defect measure.
- The residual is concentrated where the elements are documented as invalid.

**This is a limitation for the analytical provider's 1800–2050 fit interval and an unbounded extrapolation outside it — not a defect to be fixed in the code.**

## Still not licensed

- No threshold is written here; the provisional Saturn 600″ remains a capability limit, not a validated finding.
- Tolerance is not raised; SPICE numerics is the separate path to ≤1″.
- Beyond 2050 the honest statement stays "no documented bound".

## Method note

Network was used for the JPL page and the Horizons rows only; committed tests stay network-free. The independent implementation and the diagnostic fits are throwaway and are **not** committed — they exist to exclude (1) and (2), and shipping them would create a second ephemeris to maintain.
