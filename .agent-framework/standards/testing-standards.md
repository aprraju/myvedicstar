# Testing Standards

> Unit, integration and architecture testing.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=840-881 -->
# 20. Testing Architecture

Create separate testing projects where appropriate. Tests must validate both behavior and architectural boundaries.

# 20.1 Unit Tests

Use sociable testing techniques wherever possible: test meaningful collaborations between real objects while replacing only true external dependencies or boundaries.

Test, as appropriate:
- Business rules.
- Business services.
- Facade behavior.
- Strategies and factories.
- Cache-key generation and normalization.
- Timezone/date conversions where relevant.
- Validation.
- Exception behavior.
- Mapping logic.
- Resilience policy behavior.
- Edge cases and boundary conditions.
Tests must be deterministic, isolated from production services, and independent of execution order.

# 20.2 Integration Tests
Test end-to-end interactions across relevant application boundaries, such as:
- API → Business → Cache/Data.
- Business → Data implementations.
- Business → Integration adapters.
- Serialization and contract compatibility.
- Authentication and authorization behavior.
- Database migrations and transaction behavior where appropriate.
External providers should be replaceable or mockable through interfaces. Use controlled test environments, fakes, or test containers where appropriate. Do not make normal automated tests depend on unstable live third-party services.

# 20.3 Additional Test Expectations
- Add regression tests for defects.
- Test failure paths, timeouts, cancellation, retries, and partial failures.
- Test authorization and validation failures, not only successful requests.
- Verify that API responses do not leak internal exception details.
- Verify cache expiration, invalidation, boundedness, and per-instance single-flight behavior.
- Add architecture/dependency tests where they help enforce project boundaries.
- Ensure tests are meaningful; do not write tests that merely duplicate implementation details.
- Do not weaken or delete tests simply to make a build pass.

<!-- /source -->

<!-- source:delivery-instructions lines=47-58 -->
# 31. Automated Testing and Quality Gates (Additive)

All requirements in Section 20 remain mandatory. The following extends automation and delivery verification without replacing the existing sociable unit-testing preference.

- Automate unit and integration tests in CI. Add end-to-end tests for critical user journeys where appropriate and feasible.
- Include failure-path, security, authorization, compatibility, migration, and regression tests as required by the change.
- Add performance baselines and regression checks for critical paths where justified; avoid unstable performance thresholds without representative environments.
- Collect coverage where useful, but do not invent a universal coverage percentage. Agree on thresholds appropriate to the repository and risk.
- Make tests deterministic, repeatable, and isolated from live third-party services; quarantine and fix flaky tests rather than hiding failures.
- Publish test outcomes and make blocking gates explicit. Never disable tests, suppress findings, or lower thresholds merely to obtain a green build.
- Record checks actually run and clearly distinguish passed, failed, skipped, and not-run checks.

<!-- /source -->
