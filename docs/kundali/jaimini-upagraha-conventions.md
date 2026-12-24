# Jaimini points and upagrahas: conventions

Endpoints: `GET api/v1/kundali/{profileId}/sections/jaimini` and `.../sections/upagrahas`. Both need an exact birth
time and all nine published grahas; otherwise they return `availability: unsupported` with a reason.

The rule statements both sections return (`padaRules`, `rules`) and the Sthira karaka notes state the rule only.
They name no book, author, chapter or verse; the references below are for engineers and are never published.

## Jaimini (`Calculation/Jaimini.cs`)

- **Atmakaraka**: taken from the Karakas section's own ranking (`JaiminiKarakas.Chara`, BPHS 32) under the scheme the
  reader picks: `?scheme=bphs-7` (default, Sun to Saturn) or `bphs-8` (Rahu added, counted as 30° minus his degrees).
  The UI sends the scheme chosen in the Karakas section, so the Karakamsa can never disagree with the karaka table.
  An unknown scheme returns 400.
- **Karakamsa**: the navamsa sign of the Atmakaraka (Upadesa Sutras 1.2.1; BPHS ch. 33).
- **Karakamsa chart**: Rashi placements with the Karakamsa as the first house. **Swamsa chart**: Navamsa placements
  with the Karakamsa as the first house.
- **Arudha padas** (BPHS ch. 29, vv. 2-4, Parashari school): count from the house to its lord, then as many again from
  the lord. If the result is the house itself, the pada is the 10th from it. If it is the 7th from the house, the pada
  is the 4th from the house. A12 is the Upapada (UL).
- **Scorpio and Aquarius**: the lord follows K. N. Rao's Chara dasha rules (`CharaDasha.LordOf`):
  - If one co-lord sits in the sign, the other co-lord is used.
  - If both are outside the sign, the stronger one is used: more planets conjoined, then exalted, then further
    advanced in its sign.
  - If both are inside the sign, the sign itself is used, which then takes the 10th-house exception.

## Upagrahas (`Calculation/Upagrahas.cs`)

- **Sun-based** (BPHS 3.61-65):
  - Dhuma = Sun + 133°20′.
  - Vyatipata = 360° − Dhuma.
  - Parivesha = Vyatipata + 180°.
  - Indrachapa = 360° − Parivesha.
  - Upaketu = Indrachapa + 16°40′.
  - Check: Upaketu always equals Sun − 30°. The tests assert this.
- **Gulika**: the ascendant at the **start** of Saturn's part of the birth day or night.
  - The day runs from sunrise to sunset and the night from sunset to the next sunrise. Each is split into 8 equal parts.
  - By day, the parts are ruled in weekday order starting from the day's own lord.
  - By night, they start from the lord of the 5th weekday from the day's lord.
  - The 8th part has no lord.
  - Some authors use the middle or the end of Saturn's part instead. We use the start, as most almanacs do.
- **Mandi** (BPHS 3.70-73): the ascendant at a fixed ghati, with the 30 ghatis scaled to the actual day or night length.

  | Weekday | Day birth: ghatis after sunrise | Night birth: ghatis after sunset |
  |---|---|---|
  | Sunday | 26 | 10 |
  | Monday | 22 | 6 |
  | Tuesday | 18 | 2 |
  | Wednesday | 14 | 26 |
  | Thursday | 10 | 22 |
  | Friday | 6 | 18 |
  | Saturday | 2 | 14 |

- **Weekday and sunrise**:
  - The weekday is the Vedic day's (sunrise to sunrise).
  - Sunrise is taken at the disc centre without refraction, as for Shadbala.
- **Ascendants**: sidereal (Lahiri), under the same latitude gate as the natal ascendant.
  - Outside that gate, or where the Sun does not rise or set, Gulika and Mandi are withheld and `timeBasedReason`
    gives the reason.
  - The five Sun-based points are still published.

## Validation

`tests/MyVedicStar.Kundali.Tests.Unit/JaiminiUpagrahaTests.cs` covers:
- Karaka ranking, Karakamsa, each pada rule (both exceptions, both dual-lord signs) and the BPHS upagraha arithmetic,
  all on hand-worked synthetic charts.
- Gulika on a Saturday day birth, which must sit at the rising Sun.
- Mandi two ghatis later.

`UiSchemaJaiminiTests` runs both payloads through the UI's zod schemas.
