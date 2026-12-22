# Varshaphal year lord, Chara dasha and Kaal Sarp: conventions

This page records the rule variants these three features use, where each rule comes from, and how the tests check it.
The code is in `src/MyVedicStar.Kundali.Calculation` (`Tajika.cs`, `CharaDasha.cs`, `Yogas.cs`). It is pure: no I/O and no cache.

## 1. Lord of the year (Varsheshwara), Tajika Neelakanthi

Source: K. S. Charak, *A Textbook of Varshaphala* (UMA Publications, 3rd ed.), which sets out Tajika Neelakanthi.
Chapter I covers aspects, chapter VI Pancha-vargiya bala, chapter VII the year lord and chapter X Ithasala.

| Rule | Convention |
|---|---|
| Office-bearers | Muntha pati, Janma lagna pati, Varsha lagna pati, Tri-rashi pati (table VII-1, by Varsha lagna sign and day/night) and Dina-ratri pati (lord of the Sun's sign by day, of the Moon's sign by night). One graha may hold several offices. |
| Day / night | Day when the Sun is above the horizon. On the ecliptic that means the Sun lies between the descendant and the ascendant, measured forward (houses 7-12 by degree). The geometric centre is used with no refraction. Exact sunrise counts as day and exact sunset as night. |
| Tajika aspect | By whole sign: the 1st, 3rd, 4th, 5th, 7th, 9th, 10th and 11th signs are aspected; the 2nd, 6th, 8th and 12th are not. Friendly and inimical aspects count alike when choosing the year lord. Deeptamsha orbs are used only for Ithasala. |
| Relationship | By position in the annual chart: 3/5/9/11 apart is friend, 1/4/7/10 is enemy, 2/6/8/12 is neutral (table VI-2). |
| Pancha-vargiya bala | Kshetra 30, Uchcha 20, Hadda 15, Tajika Drekkana 10, Navamsa 5. Outside its own varga a graha gets ¾ of the value with a friend, ½ with a neutral and ¼ with an enemy (table VI-3). Uchcha bala is the arc from the debilitation point divided by 9. Vishwa bala (VB) is the sum divided by 4. Values are decimal; Charak truncates sexagesimal sub-units, so his figures can be up to 0.005 lower. |
| Hadda | Table VI-4, the Egyptian terms. The Sun and Moon own none, and each row sums to 30°. |
| Tajika Drekkana | Table VI-6, the Chaldean order from Mars at Aries 0°. This is not the Parashari drekkana. |
| Selection | (1) If every office-bearer is below 5 VB, the Muntha lord takes the year (4(b)). (2) Only office-bearers that aspect the Varsha lagna qualify; if none does, the Muntha lord (4(a)). (3) The strongest qualifier wins, comparing VB to 3 decimals. On equal VB the one holding more portfolios wins; if that is also equal, the Muntha lord (rule 3, 4(c)). |
| Moon | The Moon is passed over unless one of two cases holds: (a) Cancer rises with the Moon in it and the Moon is the strongest office-bearer; or (b) the Moon is the strongest, aspects the lagna, the return is by night and the Moon is the Tri-rashi pati. When passed over, the next qualifying office-bearer takes the year. If there is none, the year goes to the strongest graha in Vartamana Ithasala with the Moon: mutual aspect, the Moon behind in degrees within its sign, and the gap no more than the mean of the two Deeptamshas (table X-1). Failing that, it goes to the lord of the Moon's sign. Rashyanta Ithasala is not applied. |
| Not used | The minority fallbacks in Charak's item 5 (Varsha lagna lord, or Dina-ratri pati). |

The year lord is published only when the natal ascendant, the annual ascendant and all seven grahas at the return are published. Otherwise it is withheld as `unvalidated-reference`. On the wire it is the value of `varshaphal/annual/year-lord` (for example `Sun`).

Validation, in `TajikaYearLordTests` and the host test `KundaliTajikaCharaCompositionTests`:

