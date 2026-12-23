# Avakhada tables: Paya, Yunja, name syllable, favourable points, Ghatak

Rule set `avakhada-bphs-3` (section `GET api/v1/kundali/{profileId}/sections/avakhada`).

Printed almanacs and Avakahada software do not agree on these five tables. We do not publish a value as
"provisional". Each value carries a `convention` code naming the table it was read from. This file lists the sources
behind each code and the variants we did not choose. Tests in
`tests/MyVedicStar.Kundali.Tests.Unit/AvakhadaTablesTests.cs` pin every table cell by cell. Any change to a table needs
a rules-version bump.

The tables are traditional data. We restate only values, never a source's wording.

## Paya: `moon-house-from-lagna` (field `paya`)

The Moon's whole-sign house counted from the Lagna (1 = Lagna) in the rashi chart, not the Chalit:

| Houses | Paya |
|---|---|
| 1, 6, 11 | Gold (Swarna) |
| 2, 5, 9 | Silver (Rajata) |
| 3, 7, 10 | Copper (Tamra) |
| 4, 8, 12 | Iron (Loha) |

Every source we checked agrees on this table: Future Point's Hindi article on Paya (futurepointindia.com), Bhagwat
Darshan's "Kundli Paya vichar" (2025, which also says the Chalit is not used), Vastu Tapeshwar's "Paya vichar",
AnytimeAstro's Paya article and LivePanditji's Paya page. Paya needs the Lagna. When the ascendant is withheld, `paya`
is null and the section's `unsupported` list names `Paya` with the ascendant's reason.

## Paya by nakshatra: `nakshatra-3-3-12-9` (field `payaByNakshatra`)

| Nakshatras | Paya |
|---|---|
| Revati, Ashwini, Bharani | Gold |
| Krittika, Rohini, Mrigashira | Iron |
| Ardra to Anuradha (12) | Silver |
| Jyeshtha to Uttara Bhadrapada (9) | Copper |

Sources: Bhagwat Darshan (2025), which ignores the pada. Pragya Panchang's two worked Avakahada examples
(panchang.karmkandsikhen.in/avakhada-chakra) confirm the table: Krittika pada 4 and Mrigashira pada 4 are both Loha.

Variant not chosen: Future Point uses a 6/10/9/2 split. Gold is Ashwini to Mrigashira plus Revati, Silver is Ardra to
Swati, Copper is Vishakha to Shatabhisha, and Iron is Purva and Uttara Bhadrapada. That split contradicts the Pragya
Panchang examples.

## Yunja: `nakshatra-6-12-9` (field `yunja`)

| Nakshatras | Yunja |
|---|---|
| Revati to Mrigashira (6) | Purva (purva-bhaga) |
| Ardra to Anuradha (12) | Madhya |
| Jyeshtha to Uttara Bhadrapada (9) | Para (also printed as Antya) |

Checked against these examples:

- Pragya Panchang: Krittika and Mrigashira give purva-bhaga.
- OnlineJyotish's sample Vedic horoscope report: Uttara Bhadrapada gives Antya.
- An OnlineJyotish sample: Pushya gives Madhya.

Yunja and nakshatra-Paya share their boundaries at Ardra and Jyeshtha.

Variants not chosen: a plain 9/9/9 split from Ashwini, and a split by pada. We found both only in unsourced code, and
the Pushya example rules out the first.

## Name syllable (Namakshar): `avakahada-syllables` (field `namakshar`)

The Avakahada table has 108 syllables, 4 per nakshatra pada, as printed in Hindi Panchangs. Each syllable is given in
transliteration and in Devanagari, because the transliteration alone is ambiguous: Ta is टा in Purva Phalguni but ता in
Swati. All 108 Devanagari syllables are distinct.

Cross-checked against the Wikipedia "Nakshatra" pada table, Chanderprabha's nakshatra table (2016) and LivePanditji's
Avakahada page. Where they differ:

- **Purva Phalguni pada 1: Mo (मो).** Chanderprabha and the usual Panchang table give Mo. Wikipedia's "No" repeats
  Jyeshtha pada 1.
