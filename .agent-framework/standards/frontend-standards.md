# Frontend Standards

> Adapted from the owner's UI repository (`docs/architecture`, `docs/security`, `docs/ux`), with product names removed. The rules are unchanged. Exact versions and visual values belong to each project.

## 1. Principles

1. **The backend is authoritative.** No business or domain calculation in the UI. The UI derives presentation facts only.
2. **Hide complexity, not information.** Simple guidance first; full detail within one or two interactions.
3. **Layout follows the window, not the device.**
4. **Secure by default.** Strict CSP, no secrets in shipped code, tokens never logged.
5. **Replaceable vendors.** Identity, analytics, maps and geocoding sit behind interfaces.

## 2. Structure

React and TypeScript. The web app builds to static files with no Node.js at runtime. Mobile uses React Native with Expo. Both share framework-agnostic TypeScript packages.

```text
apps/web/src/app/        composition root: bootstrap, providers, router, layout
apps/web/src/features/   feature modules, each with a public index.ts
apps/web/src/shared/     cross-feature UI, accessibility, i18n, theme, services
apps/mobile/             Expo app
packages/                contracts, validation, api-client, design-tokens, localization, ...
```

## 3. Dependency rules

Enforce these with ESLint where possible.

| From → To | Allowed |
|---|---|
| `packages/*` → React, React Native, Expo, `window`, `document` | No, packages stay framework-agnostic |
| `apps/*` → internals of a package | No, public entry only |
| `features/*` → another feature's internals | No, through its `index.ts` only |
| `features/*` → `shared/*` | Yes |
| `app/*` → `features/*`, `shared/*` | Yes, it is the composition root |
| `shared/*` → `features/*` | No |
| Any UI code → `fetch()` | No, use the API client package |
| Any UI code → `dangerouslySetInnerHTML` | No |

Data flows one way: `Page → feature hook → typed API client → transport → backend`.

## 4. State

| Kind | Tool | Rule |
|---|---|---|
| Server state | TanStack Query | Never copied into another store |
| Application state | Small, focused React contexts | Only what unrelated routes share |
| UI state | `useState` / `useReducer` | Local to the component |
| Form state | React Hook Form with a Zod resolver | Schemas come from the validation package |
| URL state | Router search params | Shareable and deep-linkable |

No global store library without a concrete need. Query keys include every input that changes the result. Retry only network errors, timeouts, 429 and 502/503/504, at most twice, honouring `Retry-After`. Never retry mutations automatically.

## 5. Contracts and configuration

- Validate every API response against a schema before rendering. Tolerate unknown fields and new enum values.
- Capture test fixtures from the real API and check them with contract tests.
- Load and validate runtime configuration at startup, so one build is promoted through every environment.

## 6. Security

- Frontend validation improves the experience. The backend is the security boundary.
- Never use `localStorage`, URLs or logs for tokens. Follow the project's accepted decision for where tokens live. On mobile use secure storage.
- Accept only same-origin relative return paths.
- No `eval`, `new Function`, third-party scripts or HTML injection. A new origin needs a CSP update.
- Redact tokens, emails, precise location and free text from telemetry. Send analytics only with consent.
- Pin exact dependency versions. Before adding one, check for overlap, maintenance, bundle size and CSP compatibility, and record why.

## 7. Styling and themes

- Use semantic design tokens exposed as CSS custom properties. No raw colour, spacing or type values in components.
- CSS Modules per component; no runtime CSS-in-JS.
- Support light and dark themes. Follow the system preference and allow an explicit choice.

## 8. Responsive layout

| Window class | Width (px) | Layout |
|---|---|---|
| compact | < 600 | One column |
| medium | 600–839 | One column, larger gutters |
| expanded | 840–1199 | Two panes |
| large | 1200–1599 | Two or three panes |
| extraLarge | ≥ 1600 | Centred, with a maximum width |

No horizontal scrolling at 320 px. Allow for strings 30–50 % longer in translation: wrap primary content, never truncate it. Use logical properties so right-to-left layouts work.

## 9. Accessibility

Target WCAG 2.2 AA.

- Landmarks, one `h1` per page, skip link, focus moved and announced on navigation.
- Contrast of at least 4.5:1 for text and 3:1 for focus and control borders, in both themes.
- Status always uses icon, text and colour together.
- Targets of at least 44 × 44 px. Respect reduced motion. Never disable zoom.
- Use native `<dialog>` for modals, closing on Esc and returning focus to the opener.
- Run axe in component and end-to-end tests, then check by keyboard and screen reader.

## 10. Quality gates

Formatting, lint with zero warnings, type check, unit and component tests, end-to-end tests against the production build, dependency audit and bundle budget.

## 11. Rules from the owner's UI agent

### Preserve what exists
- The approved theme, assets and most recent approved screens are the visual source of truth, not generic examples. If a theme file is missing, report it. Never invent a palette, or claim to match a design you have not seen.
- Existing appearance, flows, navigation, identity integration, settings and contracts stay as they are unless a change was requested.
- Get approval before changing the shared theme, global styles, a breakpoint system, a dependency or the visual direction.
- Do not change APIs, authentication, calculations, routes or stored settings in a UI task without approval.

### Theme
- One source of truth. A theme change must be possible in the theme layer, without editing components.
- No literal colours, font families, spacing, radii, shadows or unexplained z-index values in feature code. Put a justified exception in the token layer and document it.
- Cover hover, pressed, focus, disabled, selected, error, success and loading states with tokens.
- Do not add a theme mode or toggle without approval.

### Responsive test targets
These are widths to test, not breakpoints.

| Target | Width (CSS px) |
|---|---|
| Small phone | 320–375 |
| Standard phone, folded foldable | 360–430 |
| Unfolded foldable | 600–900, changing while open; respect the hinge where the platform reports it |
| Tablet portrait | 768–834 |
| Tablet landscape | 1024–1194 |
| Desktop | 1280–1920 and above |

- Respond to live window changes, orientation, safe areas and the on-screen keyboard. Never read device width once at load.
- Support 200% text size and 400% zoom without loss. Do not hide primary actions or important information on small screens or behind hover.

### Data and time
- Show times in the time zone of the selected place, with the zone and date visible. Never silently use the browser's zone for location-specific data.
- Handle daylight saving, midnight, and missing values. Cache keys include every input, such as date and place.

### States and forms
- Implement initial, loading, empty, partial, success, error with retry, offline, disabled and permission-denied states where they apply.
- Forms keep visible labels, show errors beside the field, and prevent double submission.

### Validate and report
- Test Chromium and one other supported browser; for native apps, Android and iOS. Compare screenshots with the approved UI, and update baselines only with consent.
- Report what was built, tokens reused, any hard-coded values, behaviour per screen class, commands and results, and every check **not run** with manual steps.
