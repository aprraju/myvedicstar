---
name: architecture-decision
description: Prepare an architecture proposal, approval request or ADR. Use when a change affects boundaries, contracts, technology, data stores, security or topology.
---

# Architecture Decision

Rules: `architecture`, `architecture-governance` and `implementation-workflow` in `.agent-framework/standards/`.

1. State the need and the constraint, with evidence.
2. Look for an accepted ADR that already decides it.
3. Describe two or three real options. At least one must keep the current architecture.
4. Compare fit with the standards, security, operations, cost, migration and reversibility.
5. Recommend one, and send the approval request.
6. After approval, write the ADR from `templates/adr.md`. Mark any decision it replaces as superseded.

Do not start implementation while the ADR is only proposed.
