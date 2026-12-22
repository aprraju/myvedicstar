# Shadbala threshold basis — owner-confirmed (api#116)

**Status: the required-rupas table IS owner-confirmed, 2026-11-22.** It ships as versioned config
(`Shadbala.RulesVersion` was `"shadbala-classical-owner-confirmed-1"` at confirmation and is now
`"shadbala-classical-owner-confirmed-3"`: -2 when all six components were implemented, -3 when Saturn's 3rd-house drishti
in Drik Bala was corrected to BPHS 26.10 — see below). The values
did not change when they were confirmed; what changed is the recorded decision and the rules version.

> This file previously read "owner-pending". The history below is kept because it explains why the confirmation gate has
> the shape it does.

## The values, as they stand today

| Planet | Required rupas |
|---|---|
| Sun | 5.0 |
| Moon | 6.0 |
| Mars | 5.0 |
| Mercury | 7.0 |
| Jupiter | 6.5 |
| Venus | 5.5 |
| Saturn | 5.0 |

Pinned by `ShadbalaThresholdBasisTests.Every_published_threshold_is_pinned_at_its_current_unconfirmed_value`, so a
change to any of them is a visible diff rather than a silent redefinition.

Each value carries **its own** ownership rather than one table-level flag, because a correction may settle one planet
and leave the other six open — a single bit would force the first confirmation to be a false statement about the rest,
and would make a partial correction impossible to express.

## Why this was safe while unconfirmed, and what changed

Shadbala used to report `complete: false` for every planet: Kala and Chesta were withheld rather than approximated. A partial total **understates** strength, so a
planet that looks short of its threshold may simply be missing two components. Four independent signals say so —
section `complete`, per-planet `isComplete`, per-planet `componentsWithheld`, and
`componentsInTotal`/`componentsExcludedFromTotal`. No user can obtain a confirmed-looking answer.

**Now that Kala and Chesta are implemented and `complete` can be `true`, that is no longer true.** The ratio moves from
visibly provisional to apparently authoritative — and it would be authoritative against a number nobody approved. That
is why the threshold was confirmed before completeness became reachable, rather than after.

## The gate today

The gate asserts two premises explicitly, because a single disjunction over the live state would now pass on the
"confirmed" branch and never evaluate the other:

1. **Unconfirmed basis + a complete result must fail.** Driven by a synthetic unconfirmed state, so the branch is still
   exercised.
2. **Confirmed basis + a complete result is permitted.** This is the state the product is now in.

The gate is **kept, not retired**. A confirmation is reversible: a withdrawn or corrected value returns the product to
an unconfirmed basis, and retiring the gate would mean nobody notices. `ThresholdBasis.BlockingMessage` is likewise kept
and unit-tested directly against a synthetic unconfirmed state, so it cannot rot while it is unreachable.

## What "resolved" required (done 2026-11-22)



1. ✅ The owner confirmed the values verbatim: Sun 5, Moon 6, Mars 5, Mercury 7, Jupiter 6.5, Venus 5.5, Saturn 5. The
   numbers did not change.
2. ✅ `Shadbala.RulesVersion` moved to `shadbala-classical-owner-confirmed-1`; the old string stays citable in the
   commit history and is named in `RulesVersion`'s remarks.
3. ✅ `Shadbala.ThresholdBasis` records `IsOwnerConfirmed: true`, `Status: owner-confirmed`, and `DecidedOn: 2026-11-22`
   per threshold.
4. ✅ The gate is kept and both branches are exercised.

**What this confirmation does NOT settle:** the tolerance budget in **#144** (a separate decision).

**Recorded discrepancy, not acted on:** BPHS 27.32–36 (Santhanam) gives the Sun's requirement as 390 virupas = 6.5
rupas; the confirmed table says 5. The other six agree with BPHS. The table is the owner's decision and is unchanged; the
difference is flagged here for the owner.

## All six components (rules version `-2`)

Every classical component of BPHS ch. 27 is now computed. `complete` is `true` for a chart with a published ascendant,
an exact birth time, a sunrise and sunset at the birth place, and no planetary war; otherwise exactly what is missing is
withheld with a reason (`unsupported` on the section, `componentsWithheld` per planet). Conventions, where authorities
differ (BPHS, standard B.V. Raman *Graha and Bhava Balas* convention):

| Component | Rule (BPHS ch. 27) | Convention chosen |
|---|---|---|
| Sthana | Uchcha, Saptavargaja, Ojayugma, Kendradi, Drekkana (vv. 1–6) | Raman's Saptavargaja virupas; moolatrikona by degree range, rasi only; Kendradi by whole sign from the ascendant |
| Dig | arc from the powerless cusp / 3, folded above 180° (v. 7) | Equal houses from the ascendant degree (the product's frame); the books use Sripati — the rule accepts a midheaven and reproduces them |
| Kala | Natonnata, Paksha, Tribhaga, Abda, Masa, Vara, Hora, Ayana (vv. 8–17) | Apparent hour angle of the Sun; BPHS Creation ahargana for the year/month/day lords; 60-minute horas from sunrise; parama kranti 24° |
| Yuddha | planetary war (v. 20) | **Withheld** for the two planets at war (within 1°): the victor needs planetary latitudes the engine does not publish |
| Chesta | Seeghra kendra (vv. 24–25); Sun = Ayana, Moon = Paksha (v. 18) | Mean longitudes from Meeus Table 31.A instead of Surya Siddhanta tables |
| Naisargika | fixed | unchanged |
| Drik | quarter of benefic minus malefic drishti | Degree-based drishti with special aspects; a signed quarter for every planet (confirmed by Raman's figures) |

Bhava Bala (vv. 26–29) is Bhavadhipati (the lord's Shadbala) + Bhava Dig (BPHS sign groups) + Bhava Drishti (a quarter
of each aspect; Jupiter's and Mercury's in full). A house whose lord is incomplete is withheld, never partially summed.
The 27.30–31 occupation and day/night additions are not applied.

Validation: `ShadbalaPublishedExampleTests` reproduces B.V. Raman's standard chart and V.P. Jain's example component by
component, with each tolerance and its explained residual stated in the test.

## Ownership

- **api#116** — this item: threshold basis.
- **#144** — the tolerance decision, same owner, related but distinct.

Where the numbers came from is recorded in `Shadbala.RequiredRupas` and the class remarks; the numbers are classical
required rupas, transcribed as engine config. The question this file leaves open is not where they came from but
whether they are the values the product should ship.
