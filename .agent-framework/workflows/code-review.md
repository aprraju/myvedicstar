# Workflow: Code Review

1. Collect the requirement, approved design, diff and test results.
2. Run the `architecture-compliance` skill.
3. `code-reviewer` reviews the diff and its callers. Add specialists by what changed:

| Change | Reviewer |
|---|---|
| Identity, input, secrets, personal data, infrastructure | `security-reviewer` |
| Queries, caching, hot paths, bundle size | `performance-reviewer` |
| User interface | `accessibility-reviewer`, `ui-ux-reviewer` |
| Public contract | `api-architect` |
| Schema or migration | `database-engineer`, if not the author |
| Domain rule or calculation | the project's domain expert |

4. Merge duplicate findings. Keep the highest justified severity.
5. Verdict: **approve**, or **changes required** with the blockers listed. Minor findings do not block.
6. The original reviewer checks each fix.
