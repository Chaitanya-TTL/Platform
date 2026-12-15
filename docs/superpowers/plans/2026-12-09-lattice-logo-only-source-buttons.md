# Lattice Logo-Only Source Buttons Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Show four centered, logo-only source controls on `/lattice`, remove Teamcenter from the selector, and preserve accessible selection behavior.

**Architecture:** Keep the existing responsive source-card layout and native checkbox selection state in `DiscoveryWorkspace`. Render only Windchill, SAP, Configit, and Codebeamer, visually hide their checkboxes while keeping them keyboard-accessible, and use the provided logo files with `object-cover`.

**Tech Stack:** Next.js, React, TypeScript, Tailwind CSS, Vitest.

**Spec:** [2026-12-09-lattice-logo-only-source-buttons-design.md](../specs/2026-12-09-lattice-logo-only-source-buttons-design.md)

## Global Constraints

- Use the four existing logo assets in `frontend/public/images`.
- Keep accessible names and keyboard selection; provide visible focus on the card.
- Keep dark logo marks legible in dark mode with a white logo backing.
- Preserve selected defaults, disabled state, responsive grid, and search behavior.
- Remove Teamcenter from this selector only; do not remove its application capability elsewhere.
- Do not change other source-selection surfaces.

## Review Focus

- A source with no logo must not render as a text or fallback control: test the selector contains no Teamcenter option.
- Each supported source must use its provided logo: assert the four expected image paths.
- Logo-only must not remove assistive names: assert all four controls retain their `aria-label` and that source names are not visible card text.
- Hiding the checkbox must not make keyboard focus invisible: assert the checkbox remains present and the card has a focus-within indicator.
- Existing multi-selection behavior and responsive layout must remain intact: retain assertions for the checked Windchill/SAP defaults and the responsive grid class.

---

### Task 1: Updating the Lattice source selector

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/discovery/DiscoveryWorkspace.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/discovery-workspace.test.tsx`

**Interfaces:**
- Consumes: `LatticeSource`, `SOURCE_LABELS`, current `DiscoveryWorkspace` reducer state.
- Produces: the same selectable search-source controls and selected-source behavior, limited to Windchill, SAP, Configit, and Codebeamer.

- [x] **Step 1: Update the focused test**

Update the existing discovery workspace test to assert four source checkboxes, the four provided image paths, accessible names for all four sources, no visible source-name text, no Teamcenter control, `object-cover`, a visible keyboard-focus indicator, and the existing Windchill/SAP defaults. Keep the responsive-grid assertion.

- [x] **Step 2: Run the test and confirm it fails**

Run from `OrchestrationPlatform/frontend`:

```powershell
npm test -- features/lattice-next/tests/discovery-workspace.test.tsx
```

Expected: FAIL because the current selector still includes Teamcenter, old logo paths, and visible source names.

- [x] **Step 3: Update `DiscoveryWorkspace.tsx`**

Use the four supported source IDs as the local selector options, point `SOURCE_LOGOS` at `windchill_logo.svg`, `sap_logo.svg`, `configit_logo.webp`, and `codebeamer_logo.svg`, and render the cards with only a centered logo on a small white backing. Visually hide the native checkboxes without removing their accessible labels or keyboard behavior; give the cards a focus-within outline. Keep selected/disabled styling and the responsive grid.

- [x] **Step 4: Run the focused test**

Run:

```powershell
npm test -- features/lattice-next/tests/discovery-workspace.test.tsx
```

Expected: PASS.

- [x] **Step 5: Run lint on the changed TypeScript files**

Run:

```powershell
npm run lint -- features/lattice-next/discovery/DiscoveryWorkspace.tsx features/lattice-next/tests/discovery-workspace.test.tsx
```

Expected: no lint errors.

- [x] **Step 6: Verify the live `/lattice` selector**

Inspect the page at desktop and narrow viewport sizes. Confirm the four logos are centered without visible checkboxes or source-name text, keyboard focus is visible, Windchill/SAP remain selected, and the cards wrap responsively.
