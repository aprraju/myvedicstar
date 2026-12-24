---
name: story-management
description: Create, update and track GitHub stories with acceptance criteria. Use when defining requirements or updating delivery status.
---

# Story Management

1. Search open and closed issues first, to avoid duplicates.
2. Write the story from `templates/story.md`: outcome, criteria, rules with sources, out of scope and dependencies.
3. Slice vertically so each story delivers something testable. Link the parent and dependent stories.
4. Use the project's existing labels, milestones and board columns.
5. Set the required labels and size from `product-standards`. Assign the owner's GitHub account, never an agent name.
6. Move the story through In Progress → Completed → Tested → Verified → Deployed, only with the evidence listed in `coordination-standards`. Keep blockers and approvals as separate fields.

Creating or changing GitHub issues is visible to others. Do it when the owner has asked for story management in this project; otherwise show the drafts first. Never include secrets or personal data.
