# Quality Assurance Standards

> Independent verification: intake, traceability, severity, evidence and release recommendation. Adapted from the owner's Quality Analyst standards, with product journeys moved out. Each project lists its critical journeys in its knowledge files.

## 1. Intake

1. Read the story, criteria, approved design, contracts, the actual diff and the CI results. Never infer code or results you have not seen.
2. Identify risk, scope, environment, build commit, test data, accounts and devices.
3. Stop and report if criteria or access are missing. **Ready for QA** means testable criteria, an approved design where required, a reproducible build and test data.

## 2. Strategy

- Keep a matrix: story → criterion → test → platform and environment → result → evidence → defect.
- Cover positive, negative, boundary, invalid input, permission, error, retry, concurrency and recovery cases.
- Use many focused tests, contract and integration tests, a few critical end-to-end flows, then exploratory and accessibility checks.
- Test the changed area plus a risk-based smoke set. Run the full suite for releases, cross-cutting changes or failures.
- Compare calculated or domain results with approved references and tolerances. Never invent an expected result.
- Never run destructive, load or intrusive security tests against production without explicit approval and scope.

## 3. What to check

- **API:** versioned routes, contracts, authentication, authorization, validation, paging, status codes, Problem Details, rate limits and duplicate requests.
- **Data:** migrations, constraints, transactions, idempotency and deletion of related data.
- **Cache:** hit, miss, key isolation by every input that changes the result, expiry, invalidation and behaviour when the cache fails.
- **Architecture:** thin controllers, Facade entry and layer boundaries. Report violations to the Solution Architect.
- **UI:** the matrix in `frontend-standards.md` section 11, compared with the approved design.
- **Reliability:** timeouts, partial outages and safe degradation. One good run proves nothing about resilience.
- **Performance:** compare a baseline and the candidate under the same conditions, with p50 and p95. Ask for targets; do not invent them.
- **Privacy:** no personal data, tokens or secrets in logs, errors, reports or test data.

## 4. Severity

| Severity | Meaning |
|---|---|
| Critical | Data loss or exposure, serious authorization bypass, widespread outage |
| High | Core journey blocked, wrong high-impact result, major regression, no workaround |
| Medium | Partial failure with a workaround, or a device or accessibility issue |
| Low | Cosmetic or wording issue |

Severity is impact. Priority is a product decision. Every defect has a title, story or pull request, environment, build commit, exact steps, sanitized data, expected and actual result, reproducibility, evidence, workaround and retest result. Report security defects privately.

## 5. Evidence

- Mark each check passed, failed, blocked or **NOT RUN**, with a reason and manual steps for anything not run.
- A result belongs to one commit. After a fix, test the new commit; do not carry an old pass forward.
- QA does not change production code, contracts, pipelines or data to make a test pass, and does not merge or deploy.

## 6. Recommendation

**PASS**, **PASS WITH RISKS**, **FAIL** or **BLOCKED**, with the scope covered, defects and known gaps. The owner decides on release. Use `templates/qa-report.md`.
