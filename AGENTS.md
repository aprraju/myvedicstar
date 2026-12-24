<!-- BEGIN my-agent-framework: managed block, do not edit -->
## Engineering framework

This repository follows my-agent-framework. Its standards in `.agent-framework/standards/` are mandatory for every agent and every change.

- Before designing, coding or reviewing, read `.agent-framework/standards/architecture.md`, `.agent-framework/standards/architecture-governance.md` and the standards for the area you will change.
- Follow `.agent-framework/standards/agent-operating-rules.md`.
- Stop and ask the owner before any change listed under "What needs explicit approval" in `architecture-governance.md`.
- Project facts are in `.agent-framework/project.json` and `.agent-framework/knowledge/`.
- For work that needs several roles, follow the matching file in `.agent-framework/workflows/`. The `orchestrator` agent leads it.
- When checking .NET boundaries, pass `--composition-root MyVedicStar.API`.

### Agents

- `api-architect`: Designs REST contracts, versioning, errors and compatibility. Use before adding or changing any public endpoint or integration contract.
- `cloud-architect`: Designs Azure topology, networking, identity, resilience and environments. Use for hosting, network or platform decisions.
- `solution-architect`: Designs modules, boundaries, contracts and data flow, and writes ADRs. Use before significant implementation and for any boundary question.
- `ai-engineer`: Implements AI provider integration, prompts, structured outputs and evaluations. Use for features that call a language model.
- `backend-developer`: Implements .NET APIs, business services, integrations and tests within the modular architecture. Use for server-side feature and defect work.
- `database-engineer`: Designs schemas, writes migrations and optimizes queries. Use for any schema, index, data-migration or query-performance work.
- `frontend-developer`: Builds React and TypeScript interfaces, including responsive layouts, themes and accessibility. Use for web and React Native UI work.
- `library-developer`: Builds and versions shared NuGet or npm packages. Use for cross-project capabilities with more than one real consumer.
- `azure-engineer`: Implements Azure resources in Terraform from an approved design. Use for infrastructure changes.
- `devops-engineer`: Builds CI/CD pipelines, containers, releases and operational checks. Use for build, deployment and release preparation.
- `finops-engineer`: Estimates and reviews cloud and AI cost. Use for new resources, tier changes and cost growth.
- `business-analyst`: Turns goals into requirements, acceptance criteria and GitHub stories, and tracks their status. Use at the start of every feature.
- `documentation-agent`: Writes and maintains READMEs, setup guides, API docs, ADR records and release notes. Use after behaviour, contracts or operations change.
- `orchestrator`: Plans multi-step work, delegates it to specialist agents, tracks gates and consolidates results. Use for any feature or change that needs more than one role.
- `product-manager`: Owns product outcomes, priorities, scope and roadmap. Use to decide what to build and why, before detailed requirements.
- `technical-lead`: Breaks an approved design into ordered, reviewable tasks and keeps implementation aligned with it. Use between architecture approval and coding.
- `accessibility-reviewer`: Reviews interfaces against WCAG 2.2 AA. Use for every new or changed user interface.
- `code-reviewer`: Independently reviews changes for correctness, architecture compliance and maintainability. Use after implementation and before merge.
- `performance-reviewer`: Reviews latency, throughput, queries, caching and bundle size using measurements. Use for hot paths, large data and performance complaints.
- `qa-engineer`: Plans and writes unit, integration, regression and end-to-end tests, and verifies acceptance criteria. Use after or alongside implementation.
- `security-reviewer`: Reviews authentication, Entra ID, authorization, API protection, secrets and data handling. Use for any change touching identity, input, data or infrastructure.
- `ui-ux-reviewer`: Reviews visual consistency, design tokens, layout, states and usability. Use alongside the accessibility review for interface changes.
- `kundali-expert`: Defines and validates birth-chart rules: lagna, houses, vargas, dashas, yogas and compatibility. Use for Kundali features.
- `panchang-expert`: Defines and validates Panchang, Muhurta and festival rules. Use for tithi, nakshatra, yoga, karana, daily periods and observances.
- `vedic-astrology-expert`: Defines and validates Vedic astrology inputs, rules and interpretation boundaries. Use for predictions, gochar, dasha and AI explanations.

### Architecture enforcement (the owner's own text)

These rules are mandatory throughout development.

If a requested implementation conflicts with this architecture:
1. Identify the conflict.
2. Explain why it violates the architecture.
3. Recommend an architecture-compliant solution.
4. Implement the compliant solution after the required approval.
Do not silently bypass architectural boundaries.

The mandatory business execution flow is:
Controller / API Endpoint
        ↓
Public Module Business Facade
        ↓
Internal Business Services / Domain Logic
        ↓
Calculation / Processing / Data / Integration abstractions
        ↓
Concrete Data and Integration implementations
The Controller must never bypass the Facade to directly access internal business services, calculation/processing components, Data, cache implementations, or external integrations.

The Business layer must remain independently testable and isolated from API, UI, database, and external-provider implementation details.

The architecture must support the first module and future modules equally well. Build reusable foundations where justified, but do not introduce speculative abstractions or domain-specific assumptions into unrelated modules.

Final rule: preserve the separation of responsibilities, dependency inversion, module boundaries, security, testability, and operational reliability in every implementation.
<!-- END my-agent-framework -->
