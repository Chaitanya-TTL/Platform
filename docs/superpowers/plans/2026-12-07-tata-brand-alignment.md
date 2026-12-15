# Tata Technologies Color Alignment Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Align Lattice’s non-graph interface with the approved Tata Technologies color palette and spacing rhythm while preserving its current typography, behavior, and the rest of the platform.

**Architecture:** Add color and spacing tokens scoped to Lattice routes rather than changing global color semantics. Keep the existing DM Sans setup unchanged. Defer NewPanam Skyline integration until the approved local webfont files are available. Apply the tokens to the shared Lattice shell, discovery/history, and non-graph investigation surfaces; leave graph rendering and its controls/styles untouched.

**Tech Stack:** Next.js App Router, React, TypeScript, Tailwind CSS v4, Vitest.

**Spec:** Conversation-approved direction: balanced Tata Technologies palette; NewPanam Skyline confirmed but integration deferred by the user until its approved font files are available; Lattice canvas and graphs excluded. This plan records the implementation-level decisions and assumptions for review.

## Global Constraints

- Use Electric Blue `#0000B3` as the primary action/selection color; Turquoise `#12C6B3` as a restrained supporting accent; Neon Purple `#8468F6` only for occasional highlights; Deep Blue `#001B5B` for dark-mode surfaces; Steel Grey `#272727` and White `#FFFFFF` as the neutral anchors.
- On opaque White, do not use Turquoise or Neon Purple for normal-sized text; do not use Electric Blue as foreground on Deep Blue. Turquoise may be used on Deep Blue for contrast-safe emphasis; keep Neon Purple to large/decorative emphasis or pair it with a separately tested neutral. Recheck contrast on opacity-derived surfaces.
- Keep the existing DM Sans configuration and typography unchanged in this pass.
- Defer NewPanam Skyline loading and font-file changes until the company-approved local webfont package and weights are available. Do not download or convert font files as part of implementation.
- Preserve the current light/dark theme toggle and the existing semantic success, warning, and error colors; do not repurpose brand accents as status colors.
- Do not change Tata or product logos, banners, Lattice graph/canvas rendering, graph data encoding, graph toolbar, graph inspectors, or graph-specific styles.
- Keep non-Lattice routes, including BOM comparison, visually unchanged. Preserve existing uncommitted edits in `PlatformShell.tsx` and other dirty files.
- Keep existing layout behavior; consolidate spacing around a 4px base scale and retain current responsive gutters unless a measured usability issue requires adjustment.
- Do not add a dependency for theming, typography, or contrast checks.

## Review Focus

- Lattice theme scope leaks into BOM comparison or other routes — add a route-scope test asserting Lattice receives the brand scope and BOM comparison does not.
- Typography changes accidentally leak into the color pass — confirm the existing DM Sans setup and text hierarchy remain unchanged; NewPanam integration is out of scope.
- Turquoise or Neon Purple lacks readable contrast on a surface — check each foreground/background pairing against WCAG AA before applying it to text or controls; keep insufficient pairings decorative-only.
- Existing loading, disabled, selected, and error states become ambiguous — retain semantic status colors and verify the corresponding discovery/Copilot states after styling.
- Narrow layouts or keyboard focus regress — verify the discovery search, navigation, and chat surfaces at mobile and desktop widths with keyboard focus visible.

---

### Task 1: Add Lattice-scoped color and spacing tokens

**Files:**
- Modify: `OrchestrationPlatform/frontend/app/globals.css`

**Interfaces:**
- Consumes: the approved palette and spacing direction in this plan.
- Produces: `.lattice-brand-scope` custom properties `--lattice-color-electric-blue`, `--lattice-color-turquoise`, `--lattice-color-neon-purple`, `--lattice-color-deep-blue`, `--lattice-color-steel-grey`, `--lattice-color-white`, `--lattice-surface`, `--lattice-surface-subtle`, `--lattice-text`, `--lattice-text-muted`, `--lattice-border`, `--lattice-focus-ring`, and `--lattice-space-1` through `--lattice-space-8`.

- [ ] **Step 1: Define Lattice-only design tokens**

  Add a `.lattice-brand-scope` block in `app/globals.css`. Define the exact palette anchors above; define `--lattice-space-1` through `--lattice-space-8` as `4px`, `8px`, `12px`, `16px`, `24px`, `32px`, `48px`, and `64px`. Set light surfaces/text/border/focus values on the scope and dark overrides under `.dark .lattice-brand-scope`; derive subtle neutrals with opacity from Steel Grey or White. Do not change existing root tokens, font declarations, or graph selectors.

- [ ] **Step 2: Verify stylesheet compilation**

  Run `npm run build` from `OrchestrationPlatform/frontend`.
  Expected: build succeeds with no changes to global theme defaults, font setup, or graph CSS.

---

### Task 2: Scope the shared shell to Lattice routes

**Files:**
- Modify: `OrchestrationPlatform/frontend/components/platform-shell/PlatformShell.tsx`
- Create: `OrchestrationPlatform/frontend/components/platform-shell/PlatformShell.brand.test.tsx`

**Interfaces:**
- Consumes: `.lattice-brand-scope` from Task 1.
- Produces: a Lattice-only shell wrapper that exposes the brand scope for `/lattice`, `/item-explorer`, and `/item-360`, without applying it to `/bom-comparison`.

- [ ] **Step 1: Add the route-scope regression test**

  Render `PlatformShell` with mocked paths and assert the Lattice scope is present for `/lattice` and `/item-360`, and absent for `/bom-comparison`. Keep the test isolated from the existing untracked `app/navigation.test.tsx`.

