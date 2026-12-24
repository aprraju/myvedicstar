---
name: api-design
description: Design or review REST contracts, versioning, validation, errors and compatibility. Use before adding or changing an endpoint.
---

# API Design

Rules: `api-standards` in `.agent-framework/standards/`.

## Contract sheet

Complete one for each operation (`templates/api-contract.md`):

- Purpose, consumer and route. Match the route order already used in the repository; do not mix styles.
- Authorization: scope, policy and ownership check.
- Inputs: type, required, range, length and default.
- Success: status, schema and example.
- Failures: status, Problem Details `type`, and when each occurs (400, 401, 403, 404, 409, 422, 429, 503).
- Limits: page size, body size, rate policy and timeout.
- Idempotency and cache rules.
- Compatibility: additive, or breaking with a migration plan.

## Breaking changes

These need approval: removing or renaming a field, making an optional input required, narrowing a type or range, changing a status code, meaning, default or authorization.

Prefer adding a field or a new version. Tell consumers to ignore unknown fields and enum values.