- **Shravana: Khi, Khu, Khe, Kho (खी खू खे खो).** This is the 27-nakshatra reading. Abhijit's Ju, Je, Jo, Kha are kept
  out. Variant: Ju, Je, Jo, Gha (LivePanditji, which folds Abhijit's syllables into Shravana).
- **Uttara Bhadrapada pada 4: Nya (ञ),** as in OnlineJyotish's Hindi lesson on Uttara Bhadrapada. Variants: Tra (त्र),
  Da, and ण.
- **Ardra pada 3: Nga (ङ). Hasta: Pu, Sha (ष), Na (ण), Tha (ठ). Purva Ashadha: Bhu, Dha (धा), Pha (फा), Dha (ढा).**

## Favourable points: `moon-sign-lord` (field `favourablePoints`)

We read every point from the Moon-sign (rashi) lord, the way per-rashi "lucky" tables are built:

| Lord | Day | Number | Colour | Gem | Direction | Deity |
|---|---|---|---|---|---|---|
| Sun | Sunday | 1 | Copper red | Ruby | East | Agni |
| Moon | Monday | 2 | White | Pearl | North-west | Varuna |
| Mars | Tuesday | 9 | Blood red | Red coral | South | Subrahmanya |
| Mercury | Wednesday | 5 | Green | Emerald | North | Vishnu |
| Jupiter | Thursday | 3 | Yellow | Yellow sapphire | North-east | Indra |
| Venus | Friday | 6 | Variegated | Diamond | South-east | Shachi |
| Saturn | Saturday | 8 | Black | Blue sapphire | West | Brahma |

Sources for each column:

- **Day:** the weekday each graha rules.
- **Colour and direction:** Brihat Jataka 2.5. The Narada Purana gives the same colour list. Variant: many almanacs
  print white for Venus.
- **Gem:** Phaladeepika 2.29. The Jupiter gem is pushparaga, translated as "topaz" and sold as yellow sapphire.
- **Deity:** BPHS 3.18 (Girish Chand Sharma's translation).
- **Number:** the planetary numbers of Indian numerology (Cheiro, *Book of Numbers*). This is the only column that
  does not come from a jyotisha text. Variant: Sun 1 and 4, Moon 2 and 7.
- **Metal:** not published. The BPHS graha-shanti list is a list of idol materials that includes non-metals (crystal,
  red sandalwood), and the "lucky metal" tables we found do not agree with each other.

## Ghatak (Ghata) chakra: `ghata-chakra` (field `ghatak`)

Each row is keyed by the Moon sign. `tithis` are the tithi numbers of the group within either paksha (Nanda 1-6-11,
Bhadra 2-7-12, Jaya 3-8-13, Rikta 4-9-14, Purna 5-10-15).

| Moon | Month | Tithi | Day | Nakshatra | Yoga | Karana | Prahara | Moon (m) | Moon (f) | Lagna same sex | Lagna opp. sex |
|---|---|---|---|---|---|---|---|---|---|---|---|
| Aries | Kartika | Nanda | Sun | Magha | Vishkambha | Bava | 1 | Aries | Aries | Aries | Libra |
| Taurus | Margashirsha | Purna | Sat | Hasta | Shukla | Shakuni | 4 | Virgo | Sagittarius | Taurus | Scorpio |
| Gemini | Ashadha | Bhadra | Mon | Swati | Parigha | Kaulava | 3 | Aquarius | Sagittarius | Cancer | Capricorn |
| Cancer | Pausha | Bhadra | Wed | Anuradha | Vyaghata | Naga | 1 | Leo | Pisces | Libra | Aries |
| Leo | Jyeshtha | Jaya | Sat | Mula | Dhriti | Bava | 1 | Capricorn | Scorpio | Capricorn | Cancer |
| Virgo | Bhadrapada | Purna | Sat | Shravana | Shukla | Kaulava | 1 | Gemini | Scorpio | Pisces | Virgo |
| Libra | Magha | Rikta | Thu | Shatabhisha | Shukla | Taitila | 4 | Sagittarius | Pisces | Virgo | Pisces |
| Scorpio | Ashwina | Nanda | Fri | Revati | Vyatipata | Gara | 1 | Taurus | Sagittarius | Scorpio | Taurus |
| Sagittarius | Shravana | Jaya | Fri | Bharani | Vajra | Taitila | 1 | Pisces | Virgo | Sagittarius | Gemini |
| Capricorn | Vaishakha | Rikta | Tue | Rohini | Vaidhriti | Shakuni | 4 | Leo | Scorpio | Aquarius | Leo |
| Aquarius | Chaitra | Jaya | Thu | Ardra | Ganda | Kimstughna | 3 | Sagittarius | Gemini | Gemini | Sagittarius |
| Pisces | Phalguna | Purna | Fri | Ashlesha | Vajra | Chatushpada | 4 | Aquarius | Aquarius | Leo | Aquarius |

Sources:

- **Month to male/female ghata Chandra:** the table Sharatchandra Chattopadhyay prints in *Antim Parichay*, quoting
  Shridhar Shivlal. We read it in the transcription on Sanjay Prabhakaran's blog "Jyotish Notes and Thoughts" (post
  "ghātak chakra references", October 2013). We checked it row by row against:
  - AstroVachmi's Ghat Chakra table, which agrees on every column it has, including both ghata Chandra columns given as
    house counts;
  - Sanjay Prabhakaran's 2025 "Ghaata Chakra" table;
  - the Pisces row of OnlineJyotish's sample report.
- **Lagna, same sex and opposite sex:** Sanjay Rath's Ghatak chakra, as given in the same 2013 post. Its Moon column
  agrees with the male ghata Chandra above in all twelve rows. This column has only that one published source; we found
  no conflicting table.

Choices where the sources differ:

- **Prahara for Cancer, Leo and Virgo is 1.** AstroVachmi and the 2025 table give 1. The *Antim Parichay*
  transcription reads 5.
- **Pisces prahara is 4.** Three sources give 4. The 2025 table reads 6.
- **Taurus and Virgo yoga is Shukla.** *Antim Parichay* and AstroVachmi give Shukla. The 2025 table reads Sukarma for
  Taurus and Shubha for Virgo.
- **Gemini karana is Kaulava, and Aquarius karana is Kimstughna.** Two sources give these. The 2025 table reads
  Chatushpada and Vanija.
- We rejected a further table (mymandir.in, 2026). It disagrees with all of the above for Sagittarius through Pisces,
  and it gives Bhadra the tithis 3-8-13.
