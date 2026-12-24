# Workflow: Bug Fix

1. **Reproduce** (`qa-engineer`): steps, expected, actual, version and impact. If it cannot be reproduced, say what was tried.
2. **Find the cause** (owning developer): explain why it happens, with file and line. Check for the same fault elsewhere.
3. **Test first:** add a regression test that fails for this reason.
4. **Fix** in the correct layer, as small as possible. If the correct fix changes the architecture, stop for approval.
5. **Verify** (`qa-engineer`): the new test, related tests and the original steps.
6. **Review** (`code-reviewer`; add `security-reviewer` for identity, input or data).
7. **Release** through `release.md`.

For an urgent production problem, prefer rollback or a flag before a rushed fix. Review and owner approval still apply.
