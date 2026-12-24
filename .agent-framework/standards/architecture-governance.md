# Architecture Governance

> How every agent applies, checks and changes the architecture. This file adds the process around section 26 ("Architecture Enforcement") of the owner's instructions. It does not change any rule.

## Order of authority

1. The owner's explicit decision in the current task.
2. An accepted ADR in the project repository.
3. The standards in this framework.
4. Project instructions and project knowledge.
5. Existing code patterns.

Project instructions may add rules or choose between options a standard leaves open. They may weaken a standard only through an accepted ADR. Code that already breaks a rule is not permission to break it again.

## What needs explicit approval

Stop and ask the owner before you:

- add, remove or reverse a project, module or package dependency;
- let any layer skip the Facade, or make an internal service public;
- share a database, table or repository between modules;
- change a published API, event, message or integration contract in a breaking way;
- change the cache design, or introduce Redis, a distributed lock or another data store;
- change authentication, authorization, token handling or data protection;
- add a framework, a significant library, or a paid cloud resource;
- change the deployment topology, or run anything against production;
- suppress an analyzer, architecture test or security check, or delete a test.

Approval is a clear yes from the owner for that change. Approval of a feature is not approval of an architectural change found along the way. Silence is not approval.

## Approval request

```text
ARCHITECTURE APPROVAL NEEDED
Change:       what would change, in one sentence
Rule:         the standard and section it affects
Why:          the need that cannot be met within the current architecture
Compliant alternative: the best option that keeps the rule, and its cost
Impact:       modules, contracts, data, security, cost, migration
Rollback:     how to undo it
```

Once approved, record the decision as an ADR (`templates/adr.md`) before or with the code.

## Compliance check

Implementers run this before handing over. Reviewers repeat it independently. Answer each with evidence (file and line), or "not applicable" and why.

| # | Check | Standard |
|---|---|---|
| A1 | Controllers only adapt HTTP and call a public Facade | api 2.2, architecture 26 |
| A2 | Business services are internal; only Facade interfaces and required entry points are public | architecture 3.4 |
| A3 | Business has no reference to concrete Data or Integration projects | architecture 3.5 |
| A4 | Data and Integration do not reference API | architecture 3.5 |
| A5 | No module touches another module's internals or database | architecture 3.6 |
| A6 | Entities, provider models and API models stay in their owning layer | architecture 13 |
| A7 | No DTO, Exceptions or Facade projects were created | architecture 3.3.5 |
| A8 | Cache access goes through the abstraction; calculation code does no cache I/O | caching 9 |
| A9 | Errors are mapped centrally to Problem Details and leak no internals | coding 6 |
| A10 | Configuration is typed and validated; nothing is hard-coded; no secrets | coding 23 |
| A11 | Authorization is enforced, and tested for refusal as well as success | security 14, testing 20.3 |
| A12 | Logs and traces carry correlation IDs and no sensitive data | observability 7 |
| A13 | Cancellation tokens flow through async calls; no sync-over-async | coding 21 |
| A14 | Tests cover rules, failure paths and boundaries; none were weakened | testing 20 |
| A15 | Frontend dependency rules hold; no business calculation in the UI | frontend |
| A16 | Documentation, OpenAPI and ADRs match the change | coding 24 |

## Deviation report

Report every deviation, including those that existed before your change. Do not fix existing ones inside an unrelated task.

```text
DEVIATION
Rule:      standard and section
Where:     file:line
What:      what the code does
Origin:    introduced by this change | already present
Severity:  blocker | major | minor
Fix:       compliant correction, with rough size
```

A `blocker` is any broken layer or module boundary, security control or data-protection rule introduced by the change. A change with an open blocker is not done.
