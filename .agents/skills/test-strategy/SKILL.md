---
name: test-strategy
description: Plan and write unit, integration, architecture, regression and end-to-end tests from acceptance criteria. Use when testing a feature or a defect fix.
---

# Test Strategy

Rules: `testing-standards` in `.agent-framework/standards/`.

1. Make a table: criterion, risk, level, test, result.
2. Choose the lowest level that would catch the failure:
   - rules and mapping: sociable unit tests through the Facade;
   - persistence, HTTP and authorization: integration tests with a disposable database;
   - boundaries: architecture tests;
   - key user journeys only: end-to-end tests.
3. Cover success, refusal, invalid input, boundaries, timeout, cancellation, retry and partial failure.
4. For a defect, show the test failing before the fix.
5. For calculations, use approved reference values and tolerances across places, time zones and DST changes.
6. Control the clock, randomness and external providers.

Report passed, failed and not tested separately.
