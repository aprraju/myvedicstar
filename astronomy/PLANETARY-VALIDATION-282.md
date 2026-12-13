# api#282 — per-planet validation across the 1900–2100 epoch grid

Generated from the measured samples by `PlanetaryValidationHarness`; **not** hand-maintained. Regenerate by running
`PlanetaryValidationTests`.

## Caveat that must travel with these numbers

**Seven epochs is a small sample. The 95th percentile below is a DESCRIPTION, not a statistic.** It is reported because
the architect asked for it; it must not be read as a distribution, and there is no confidence interval behind it.

## Grid

1901-01-01, 1934-06-15, 1967-01-01, **2000-01-01 (J2000 control)**, 2033-06-15, 2066-01-01, 2099-12-31 — ~33-year
spacing across the supported range, with one epoch just inside each edge.

**Planets only.** Mercury–Saturn. Sun, Moon and Mean Node are mean-equinox-of-*date* and are deliberately absent: sharing
a table with J2000-frame planets is the api#279 defect.

## Results (arcsec)

| Planet | n | max | mean | RMS | p95 | J2000 control |
|---|---|---|---|---|---|---|
| Jupiter | 7 | 373.221 | 225.604 | 256.312 | 373.221 | 360.780 |
| Mars | 7 | 48.039 | 25.596 | 29.636 | 48.039 | 48.039 |
| Mercury | 7 | 66.375 | 32.842 | 41.768 | 66.375 | 65.871 |
| Saturn | 7 | 1292.048 | 546.791 | 666.306 | 1292.048 | −561.706 |
| Venus | 7 | 70.572 | 31.067 | 36.717 | 70.572 | 48.253 |

**Owner target is 1″ for planets. No planet meets it at any epoch.** The achieved envelope above is a documented
capability limit, not a new budget.

## What the per-epoch residuals show

Computed with the frame normalisation applied (planets precessed J2000 → date via the same
`EclipticOfDate.PrecessionArcseconds` the reference generator uses).

- **Inner planets (Mercury, Venus, Mars): tens of arcseconds, no epoch trend.** Mars swings −32″ to +48″; Mercury 2.5″ to
  66″; Venus 10″ to 71″. This is consistent with the provider's documented ~20″/40″ element error plus the omission of
  aberration — it does not grow with epoch, so it is not a residual frame problem.
- **Outer planets (Jupiter, Saturn): hundreds of arcseconds, sign-flipping.** Jupiter ranges −334″ to +373″; Saturn
  −1292″ to +61″. That is the signature of an **element-fit limitation**, not a systematic offset: a frame error would
  drift monotonically, and this does not.
- **Saturn is the worst body** at −1292″ (2066). The provider's own remarks document 400–600″ for Jupiter/Saturn; the
  achieved spread exceeds that, which is noted rather than explained away.

## Classification against the story's hypothesis

The story expected Jupiter/Saturn to be a **model limitation to document** rather than an implementation defect. The
evidence supports the *classification* — the residual is oscillatory, not drifting, which is what an approximate Keplerian
element fit produces — but it does **not** confirm the stated magnitude: Saturn exceeds the documented 400–600″ at two of
seven epochs.

**Open question for the architect:** whether exceeding the documented element error at individual epochs is itself an
implementation defect, or whether the "400–600″" figure should be restated as a per-epoch bound. This sweep does not
answer that, and does not assume it.

## Not done

- No per-planet threshold established (architect's decision).
- Per-stage isolation (heliocentric geometric → geocentric → light-time → aberration → precession → nutation → sidereal,
  one at a time) is **not** in this slice: the harness measures the composed end-to-end residual.
- No SPICE numerics.
- No tolerance changed anywhere.
