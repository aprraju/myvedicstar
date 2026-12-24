# Workflow: Release

1. **Candidate** (the developer who owns the repository, with `devops-engineer`): fixed commit, artifact digest, passing checks, included stories.
2. **Notes** (`documentation-agent`): changes, breaking changes, migration and known issues.
3. **Readiness:** no open blocker; migration tested; backup confirmed; rollback, monitoring and stop limits written.
4. **Owner approves production.** Name the version, environment and time. Approval covers that candidate only.
5. **Deploy** (the same developer) through the protected pipeline: migrate, deploy, smoke test.
6. **Watch** errors, latency, saturation and key business signals for the agreed period.
7. **Decide:** complete, or roll back at the stop limits. Rolling back to the last approved version follows the approved plan.
8. **Close:** update stories, tag the release, and record incidents and follow-up work.