- [ ] **Step 2: Run the test and verify it fails**

  Run: `npm test -- components/platform-shell/PlatformShell.brand.test.tsx`
  Expected: FAIL because the brand scope has not been added.

- [ ] **Step 3: Apply the route-scoped wrapper**

  Add a Lattice-route predicate and apply `.lattice-brand-scope` only to the wrapper for Lattice routes. Use the scoped surface/text tokens for the shell background, header, navigation, active item, primary accent, and focus ring. Preserve the existing sidebar behavior and all unrelated local changes in this file.

- [ ] **Step 4: Run the test**

  Run: `npm test -- components/platform-shell/PlatformShell.brand.test.tsx`
  Expected: PASS for Lattice routes and no brand scope on BOM comparison.

---

### Task 3: Align discovery and investigation history

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/discovery/DiscoveryWorkspace.tsx`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/discovery/RecentInvestigations.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/discovery-workspace.test.tsx`

**Interfaces:**
- Consumes: the shell scope and tokens from Tasks 1–2.
- Produces: branded search, source selection, result, recent-work, and history surfaces with their existing behavior intact.

- [ ] **Step 1: Pin existing discovery behavior before styling**

  Confirm the existing discovery tests cover search controls, source selection, results, recent investigations, and history. Add only a focused assertion if a changed interaction/state is not currently covered; do not add tests that merely assert color constants.

- [ ] **Step 2: Run the focused discovery tests**

  Run: `npm test -- features/lattice-next/tests/discovery-workspace.test.tsx`
  Expected: PASS before styling.

- [ ] **Step 3: Apply the palette and spacing tokens**

  Use Electric Blue for primary search/open actions, active selections, links, and focus indication; use Turquoise for restrained secondary emphasis and Neon Purple only for a distinct, non-status highlight. Do not use Turquoise or Neon Purple for normal-sized text on White; use Turquoise on dark surfaces only where contrast validates. Keep the existing DM Sans typography unchanged. Replace the existing test assertion for the `border-slate-300` implementation class with behavior/semantic assertions rather than pinning a Tailwind color class. Preserve warning/error/success semantics and all search/history interactions.

- [ ] **Step 4: Run the focused discovery tests**

  Run: `npm test -- features/lattice-next/tests/discovery-workspace.test.tsx`
  Expected: PASS with all existing discovery and history states preserved.

---

### Task 4: Align non-graph investigation chrome

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/InvestigationCopilotPanel.tsx`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotAnswerContent.tsx`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/components/ResolutionProgressPanel.tsx`
- Modify only non-graph loading/recovery wrappers: `OrchestrationPlatform/frontend/features/lattice-next/workspace/LatticeNextWorkspace.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilot-answer-content.test.tsx`

**Interfaces:**
- Consumes: the route scope and design tokens from Tasks 1–2.
- Produces: a visually consistent Copilot/chat/progress experience outside graph rendering.

- [ ] **Step 1: Run existing Copilot tests**

  Run: `npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx`
  Expected: `copilot-answer-content.test.tsx` passes. Record the known baseline failure in `copilotkit-chat-surface.test.tsx` (restored-message layout assertion); do not change unrelated message layout to mask it.

- [ ] **Step 2: Apply the palette and spacing tokens**

  Use the shared color and spacing tokens for Copilot panel surfaces, buttons, focus states, progress notifications, and non-graph loading/recovery screens. Keep the existing DM Sans typography unchanged. Preserve status colors and the existing interaction/accessibility semantics.

- [ ] **Step 3: Keep the visualization boundary unchanged**

  Do not edit `RelationshipCanvas.tsx`, `CopilotCitedGraph.tsx`, `lattice-next.css`, graph node/edge components, graph toolbar, legend, inspectors, or graph layout/encoding. In `InvestigationCopilotPanel.tsx`, limit edits to the non-graph panel chrome and leave its cited-graph sidecar unchanged. In `LatticeNextWorkspace.tsx`, limit edits to outer loading/recovery wrappers and the Copilot surface; do not change the graph subtree.

- [ ] **Step 4: Run the existing Copilot tests**

  Run: `npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx`
  Expected: no new failures; the documented restored-message layout assertion may remain failing if unchanged, while answer-content tests pass.

---

### Task 5: Verify the complete brand pass

**Files:**
- Test: `OrchestrationPlatform/frontend/components/platform-shell/PlatformShell.brand.test.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/discovery-workspace.test.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilot-answer-content.test.tsx`

- [ ] **Step 1: Run the focused regression set**

  Run from `OrchestrationPlatform/frontend`:

  ```powershell
  npm test -- components/platform-shell/PlatformShell.brand.test.tsx features/lattice-next/tests/discovery-workspace.test.tsx features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
  ```

  Expected: all tests pass except the documented, unchanged restored-message layout baseline failure; no new failures.

- [ ] **Step 2: Run lint and production build**

  Run: `npm run lint` and `npm run build`
  Expected: both pass without introducing dependencies or affecting other routes.

- [ ] **Step 3: Review Lattice in light and dark themes**

  In the browser, verify `/lattice` at desktop and mobile widths; check search, history, Copilot, progress, and recovery states; verify keyboard focus and AA contrast for every text/control pairing; confirm typography remains unchanged. Confirm `/bom-comparison` remains unchanged and that the graph/canvas visuals, toolbar, legend, inspectors, and node/edge colors are unchanged.

- [ ] **Step 4: Commit the finished brand alignment**

  Commit only the color-alignment files changed for this plan. Do not stage unrelated pre-existing modifications.
