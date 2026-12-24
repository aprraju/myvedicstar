---
name: accessibility-audit
description: Audit a web or mobile interface against WCAG 2.2 AA. Use when reviewing any new or changed screen.
---

# Accessibility Audit

Rules: section 9 of `frontend-standards` in `.agent-framework/standards/`.

1. Run axe on every state of the flow in both themes.
2. Use only the keyboard: reach, operate, see focus, escape, and return focus.
3. Read the accessibility tree: names, roles, states, headings, landmarks and live messages.
4. Check 320 px reflow, 200 % and 400 % zoom, contrast, 44 px targets and reduced motion.
5. Check that errors are linked to fields and that status does not rely on colour.
6. On mobile, check labels, order and the largest text size.

Report each finding with criterion, location, impact, fix and severity. List the assistive technologies you did not test.