- Charak's Example Chart (annual chart of 20 Aug 1984, Bombay). Table VI-10 VB is reproduced for all seven grahas to Charak's printed precision, along with each Hadda and Drekkana lord and the Sun's components. The year lord is the Sun.
- The engine finds the Sun from the native's birth data alone (20 Aug 1944, 07:11 IST, Bombay). Its return falls within 20 minutes of Charak's 13:17:29 IST.
- Charak Chart VII-1 (16 Nov 1989). The Moon is strongest (12.471) but is passed over. Mercury (10.821) does not aspect the lagna, so Venus takes the year.

## 2. Chara dasha (Jaimini), K. N. Rao

Source: K. N. Rao, *Predicting through Jaimini's Chara Dasha*, as taught in T. K. Bhowmik's "Chara Dasha Lesson 1", which reprints Rao's sub-period table. Rao's own published Indira Gandhi dates are in Journal of Astrology, "Jaimini Chara Dasha - Indira Gandhi".

- **Start:** the first period is the full Lagna-sign period, starting at birth. There is no balance.
- **Direction:** direct when the 9th sign from the Lagna is odd-footed (Aries, Taurus, Gemini, Libra, Scorpio, Sagittarius), reverse otherwise.
- **Length:** count from the sign to its lord's sign, inclusive, then subtract 1. Count forward for odd-footed signs and backward for even-footed ones. A lord in its own sign gives 12.
- **No exaltation or debilitation adjustment.** Rao ignores Parashara's ±1 year. P. V. R. Narasimha Rao's 2005 SJC list post says so, Jagannatha Hora's "KN Rao's Chara dasa" option does the same, and the lesson's own table keeps exalted Saturn's Capricorn at 3 and exalted Venus's Libra at 5.
- **Scorpio (Mars/Ketu) and Aquarius (Saturn/Rahu):**
  - Both lords in the sign gives 12.
  - If one is in the sign, count to the other.
  - Otherwise the stronger lord is used, decided in this order: more grahas conjoined, then exalted, then further advanced within its sign, then the classical lord. Node exaltation follows `PlanetaryDignity` (Rahu Gemini, Ketu Sagittarius).
- **Second cycle:** each period is 12 minus its first-cycle length, 144 years in all. Zero-length periods are skipped.
- **Antardashas:** 12 equal parts. They start from the sign after the mahadasha sign and end with the mahadasha sign itself. Their direction comes from the 9th-sign rule applied to the mahadasha sign. Pratyantardashas are not produced.
- **Year:** 365.25 days, the same as Vimshottari and Yogini.

Chara is published only when the ascendant and all nine grahas are published. Otherwise it is withheld as `unvalidated-reference`.

Validation in `CharaDashaRaoTests`:

- The lesson's 12-row table for 22 Mar 2013, 12:00, New Delhi is reproduced exactly.
- Rao's dates for Indira Gandhi are reproduced: Aries 1935-1939, Pisces 1939-1949, Virgo running in 1980, Leo 1983-1992. Getting these needs Mars, not Ketu, as Scorpio's lord. The Pisces antardashas also match (Aries from Nov 1939, Libra to Sep 1945, Scorpio to Jul 1946).

## 3. Kaal Sarp by degree (`yogas-classical-3`)

All seven classical grahas must lie strictly on one side of the Rahu-Ketu axis, judged by longitude:

- Each graha's arc forward from Rahu must lie entirely within (0, arc to Ketu) or entirely within (arc to Ketu, 360).
- A graha exactly on a node breaks the hemming.
- Both hemispheres count as Kaal Sarp, and the supporting text names which one.
- Without all nine longitudes the yoga is indeterminate; it is never decided by sign instead.

The rule-set version moved from `yogas-classical-2` to `yogas-classical-3`. That version is part of the Kundali cache identity, so verdicts cached under the old sign-based rule are not served again. The tests are in `KaalSarpByDegreeTests`.
