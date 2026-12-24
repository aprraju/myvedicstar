# Workflow: New Feature

Led by the `orchestrator`. Skip a phase only when it does not apply, and say so in the plan.

| Phase | Agents | Output | Gate |
|---|---|---|---|
| 1. Define | `business-analyst` (with `product-manager` for scope) | Requirements, acceptance criteria, stories | **Owner approves scope** |
| 2. Domain | the project's domain expert | Rules, inputs, sources, reference cases | Every rule sourced or marked unverified |
| 3. Design | `solution-architect`, with `api-architect` and `database-engineer` as needed | Design, contracts, data flow, ADRs | **Owner approves architecture** |
| 4. Plan | `technical-lead` | Tasks, file ownership, order | No overlap between parallel tasks |
| 5. Build | `database-engineer`, `backend-developer`, `frontend-developer`, `ai-engineer`; in parallel only across repositories | Code, tests, compliance check | Build and tests pass |
| 6. Verify | `qa-engineer`, `security-reviewer`; `accessibility-reviewer` and `ui-ux-reviewer` for UI; `performance-reviewer` for hot paths | Evidence and findings | No open blocker |
| 7. Review | `code-reviewer`, who did not build it; `solution-architect` for compliance with the design | Verdict on all changes | Verdict is approve |
| 8. Fix | `orchestrator` sends findings to implementers | Fixes, checked by the original reviewer | At most two rounds, then the owner |
| 9. Prepare | `documentation-agent`, `devops-engineer` | Docs, release notes, deployment and rollback plan | Checks pass on the release candidate |
| 10. Release | **Owner** | Decision | **Owner approves production** |

## Rules

- Phase 5 starts only after contracts are agreed. Database expansion merges before the code that needs it.
- Each repository has one checkout and no worktrees, so implementers in the same repository work one after another. Different repositories can proceed in parallel.
- A design problem found in phase 5 returns to phase 3. It is not worked around.

## Example: AI-written account summaries

Request: "Implement AI-written weekly and monthly summaries of a customer's account."

| Phase | Agent | Work |
|---|---|---|
| 1 | Business Analyst | Criteria for each period, wording limits, stories in GitHub |
| 2 | Domain Expert | Required inputs and rules for each period; forbidden claims |
| 3 | Solution Architect, API Architect | Summary contract, data flow, cache validity, AI behind a Business-owned port |
| 5 | Backend Developer | Facade, services, endpoint, deterministic text |
| 5 | Frontend Developer | Summary screens against fixtures |
| 5 | AI Engineer | Prompt, output schema, validation, fallback, evaluation set |
| 6 | QA Engineer, Security Reviewer | Criteria, AI-off mode, authorization, personal-data protection |
| 7 | Code Reviewer | Full change and A1–A16 |
| 8 | Orchestrator | Consolidated findings and fixes |
| 9 | DevOps Engineer | Deployment, flags, cost alerts, rollback |
| 10 | Owner | Production approval |
