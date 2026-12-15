# Platform Navigation Visibility Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Hide the shared app navigation rail and mobile navigation menu wherever `PlatformShell` currently renders them.

**Architecture:** Reuse the existing `showPlatformNavigation` guard in `PlatformShell.tsx` and disable it for all shell routes. Keep the navigation implementation intact for reversibility; preserve page content, header, breadcrumbs, theme controls, and the Copilot and graph surfaces.

**Tech Stack:** Next.js App Router, React, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-07-platform-navigation-hidden-design.md`

## Global Constraints

- Hide both the desktop rail and mobile navigation menu on every `PlatformShell` route.
- Preserve the shared shell header, breadcrumbs, theme controls, and route content.
- Do not alter the Copilot conversation history, Lattice graph, or canvas.
- Keep the navigation implementation available for re-enabling; do not delete or comment out the JSX.
- Preserve unrelated worktree changes.

## Review Focus

- Lattice must not render visible navigation or its mobile open button — test `/lattice`.
- Other routes handled by `PlatformShell` must also suppress navigation — test `/item-explorer`, `/item-360`, and `/bom-comparison`.
- Hiding navigation must not remove the header or page content — assert both remain in the focused shell test.

---

### Task 1: Hide shared platform navigation

**Files:**
- Modify: `OrchestrationPlatform/frontend/components/platform-shell/PlatformShell.tsx`
- Modify: `OrchestrationPlatform/frontend/app/navigation.test.tsx`

**Interfaces:**
- Consumes: the existing `showPlatformNavigation` guard and `PlatformShell` route detection.
- Produces: no visible desktop navigation, mobile navigation dialog, or navigation-open control on any route handled by `PlatformShell`.

- [x] **Step 1: Update route coverage in the navigation test**

  Replace the Lattice assertion that currently expects a visible sidebar with `it.each` cases for `/lattice`, `/item-explorer`, `/item-360`, and `/bom-comparison`. For each, assert the navigation aside is hidden and `aria-hidden`, the mobile open button is absent, the page content remains rendered, and no sidebar left-padding class is present.

- [x] **Step 2: Run the focused test and verify the new expectations fail**

  Run from `OrchestrationPlatform/frontend`:

  ```powershell
  npm test -- app/navigation.test.tsx
  ```

  Expected: Lattice and item routes fail because navigation is currently enabled there.

- [x] **Step 3: Disable the existing navigation visibility guard**

  In `PlatformShell.tsx`, set `showPlatformNavigation` to `false`. Keep the existing guarded rail, mobile menu, open button, and content padding logic so the navigation can be re-enabled without restoring deleted JSX.

- [x] **Step 4: Run focused tests, lint, and whitespace validation**

  ```powershell
  npm test -- app/navigation.test.tsx
  npm run lint -- components/platform-shell/PlatformShell.tsx
  git diff --check
  ```

  Expected: all navigation tests pass; lint reports only the two pre-existing `react-hooks/set-state-in-effect` findings in unchanged effects; and `git diff --check` is clean.
