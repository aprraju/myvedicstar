# Yoga family classification — the owner ruling and its classical basis (api#325)

> **Record only.** Since 2026-12-24 the API no longer publishes yoga families, and the mapping below is no longer in code.

Owner decision (api#310, 2026-12-15): **do not classify a yoga as Raja merely because the closed
UI family enum lacks a better member.** Separate the yoga *family* from its astrological *nature*,
allow more than one family per yoga where the references justify it, and record the reference for
each classification. Underlying yoga *detection* logic is unchanged.

## Corrected mappings

| Rule code | Family | Basis |
|---|---|---|
| `kemadruma` | `arishta` | Kemadruma is an **affliction** (an Arishta yoga): the Moon unsupported by the 2nd/12th from it. It is not a raja yoga, and classifying it as one inflated raja coverage. `Brihat Parashara Hora Shastra`, Ch. "Yogas" / the Arishta-yoga group; standard reading in `Phaladeepika` Ch. 6 (Arishta yogas). |
| `chandra-mangala` | `dhana` | Chandra-Mangala is a **wealth-combination** (Dhana yoga): Moon with Mars. Classical dhana-yoga lists include the Moon–Mars conjunction. `Brihat Parashara Hora Shastra`, Dhana-yoga chapter; `Saravali`. |
| `budha-aditya` | `graha-samyoga` | Budha-Aditya is a **graha samyoga** (planetary conjunction, Sun with Mercury), the general combination class, not a dhana/raja claim in its own right. `Brihat Parashara Hora Shastra` (graha samyoga); `Phaladeepika` Ch. 6. |
| `gaja-kesari` | `gaja-kesari` | Jupiter in a kendra from the Moon; the classical Gaja-Kesari yoga. Unchanged. |
| `manglik` | `manglik` | Manglik (Kuja dosha) — Mars in a dosha house from the Lagna/Moon. Unchanged. |
| `kaal-sarp` | `kaal-sarp` | All seven grahas on one side of the Rahu–Ketu axis. Unchanged. |

The three unchanged codes keep the families they already had and are listed for completeness only.

## Rule Engine yogas (MVS-KB-0001)

Codes added when the yogas section started showing the MyVedicStar Rule Engine's verdicts
(`docs/kundali/rule-engine-yogas.md`). The single `family` must be a member of the shipped UI enum.

| Rule code | Family | Basis |
|---|---|---|
| `hamsa`, `malavya`, `ruchaka`, `bhadra`, `sasa` | `panch-mahapurusha` | The five Pancha Mahapurusha yogas (Brihat Samhita ch. 69, as cited by the release). |
| `sunapha`, `anapha`, `durudhara` | `dhana` | Lunar yogas of Brihat Jataka ch. 13. The text ties their results to self-earned wealth, ease of living and comfort, so they are filed under Dhana. |
| `adhi` | `raja` | Adhi yoga (Brihat Jataka ch. 13): the text gives leadership and authority as its result, which is a raja-yoga result, not a fallback. |

**Open (owner decision):** the four lunar yogas are really a *Chandra yoga* group. A `chandra` member
in the UI enum (and here) would classify them by their formation instead of by their results. That
needs a UI enum change first, shipped before Star sends the new value.


## Model shape

- `KundaliYogaAssessmentResponse.FamiliesOf(code)` is the classification of record and returns a
  **list**, never truncated to one member, so a yoga with two justified families carries both.
- The additive `families: string[]` on each assessment serialises that list.
- The single `family` field must stay a member of the closed UI enum the shipped `kundali-yogas.ts`
  accepts. `dhana` is already in it; `arishta` and `graha-samyoga` are not until **ui#181** widens
  the enum, so for those two codes the single field keeps a parseable enum member and `families`
  carries the corrected name. `family` is the compatibility shim; `families` is the truth.
- Coverage rows (`KundaliYogaFamilyResponse.OwnedFamilies()`) are derived from the rule catalogue
  (`KundaliYogaCatalogue.Codes`, Shared) rather than a hand-kept array, so a family with no rule
  cannot appear, and a catalogued code with no mapping throws rather than vanishing.

## Still open on api#325

- Engine-wide review of every other mapping and any families justified beyond these.
- Cache/persistence invalidation for previously served `raja` classifications.
- UI enum widening: **ui#181** (ui-developer).
