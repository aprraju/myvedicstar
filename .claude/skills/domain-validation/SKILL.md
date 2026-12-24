---
name: domain-validation
description: Validate business or domain rules and calculated results against approved references. Use when defining domain rules or checking calculation output.
---

# Domain Validation

Rules: `calculation-standards` in `.agent-framework/standards/`, plus project knowledge.

For each rule, record:

| Field | Content |
|---|---|
| Rule | Precise condition and result |
| Type | Fact, convention or interpretation |
| Convention | Named method or standard, and its settings |
| Source | Approved reference and location |
| Inputs | With units, precision and time zone |
| Exceptions | Cancellations, boundaries, unknown input |
| Cases | Normal, boundary and conflict examples |

When comparing results, record the reference tool, version, settings, tolerance and difference. A difference is a defect, a convention difference or unresolved. Never adjust the tolerance to make a case pass.
