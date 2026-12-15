# Platform Navigation Visibility

## Intent

Temporarily hide the shared left navigation across the platform to give the current page more room, while preserving route content and shell header controls.

## Scope

- Hide the desktop navigation rail and mobile navigation menu on every route.
- Keep the navigation implementation available for re-enabling later; use the existing visibility guard rather than commenting out JSX.
- Preserve the header, breadcrumbs, theme controls, Copilot conversation history, and Lattice graph/canvas.

## Approaches

- **Platform-wide visibility guard (chosen):** disable the existing shared navigation guard everywhere; keeps the change small and reversible.
- **Lattice-only visibility guard:** preserves navigation on other routes, but does not match the requested platform-wide scope.
- **Delete/comment out navigation markup:** removes or disables more code than needed and risks losing the existing navigation behavior.

## Verification

Check the shell on Lattice and a non-Lattice route at desktop and mobile widths; run the focused navigation tests and lint.
