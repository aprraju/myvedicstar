---
name: react-development
description: Build React, TypeScript and React Native features with feature modules, TanStack Query, design tokens and accessible components. Use for any user interface change.
---

# React Development

Rules: `frontend-standards` in `.agent-framework/standards/`.

## Add a feature

1. Confirm the API contract and its schema. Capture a real response as the fixture.
2. Create or extend `src/features/<name>`, exporting only what others need from `index.ts`.
3. Put presentation logic in a pure view-model function and test it without React.
4. Fetch in a feature hook through the typed API client. Include every input in the query key.
5. Build components with semantic HTML, CSS Modules, tokens and localized text.
6. Handle loading, empty, error, offline and permission states.
7. Add a lazy route with a title when the feature needs a page.

## Check

- 320, 390, 600, 840 and 1200 px widths; light and dark themes; keyboard only; text 50 % longer.
- axe in component tests and in the browser.
- No `fetch`, raw colours, inline scripts or cross-feature internal imports.
- The project's own format, lint, type, test and end-to-end commands.
