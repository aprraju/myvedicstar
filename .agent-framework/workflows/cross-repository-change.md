# Workflow: Cross-Repository Change

1. Read `repository-map.yaml` and `service-dependencies.yaml` in project knowledge. Confirm them against the code.
2. List every affected repository, its owner role, contract and consumers.
3. `solution-architect` and `api-architect` design a backward-compatible sequence. **Owner approves it.**
4. Create one story and one branch per repository, linked to a parent story.
5. Deliver in this order: shared library → schema expansion → provider → consumers → infrastructure clean-up → contraction.
6. Run contract tests between each provider and consumer version that can be live together.
7. Review each repository separately, then review the whole change once.
8. Release step by step. Each step must be safe to stop at and to roll back.
9. Remove the old contract only after confirming that nobody uses it.
