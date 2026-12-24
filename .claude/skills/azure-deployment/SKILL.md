---
name: azure-deployment
description: Plan and implement Azure infrastructure and releases with Terraform and GitHub Actions. Use for infrastructure, pipeline or release changes.
---

# Azure Deployment

Rules: `infrastructure-standards` in `.agent-framework/standards/`.

## Infrastructure change

1. Find the root module and its state boundary.
2. Change the module, then its guardrail tests.
3. Run `terraform fmt -check -recursive`, `terraform validate`, `terraform test`, `tflint` and `checkov`.
4. Plan, then list every create, update, replace and delete. Explain each replace or delete.
5. State exposure, role, cost and rollback impact.
6. Open a pull request. The approved pipeline applies.

## Release

1. Confirm checks, approvals and the image digest.
2. Confirm the backup, and that the migration works with the running version.
3. Run the migration job, deploy a new revision, then smoke test liveness, readiness and one authenticated request.
4. Watch errors, latency and saturation. Roll back to the previous revision if the agreed limits are crossed.

Never run `apply`, `destroy`, `state rm` or a production deployment from an agent session.
