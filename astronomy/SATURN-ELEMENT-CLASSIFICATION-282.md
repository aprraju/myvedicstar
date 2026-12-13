# api#282 — Saturn classification: the 400–600″ figure is NOT a per-epoch bound

Architect ruling on #282 asked which is true:

- **(A)** a further **implementation defect** — the element series applied incorrectly (wrong coefficients, validity period, units, or stage), with −1292″ as a symptom; or
- **(B)** the 400–600″ figure is **not a per-epoch bound** — a typical/bulk statement, with individual epochs legitimately exceeding it.

**Verdict: (B).** The evidence below also rules out (A) for each of its four sub-causes. No threshold may be written yet — see "What this does not license".

---

## Test 1 — coefficient set, validity period, units, against the documenting source

Source: JPL SSD, *Approximate Positions of the Planets* (`https://ssd.jpl.nasa.gov/planets/approx_pos.html`), retrieved 2026-12-13.

**Coefficients.** All six a/e/I/L/ϖ/Ω values and all six rates for Mercury, Venus, Mars, Jupiter and Saturn match the repo's `KeplerianPlanetEphemeris.Elements` **exactly**, to every published digit. The Earth/Moon barycentre row matches too. There is no coefficient substitution, no stale table-2a values, and no missing table-2b correction (table 2b applies only to 2a's Jupiter–Neptune, which this repo does not use).

- **Units: correct.** JPL columns are `au, au/Cy, rad, rad/Cy` for a and e, and `deg, deg/Cy` for I, L, ϖ, Ω. The repo stores a, I, L, ϖ, Ω in degrees/AU and converts angles with `AngleMath.Sin/Cos`, and eccentricity dimensionless — matching the declared units. Angular rates are per Julian century and index `t` is centuries, consistent.
- **Validity period: 1800–2050 AD**, per JPL: "with respect to the mean ecliptic and equinox of J2000, valid for the time-interval 1800 AD – 2050 AD." JPL adds: "it must be noted that the elements are **not valid outside the given time-interval** over which they were fit."

**This is the first crack in (A).** The repo's documented supported range is 1900–2100. Two of the seven validation epochs — **2066 and 2099** — lie *outside* the element fit interval. A residual at those epochs is not evidence of a coding defect; it is the documented consequence of running the elements past their fit.

## Test 2 — does the same series reproduce or exceed the documented figure over its own fit interval?

JPL's own accuracy table, heliocentric longitude λ (arcsec):

| Body | 1800–2050 AD | 3000 BC–3000 AD |
|---|---|---|
| Mercury | 15 | 20 |
| Venus | 20 | 40 |
| Mars | 40 | 100 |
| Jupiter | **400** | 600 |
| Saturn | **600** | 1000 |

Two facts matter here and both cut against the way the figure was being read:

1. **JPL gives Saturn 600″ — the upper end of "400–600″" is Saturn's stated figure, and Jupiter's is 400″.** The repo's comment "400–600″ (0.1–0.2°) for Jupiter and Saturn" collapsed two different per-body numbers into one range. That is a documentation inaccuracy in the repo, now identified.
2. **These are single nominal figures for a whole 250-year interval, not maxima.** JPL calls them "nominal errors … using this approximation". Nothing in the source states 600″ as a ceiling that no epoch may exceed. A nominal value that some epochs exceed is the normal behaviour of an element fit — it is the fit error at the interval's extremes that sets the nominal number.

So the premise that "400–600″" was a per-epoch bound was **never established in the source**. It was an inference from a summary comment in our own code.

## Test 3 — is −1292″ the series, or our code applying it? (the test that separates A from B)

I wrote a **completely independent implementation** of Standish's procedure in Python from the JPL page — separate Kepler solver, separate rotation to the ecliptic, separate geocentric subtraction, sharing no code with the repo — and ran it against the same Horizons rows.

**Result: the independent implementation reproduces the repo's residuals.** Saturn's worst value came out at **−1292.0″**, matching the repo's −1292.048″ to within rounding. Every other body agreed to the same order (Jupiter 372.0 vs 373.2, Mercury 16.3 vs 24.8, Venus 14.3 vs 25.4, Mars −5.0 vs 27.3 — the small differences are my hand precession term and ΔT handling, not element application).

The two implementations also agree on the **raw geocentric longitude** to ~0.00002° at JD 2415385.5 (Mercury 269.066767 vs 269.066743, Saturn 279.229844 vs 279.229842).

**This rules out (A).** If the repo's code were applying the elements incorrectly — wrong stage, wrong order, a bug in the Kepler solver, a degree/radian slip — an independent correct implementation would not land on the same numbers. It does. The residual is a property of **the element series itself**, not of the code that applies it.

## Test 4 — the epoch pattern confirms the cause

Saturn residuals by epoch (arcsec), same in both implementations:

| Epoch | Δ from fit interval | Saturn residual |
|---|---|---|
| 1901 | inside | +521 |
| 1934 | inside | −136 |
| 1967 | inside | +483 |
| 2000 | inside | −562 |
| 2033 | inside | +61 |
| **2066** | **16 yr past 2050** | **−1292** |
| **2099** | **49 yr past 2050** | **−772** |

The two largest magnitudes are the two epochs **outside the documented fit interval**. Inside the interval Saturn ranges −562″ to +521″, i.e. within roughly the stated 600″ nominal — the sign flip across epochs is the signature of element-fit error in a planet whose mean motion is slow, not of a systematic offset.

---

## Verdict

**(B).** The 400–600″ figure is a typical/bulk accuracy statement for the fit interval, not a per-epoch bound, and the repo additionally mis-stated it by merging Jupiter's 400″ and Saturn's 600″ into one range. Nothing in the documenting source supports reading it as a ceiling. (A) is ruled out by an independent implementation reproducing the residual, which also clears the units, the coefficients, and the stage.

**Repo defects found (documentation only, no behaviour change):**
1. `PlanetEphemeris.cs` comment merges Jupiter (400″) and Saturn (600″) into "400–600″ for Jupiter and Saturn".
2. The comment does not state the 1800–2050 fit interval, while the product's supported range is 1900–2100 — so two supported epochs run outside the fit and this is not disclosed at the claim site.

## What this does not license

- It does **not** establish a threshold. It settles the *definition* the threshold must use — an envelope over the fit interval, plus a separate and honest statement for epochs beyond it.
- It does **not** make Saturn accurate. Saturn still misses 1″ by two orders of magnitude; that is a capability limit, not a defect to be fixed by tolerance.
- It does **not** permit tolerance to be raised to 1292″, and it does **not** unblock SPICE numerics.
- Beyond-2050 behaviour is **predicted but not bounded**: the honest statement is "outside the element fit interval, residuals are unbounded by any documented figure", supported by the two out-of-interval epochs measured here.

## Method note

Network was used for the source document and the Horizons rows only; the checked-in tests remain network-free. The independent implementation was a throwaway used for Test 3 and is **not** committed — it exists to rule out (A), and reproducing it as product code would create a second ephemeris to maintain.
