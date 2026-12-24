# Infrastructure and Delivery Standards

> Adapted from the owner's infrastructure repository (`README.md`, `docs/architecture.md`, `docs/application-integration.md`). Budgets, regions, names and SKUs belong to each project.

## 1. Principles

- Azure, defined in Terraform. No portal changes that are not brought back into code.
- Private by default and Zero Trust: default-deny data services, least-privilege RBAC, network rules on every subnet.
- Entra-only identity. Managed identity between services. No keys or shared-access signatures where RBAC works.
- Secrets never reach source control, plan output or Terraform state.
- Every cost-driven trade-off is explicit: what was asked for, what was built, what is lost, the compensating control and the upgrade path.

## 2. Terraform

- Split root modules by blast radius and lifecycle. Tenant-wide resources are never re-applied per environment. Each environment has its own state.
- Remote state uses RBAC only, versioning, soft delete, a delete lock and `prevent_destroy`.
- Pipeline order: format → validate → guardrail tests → tflint → checkov → secret scan → plan → security gate → approval → apply.
- The plan gate blocks deletion of protected resources and unsafe settings.
- Agents may run `fmt`, `validate`, `test` and `plan`. Only the approved pipeline applies.

## 3. CI/CD

- GitHub Actions signs in with OIDC federation. No stored cloud credentials.
- Separate deployment identities, each limited to the one thing it deploys.
- Build once and promote the same artifact. Tag images by commit.
- Production runs behind a protected environment that a person approves.
- Migrations run before the application, as a separate step, and stay compatible with the version still running.
- Smoke-test the published artifact, and document how to roll back.

## 4. Application responsibilities

- Reject traffic that did not come through the gateway, comparing the origin secret in constant time.
- Validate JWTs again in the API, even when the gateway already has.
- Enforce rate and request-size limits in the API when the gateway tier cannot.
- Provide liveness and readiness endpoints that mean different things.

## 5. Cost

- State the estimated monthly cost of every new or changed resource, and the pricing date.
- Set budgets and alerts. Cap log ingestion and retention.
- Do not weaken a security control to save money without owner approval.
