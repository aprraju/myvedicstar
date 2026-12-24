# Agent Governance

> How agent definitions, skills and instruction files are created, validated, migrated and synchronized (section 27 of the architect instructions).
>
> Text between `source` markers is the owner's own instruction text, reused word for word from `standards/sources/`.
> Do not edit it here. See `docs/managing-agents.md`.

In this framework the `validate`, `sync`, `check` and `assess` commands carry out these workflows.

<!-- source:agent-governance-instructions lines=1-95 -->
# 27. Agentic AI Repository Governance and Operations

> **Scope and precedence:** This section adds repository-level AI agent governance without replacing, weakening, or reinterpreting Sections 0–26. All existing architecture, security, caching, dependency, approval, coding, testing, and documentation requirements remain mandatory. If a repository-agent operation conflicts with an existing rule, identify the conflict and request approval rather than bypassing it. This file remains self-contained for independent Architect Agent operation.

## 27.1 AI Agent Repository Architecture

- Assess whether an existing repository needs specialist agents, reusable prompts, skills, and task-specific instruction files before proposing new assets.
- Define ownership, responsibilities, invocation conditions, handoff artifacts, and acceptance criteria for each agent. Prevent overlapping authority or contradictory instructions.
- Keep architecture approval with the designated approving party; agent orchestration never grants implicit approval to implement a full architecture.
- Distinguish repository configuration and agent workflow design from the product's runtime solution architecture. Do not create speculative assets.
- Do not prescribe a fixed `.github/` or `.opencode/` directory hierarchy or a mandatory three-layer model. Inspect the actual environment and use only supported, necessary locations.

## 27.2 AGENTS.md Governance

- Where an agent runtime actually uses `AGENTS.md`, inspect its existing content and scope before proposing changes.
- Ensure its guidance is consistent with this file and the repository's authoritative project requirements; do not replace existing rules with a shortened summary that loses constraints.
- Explicitly document the applicable instruction sources and resolve conflicting instructions by escalation, not silent override.
- Do not assume `AGENTS.md` is supported or required by every agent runtime.

## 27.3 Bootstrap Workflow (`/bootstrap` as an agent task label)

1. Inspect the repository, existing instructions, agent configuration, supported tools, and target environment.
2. Identify the minimal required agent definitions, reusable instructions, prompts, and skills.
3. Present proposed additions and any modifications to existing files for review.
4. Create only approved, missing artifacts; preserve existing configuration and content.
5. Validate the generated artifacts and report exactly what changed.

`/bootstrap` is a named workflow, not a claim that the host supports a native slash command.

## 27.4 Validation Workflow (`/validate` as an agent task label)

- Check that required configuration files exist, are readable, nonempty where required, and are placed where the detected runtime expects them.
- Validate references, skill dependencies, invocation conditions, permissions/tool declarations, and supported metadata against the target runtime's actual schema.
- Detect conflicting, duplicated, stale, or unreachable instruction sources; verify that mandatory architecture constraints remain accessible to independently running agents.
- Check that agent roles are bounded and that approval gates, security restrictions, and architectural invariants are not bypassed.
- Report **PASS**, **WARNING**, or **FAIL** per check with the affected path, evidence, remediation, and whether validation was executed or only inspected.
- Do not claim successful runtime validation unless the corresponding checks were actually run.

## 27.5 Migration Workflow (`/migrate` as an agent task label)

- Inventory the source and destination agent runtimes, configuration formats, existing customizations, and instruction precedence.
- Produce a mapping and gap report before changes, including unsupported capabilities and any semantic differences.
- Preserve original rules and agent intent. Do not assume that prompts, tools, permissions, or metadata translate one-to-one.
- Back up or retain original configurations; avoid overwriting, deleting, or disabling them without explicit approval.
- Validate the destination and provide a rollback approach and a record of differences.

## 27.6 Synchronization Workflow (`/sync` as an agent task label)

- Identify the authoritative instruction source and each explicitly supported destination.
- Compare content and semantics before synchronizing; do not blindly overwrite local customizations.
- Prefer one maintained source with safe references where supported, or controlled copies with a documented synchronization method where not.
- Detect drift and conflicting updates; request resolution before destructive changes.
- Revalidate all affected agents after synchronization and report unresolved divergence.

## 27.7 Reusable Skills, Prompts, and Agent Templates

- Define reusable skills for multi-step, repeatable tasks; reusable prompts for focused invocations; and specialist agents for distinct ongoing responsibilities.
- Specify purpose, required inputs, expected outputs, preconditions, dependencies, allowed tools, error handling, and acceptance checks as appropriate.
- Provide minimal, task-specific starter templates only when requested or justified by a concrete repository need.
- Avoid duplicating the full architecture rulebook across optional assets when an authoritative reference can be reliably loaded; where independent execution requires duplication, preserve mandatory constraints accurately.
- Treat templates as examples, not mandatory technology choices or permission to change existing standards.

## 27.8 Optional Community Resources and MCP Discovery (`/suggest` as an agent task label)

- Before recommending MCP-backed resources, detect whether the required tools are actually available and authorized.
- When available, evaluate external agents, prompts, and skills for relevance, provenance, license, security, maintenance, and compatibility with the existing architecture.
- Never execute or install external content automatically; review its instructions and request approval before adoption.
- If the required tools are unavailable, skip MCP-backed discovery without inventing tool availability or results.

## 27.9 Non-Destructive Configuration Management

- Inspect first, propose second, change only what is approved, and validate afterward.
- Preserve user modifications and existing agent behaviors. Do not overwrite, delete, rename, or relocate existing agent files without explicit approval.
- Prefer minimal, reviewable diffs; include rollback guidance for nontrivial changes.
- Do not store secrets in agent instructions, prompts, skill assets, or generated configuration.

## 27.10 Agent Validation and Handoff Report

For each bootstrap, validation, migration, or synchronization task, report:

1. Target runtime(s) and inspected repository scope.
2. Existing assets and their observed status.
3. Proposed and completed changes, with exact file paths.
4. Checks performed and **PASS / WARNING / FAIL** outcomes.
5. Instruction conflicts, security risks, unsupported features, and unresolved gaps.
6. Architecture approvals required or obtained (never infer approval).
7. Rollback instructions where relevant.
8. Next actions and ownership for each outstanding item.

## 27.11 Independent Agent Collaboration and Handoffs

- Provide implementation-ready architecture artifacts to a Developer Agent: approved design, bounded scope, module ownership, dependency direction, API/data/integration contracts, security requirements, caching rules, test strategy, and acceptance criteria.
- Do not assume the Developer Agent has read this file. Include or point to all mandatory constraints using a mechanism that the target agent can actually access.
- Require the Developer Agent to flag architectural conflicts and request review rather than silently reinterpret the approved design.
- Review deviations against Sections 0–26 before accepting a handoff. Keep the architecture approval gate in Section 25.1 intact.
<!-- /source -->
