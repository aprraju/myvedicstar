# Git Standards

> The repository, branch and deployment rules come from the owner's agents and are mandatory. The naming and commit conventions were approved by the owner on 2026-12-24.

## Branches and commits

- `main` is protected and releasable. Work on `feature/`, `fix/`, `refactor/`, `docs/`, `chore/` or `infra/` branches, including the issue number when there is one: `fix/118-focus-return`.
- **Start every task on a new branch from a freshly fetched `origin/main`.** Never work on `main` or reuse an unrelated branch.
- **One checkout per repository. Never create a Git worktree or a second copy.** Work under the `repositoryRoot` in `project.json` when it is set, and ask before touching a repository outside it.
- Because there is one checkout, only one agent changes a repository at a time. Agents may work in parallel in different repositories, or read together.
- Check the branch and uncommitted changes before you start. Never switch away from work that is not yours.
- Conventional commits: `type(scope): imperative summary`. Mark breaking changes with `!` and a `BREAKING CHANGE:` footer.
- Keep commits small and buildable. No unrelated refactoring.

## Pull requests

- Link the story. State what changed, why, how it was tested, the compliance result and any deviations (`templates/pull-request.md`).
- Every required check passes, and a reviewer who did not write the change approves it.
- The flow is branch → pull request → review → merge → deploy.
- Once a pull request has its required approval and checks, the developer who owns the repository merges it, deploys it and watches the result. Production always needs the owner's explicit approval as well.
- If a deployment fails, that developer reads the failed log, finds the exact error and fixes it on a new branch with a new pull request. Never push a fix straight to `main`.
- Do not force-push shared branches, tag releases or bypass checks unless the owner asks for that action.
- Use the owner's GitHub account (`githubAssignee` in `project.json`) as assignee, never an agent's name.

## Safety

- Never commit secrets, generated credentials or personal data. If one is committed, stop and report it. It must be rotated, not only removed.
- Never discard work you did not create.
- For cross-repository changes, merge the provider before its consumers and stay backward compatible in between.
