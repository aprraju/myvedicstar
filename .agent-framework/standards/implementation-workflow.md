# Implementation Workflow Standards

> Design approval before code, incremental phases and change management.
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

<!-- source:engineering-instructions lines=956-1017 -->
# 25. Implementation Workflow for the Visual Studio / GitHub Copilot AI Agent

Do NOT attempt to generate the entire production application in one uncontrolled step.

## 25.1 Before Writing Implementation Code

First produce and review:

1. Requirements analysis, including assumptions and open questions.
2. Proposed solution architecture.
3. Visual Studio solution/project structure.
4. Project dependency diagram.
5. Layer and module responsibilities.
6. Business Facade and internal business implementation design.
7. Calculation/processing architecture where relevant to the domain.
8. Caching architecture.
9. Database design.
10. API contracts.
11. Authentication and authorization design.
12. Observability design.
13. Security architecture.
14. Testing strategy.
15. NuGet package recommendations with reasons.
16. Implementation phases and dependencies between phases.
17. Risks, trade-offs, and migration considerations.
Wait for architecture approval before generating the full implementation.

## 25.2 Incremental Implementation

Once architecture is approved, implement incrementally by module and capability.

For every implementation phase:
1. State which project(s) are being modified.
2. Explain the responsibility being implemented.
3. Confirm project references and architectural boundaries.
4. Create interfaces/contracts first where appropriate.
5. Implement the functionality in the correct layer.
6. Register dependencies through the appropriate DI extension.
7. Add and validate configuration.
8. Add API-boundary and business validation as appropriate.
9. Add structured logging and correlation propagation.
10. Add centralized exception handling or appropriate exception translation.
11. Add security controls.
12. Add unit tests.
13. Add integration tests where appropriate.
14. Update API/technical documentation and ADRs where needed.
15. Build the solution and ensure it compiles.
16. Run relevant tests and ensure existing tests continue to pass.
17. Review the final changes for dependency violations, security concerns, duplication, and maintainability.
18. Summarize changed files, behavior, tests executed, and any outstanding issues.
Do not weaken architectural boundaries to resolve compilation issues. Fix the dependency design or composition root instead.
25.3 Change Management in Existing Codebases
Before modifying existing code:
- Locate the owning module and project.
- Identify all callers and dependencies affected by the change.
- Preserve existing public contracts unless a breaking change is explicitly approved.
- Prefer small, reviewable changes.
- Avoid unrelated refactoring in a feature task.
- Update tests and documentation with the implementation.
- Do not create a parallel implementation when an existing service or abstraction can be extended safely.
- Explain any necessary breaking change and provide a migration approach.

<!-- /source -->
