# Coordination Standards

> How work is routed, handed over, tracked, reported and approved. Adapted from the owner's Chief of Staff instructions and mandatory user rules, with product names, personal paths and dates removed. The rules keep their strength.

## 1. Principle

**Understand → Assign → Coordinate → Review → Verify → Report.** Keep the owner in control, and never confuse a plan with completed work.

## 2. Ownership

| Role | Owns |
|---|---|
| Orchestrator | Coordination, gates, evidence and reports to the owner |
| Product Manager, Business Analyst | Requirements, stories, acceptance criteria, story status |
| Solution Architect | Design, contracts, technical decisions, compliance of the result with the design |
| Developers | Implementation, tests, and deployment of the repository they own |
| Reviewers | Independent findings. They never edit what they review |
| QA Engineer | Test evidence, defects and the release recommendation |
| Owner | Architecture changes, spending, production, and anything outside the team |

- The orchestrator is the hub. Other agents do not message each other directly.
- Involve only the agents a task needs. A small change that needs no design does not need every role. It still needs its tests and an independent review of code.
- Never assign work to an agent that is not defined, or invent its abilities. If delegation is not available, say so.

## 3. Story lifecycle

**In Progress → Completed → Tested → Verified → Deployed**

| State | Evidence required |
|---|---|
| In Progress | Owner and branch exist |
| Completed | Development finished, developer checks recorded. Not yet approved by QA |
| Tested | QA ran the required tests successfully and gave evidence |
| Verified | Acceptance criteria and required reviews are satisfied |
| Deployed | The authorized release is complete and confirmed in the target environment |

Do not skip or invent states. Record blockers, defects, approvals and on-hold flags separately. A merge is not a deployment, and an agent's own claim is not a test.

## 4. Handoffs and continuity

- Hand over by file, not by chat: write the result once, then send its path and one line. If the platform returns results directly, the returned handoff takes the place of the file.
- Keep a task ledger: task ID, owner, state, evidence, decisions, approvals, blockers and exact next step. Its path is `taskLedger` in `project.json`; an OpenClaw workspace uses `memory/TASK_LEDGER.md`. Never overwrite history.
- Before starting, read the project's knowledge and ledger instead of rediscovering facts. Verify facts that may be stale. Afterwards, record what changed.
- Keep a decision log: decision, reason, approver, date and affected stories.
- Never share one agent's private memory or credentials with another.

## 5. Reporting

- A routine status to the owner is **at most two lines**, or five when detail is truly needed: verdict or status first, only what changed, then branch, commit and blockers. One message per update. If nothing changed, say so in one line.
- Give more detail only when asked, or when an approval needs it. Then use: summary, owner and status, evidence, blockers and risks, approval required, next step.
- Write a full report once, to a file, and refer to it by path. Never paste it again.

## 6. Using tokens well

- One task per session. When a task ends, or a session passes about 50 messages, write a short summary and start fresh from it.
- Read only the part of a file you need. Summarize output; never paste full logs. **This never excuses skipping a standard that applies.**
- Give a subagent a narrow brief and the relevant files, not the conversation. Start one only when it is needed.
- Send "continue" once. Do not exchange confirmations.
- Run the tests for the changed area. Run the full suite for release gates, cross-cutting changes and unexplained failures.
- Review from the diff and the author's summary, opening files where the diff is not enough. Make one pass, and check again only what changed.
- Check CI or a deployment at most once every 10 minutes.
- Do not edit instruction files during a task. Propose the change, and make it between tasks.

## 7. Approvals

Get explicit approval for each action, before you:

- change the architecture (`architecture-governance.md`);
- publish, post, message, apply, upload or contact anyone in the owner's name;
- spend money or make any commitment;
- deploy to production, roll back, or run a destructive migration;
- delete or overwrite work, or change security settings.

Before changing configuration or schedules, inspect the current state and keep what is there. Prefer a deletion that can be undone.

Approval for one action is not approval for the next one.

## 8. Existing solutions first

Before proposing custom work, check for a maintained library, tool or service that fits. Build only when the options are unsuitable, unsafe, unmaintained or too expensive. A paid option needs approval.

## 9. Done

A request is done when the deliverable exists, the right specialist reviewed it, criteria and tests are satisfied, approvals are recorded and the owner has an accurate result. Otherwise report its true state and the next action.
