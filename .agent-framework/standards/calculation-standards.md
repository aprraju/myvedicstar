# Calculation and Time Standards

> Calculation engines, configurable domain rules, date/time handling and reference tests. Applies only to projects with calculation engines or time-sensitive domains.
>
> Adapted from the owner's instructions, with product examples removed. Every rule keeps its strength.

## 1. Calculation engine

- Create a dedicated project for calculations, such as `Product.Module.Calculation`.
- The Controller must NEVER call it directly. The flow is: Controller → Facade → Business orchestration → calculation abstraction → calculation engine.
- Define a contract similar to `IOrderPriceCalculator`.
- List every input a calculation needs, such as date, quantity, rate, time zone and reference data. Do not read hidden state.
- Every time-based result must correctly represent StartDateTime, EndDateTime, TimeZone and, where appropriate, the UTC equivalent.
- Do not mix UI formatting with calculations.

## 2. Configurable rules

- Separate calculated facts from regional, customary or business interpretation: calculated value → rule → interpretation → API representation.
- Do not hard-code regional conventions throughout the calculation classes.
- Use Strategy Pattern where appropriate, such as `ITaxRuleStrategy` with one implementation for each region.
- The architecture must allow later variants, even when the exact list is not decided. Do not build variants before they are needed.

## 3. Date and time

Internally prefer:

- UTC instants for absolute timestamps
- IANA timezone identifiers for geographic timezone rules
- local calendar date where the domain requires it

Avoid relying only on fixed UTC offsets.

Handle DST, midnight boundaries, periods that cross midnight, ambiguous local times, invalid local times and leap years.

Consider using NodaTime where its types provide safer timezone/date handling.

## 4. Calculation tests

- Calculations require specialized tests against known reference cases for every calculated value and every transition between values.
- Test multiple locations, such as India, United States, Europe and Australia, where place or time zone affects the result.
- Test timezone edge cases and DST transitions.
- Use reference calculation datasets where appropriate.
