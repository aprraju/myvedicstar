# SPICE planetary residuals — first run (api#282)

Date: 2026-12-13. Host: raju-PowerEdge-R710. Kernel path: **injected** (see below).

## Environment — recorded because the numbers depend on it

```
CSPICE:   /tmp/spice-provision/spice/libcspice.so  (CSPICE_N0067)
Kernel:   /tmp/spice-provision/spice/de440.bsp      (~120 MB)
env:      LD_LIBRARY_PATH=/tmp/spice-provision/spice
          MVS_SPICE_KERNEL_PATH=/tmp/spice-provision/spice/de440.bsp
```

**The kernel path was injected, not `/var/spice`**, because `/var/spice` is not writable without sudo.
A run using the production mount may differ; the numbers below are reproducible only with the same kernel file.

## Kernel limitation found (not a code defect)

The ~120 MB `de440.bsp` that `provision-spice.sh` fetches is **not** the full ~3.2 GB DE440. **It omits Mars.**
Calling Mars aborts the CSPICE process with `SPICE(SPKINSUFFDATA)`. Confirmed per-body in isolated processes:
Mercury, Venus, Jupiter, Saturn answer; **Mars does not**.

Consequence: 4 of 5 planets are compared. Mars is excluded by declaration, and the exclusion is printed with the
results so the sample size is never silently reduced.

## Residuals (arcseconds, engine minus Horizons DE441)

| Planet | n | max | mean | RMS | p95 | J2000 control | 1″ gate |
|---|---|---|---|---|---|---|---|
| Jupiter | 7 | 16.934 | 11.086 | 11.936 | 16.934 | 13.997 | **FAIL** |
| Mercury | 7 | 16.864 | 10.634 | 11.500 | 16.864 | 14.314 | **FAIL** |
| Saturn | 7 | 17.419 | 11.392 | 12.224 | 17.419 | 14.012 | **FAIL** |
| Venus | 7 | 16.982 | 10.709 | 11.498 | 16.982 | 14.227 | **FAIL** |
| Mars | — | — | — | — | — | — | not computed (kernel omits Mars) |

## What this says — using the conventions doc's diagnostic table

The table says: **1300″ = frame, tens of arcsec = abcorr, single-digit arcsec that does not improve with a
kernel swap = numerics.**

These are **~10–17″ with a non-zero J2000 column (13.997–14.314″)**. Two facts follow:

1. **It is not the frame.** A J2000-vs-ecliptic-of-date mismatch would be ~0 at J2000 by construction. The J2000
   column is 14″, so the frame is right.
2. **The J2000 residual is the series' own error at zero precession** — and it is uniform across planets, which is
   the signature of a **common correction term being absent**, not four independent model errors.

The measured aberration for the Sun on this setup is ~22.6″ (`LT+S` vs `NONE` at 1901). That is the same order
as the residuals. The leading hypothesis is therefore a **convention/correction gap**, not numerics:

- `abcorr='LT+S'` applies stellar aberration (the 20.5″ κ term) but **not the elliptic aberration** of Earth's
  orbital velocity, which Horizons `ObsEcLon` also includes.
- Horizons OBSERVER tables are geocentric and apparent; if its apparent definition includes the elliptic term and
  ours does not, a uniform few-to-20″ offset is exactly what remains.

**This is a hypothesis, not a conclusion.** It must be tested before any number is called final: compare
`abcorr='LT+S'` against Horizons with the elliptic term either matched or explicitly switched off, and see
whether the J2000 column collapses toward zero.

## What is NOT claimed

- **The 1″ target is not met.** All four measured planets fail, at 10–17×.
- **No claim that SPICE is wrong.** The J2000 column being non-zero *and uniform* is more consistent with a
  shared missing correction than with four bad numerics, but that is argued from the signature, not measured.
- **Mars is unmeasured**, not passing.

## Next step

Establish whether Horizons' apparent longitude includes elliptic aberration, and if so apply it (or compare
against a Horizons quantity that matches `LT+S` exactly). The conventions doc §5 should then record the
resolution so the next reader does not re-derive it.
