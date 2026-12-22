# KP (Krishnamurti Paddhati) section - conventions and validation

Endpoints: `GET /api/v1/kundali/{profileId}/sections/kp` and
`GET /api/v1/kundali/kp/ruling-planets?latitude&longitude&tz[&at]`.

## Ayanamsa

Krishnamurti ayanamsa as Swiss Ephemeris defines it (`SE_SIDM_KRISHNAMURTI`, sweph.h mode 5): 22°21′50″
(360° − 337.636111°) at J1900, advanced by the general precession in longitude. Swiss Ephemeris (R. Hand) derives it from
K. S. Krishnamurti, *KP Reader I*, pp. 55-59, and states that it reproduces Krishnamurti's 1840-2000 table.

It is a mean ayanamsa, like the engine's Lahiri, so a published Lahiri longitude becomes a KP longitude by adding
(Lahiri − KP) at the birth instant (about +6′). Planet accuracy is therefore exactly the engine's.

Validated: `KpReferenceTests` - Swiss Ephemeris 3.02 `swetest -ay5` (true value minus the printed nutation) at
1900, 1950, 1975, 2000 and 2026, all within 2″.

The value comes from the astronomy package, `Ayanamsa.For(AyanamsaKind.Krishnamurti)` (1.26.0 and later; earlier
versions added an offset to Lahiri with the wrong sign). The package has its own regression test against Swiss
Ephemeris.

## Houses

Placidus (KP's house system), RAMC from apparent sidereal time and the true obliquity - the frame the published ascendant
uses, so cusp 1 equals the engine ascendant. Intermediate cusps by semi-arc trisection, iterated on each cusp's own
declination. Cusps are tropical minus the KP ayanamsa.

Validated: `KpReferenceTests` - Swiss Ephemeris 3.02 `swetest -house<lon>,<lat>,P` for eight instants and places from
33.9° S to 59.9° N: geometry from Swiss's own ARMC within 0.05″, cusps from the instant within 1″.

Gate: the chart is withheld when the birth time is not exact (`birth-time-unknown` / `birth-time-approximate`) or when the
engine withholds the ascendant or any of the nine grahas (`unvalidated-reference`). Placidus is undefined beyond 66°.

## Sub lords

Each nakshatra (13°20′ = 48 000″) is divided into nine subs in Vimshottari order from its own lord, a sub being
`years × 400″`. Sign boundaries split six subs (30°, 90°, 150°, 210°, 270°, 330°; at 60°, 180°, 300° the boundary falls
between subs), giving the standard 249-row table (*KP Reader I*). Sub-subs divide a sub the same way from the sub lord.
Tests check the count, contiguity, landmark rows 1, 2, 9, 22, 23 and 249, the six splits, and the sub-sub proportions.

## Significators

A planet occupies the bhava whose cusp it has passed and whose next cusp it has not. House significators, strongest
first (*KP Reader*): (1) planets in the star of an occupant, (2) occupants, (3) planets in the star of the cusp's sign
lord, (4) the cusp's sign lord. Planet-wise: (1) bhava of its star lord, (2) its own bhava, (3) houses its star lord owns,
(4) houses it owns (ownership by the sign on the cusp). Rahu and Ketu own nothing; the "nodes as agents" refinement is not
folded into the levels. Nodes are the engine's mean nodes.

## Ruling planets

At the requested instant and place: ascendant sign, star and sub lords; Moon sign, star and sub lords; day lord. The day
is the Vedic day (sunrise to sunrise, disc centre, no refraction), so before local sunrise the previous weekday rules.
The ascendant part is withheld outside the validated ascendant latitude band and named in `unsupported`.
