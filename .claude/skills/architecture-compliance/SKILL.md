---
name: architecture-compliance
description: Check a change or a whole repository against the architecture standards and report deviations. Use in every code review and before handing over implementation.
---

# Architecture Compliance

Rules: `architecture` and `architecture-governance` in `.agent-framework/standards/`.

1. Run the boundary checker from this skill's folder on a .NET solution:

   ```sh
   node <this skill's folder>/scripts/check-dotnet-boundaries.mjs <repository> [--composition-root Name.Of.Host] [--json]
   ```

   Exit code 1 means a blocker was found, and 2 means it could not run. The checker reads project references and scans controllers. It does not prove compliance.
2. Answer A1–A16 with evidence. The checker helps only with A1–A5 and A7.
3. Compare with the base branch to separate new deviations from existing ones.
4. Look for what the checker cannot see: rules in controllers or repositories, leaked entities, pass-through Facades, hidden service location and duplicated capability.
5. Report using the deviation format. Never lower a severity to let a change pass.
