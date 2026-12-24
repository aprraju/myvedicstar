# Panchang Rules

> The owner's original text, word for word, from the older platform instructions.

# 9. Panchang Calculation Engine

Create a dedicated project:

`Product.Panchang.Calculation`

This project contains astronomical and Panchang calculations.

The Controller must NEVER call it directly.

Flow:

Controller
→ IPanchangFacade
→ Business orchestration
→ Calculation abstraction
→ Panchang Calculation Engine

Define a contract similar to:

`IPanchangCalculator`

The calculation engine should support:

- Sunrise
- Sunset
- Tithi
- Nakshatra
- Yoga
- Karana
- Rahu Kalam
- Yamagandam
- Gulika Kalam
- Varjyam
- Dur Muhurat
- Abhijit Muhurat
- Good/Auspicious periods
- Tithi transitions
- Nakshatra transitions

Every time-based result must correctly represent:

- StartDateTime
- EndDateTime
- TimeZone
- UTC equivalent where appropriate

Calculations must use:

- Date
- Latitude
- Longitude
- Timezone
- Sunrise/sunset
- Required astronomical data

Do not mix UI formatting with astronomical calculations.

---

# 10. Configurable Panchang Rules

Separate astronomical facts from traditional Panchang interpretation.

For example:

Astronomical calculation
→ lunar/solar longitude
→ Tithi determination
→ Panchang rules
→ regional/traditional interpretation
→ API representation

Do not hard-code regional conventions throughout the calculation classes.

Use Strategy Pattern where appropriate.

Examples:

`IPanchangTraditionStrategy`

Possible future implementations:

`DrikPanchangStrategy`

`TeluguPanchangStrategy`

`TamilPanchangStrategy`

`NorthIndianPanchangStrategy`

The exact supported traditions will be decided later, but the architecture must allow them.

---

# 25. Date and Time Standards

Internally prefer:

- UTC instants for absolute timestamps
- IANA timezone identifiers for geographic timezone rules
- local calendar date where Panchang calculation requires it

Avoid relying only on fixed UTC offsets.

Handle:

- DST
- midnight boundaries
- cross-midnight Panchang periods
- ambiguous local times
- invalid local times
- leap years

Consider using NodaTime where its types provide safer timezone/date handling.

---

## Calculation Tests

Panchang calculations require specialized tests.

Test known/reference cases for:

- Tithi
- Nakshatra
- sunrise
- sunset
- Rahu Kalam
- Varjyam
- Dur Muhurat
- transitions

Test multiple locations:

- India
- United States
- Europe
- Australia

Test timezone edge cases and DST transitions.

Use reference ephemeris/calculation datasets where appropriate.

# 8. Method Responsibility

Apply Command-Query Separation.

A method should have one clear purpose.

Queries retrieve information.

Commands change state.

Avoid methods that unexpectedly retrieve data, modify unrelated state, write data, send notifications, and perform other unrelated operations simultaneously.

Method names must communicate their intent clearly.

Examples:

GetPanchangAsync()

CalculatePanchangAsync()

SavePanchangAsync()

GetCachedPanchangAsync()

SetCachedPanchangAsync()

Avoid ambiguous methods such as:

Process()

HandleEverything()

DoWork()

ExecuteStuff()

---
