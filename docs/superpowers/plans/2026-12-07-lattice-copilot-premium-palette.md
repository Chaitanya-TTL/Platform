# Lattice Copilot Premium Palette Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Restyle the Lattice investigation Copilot with a restrained, dark-first Tata palette and improve answer readability without changing behavior or the graph/canvas.

**Architecture:** Keep new Copilot-specific semantic color tokens separate from the existing Lattice graph palette. Apply them only to the Copilot drawer, conversation list, chat transcript, and composer; derive theme-specific tonal variants from the four selected Tata anchors. Keep the existing light/dark toggle and icon library.

**Tech Stack:** Next.js App Router, React, Tailwind CSS v4, Vitest; existing Tabler icons and browser verification, no new dependencies.

**Spec:** `docs/superpowers/specs/2026-12-07-lattice-premium-palette-design.md`

## Global Constraints

- Palette anchors: Steel Grey `#272727`, Aerospace Purple `#340635`, White `#FFFFFF`, and Deep Blue `#001B5B`.
- Use Steel Grey-derived layers in dark mode; keep light mode readable on White/light neutral surfaces. Use Deep Blue for primary actions and Aerospace Purple sparingly for secondary emphasis.
- Derive hover, pressed, selected, and disabled tones with small perceptual OKLCH changes, not a literal 100-point lightness jump; verify the rendered contrast.
- Meet WCAG AA contrast for the rendered pairings: at least `4.5:1` for normal text and `3:1` for large text and non-text control boundaries.
- Do not use the three dark anchors as adjacent surfaces without a measured tonal step or clear separator; their pairwise contrast is only `1.07:1` to `1.15:1`.
- Preserve conversation behavior, the theme toggle, DM Sans, non-Lattice routes, graph/canvas visuals and controls, and the cited-graph sidecar.
- Keep the existing Tabler icon set for this surface and add no icon dependency.
- Keep hover-only effects limited to hover-capable pointers, preserve keyboard focus, and honor reduced-motion preferences.
- Preserve unrelated local worktree changes. Full lint/build currently report pre-existing failures; do not fix unrelated code.

## Review Focus

- Answer prose must not stretch word spacing: `CopilotKitChatSurface` regression test covers left alignment.
- The selected conversation must remain visibly and semantically selected: retain `aria-current` and verify the active state in both themes.
- Dark surfaces must remain distinguishable: browser-check actual derived surface and border contrast, not just anchor colors.
- Hover, focus, disabled, and touch states must remain understandable: verify keyboard focus and desktop/mobile layouts.
- The cited graph and underlying canvas must be unchanged: inspect the sidecar and graph before/after; do not apply Copilot selectors to graph descendants.

---

### Task 1: Restore readable answer alignment

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`

**Interfaces:**
- Consumes: the existing Copilot answer markup and message renderer.
- Produces: left-aligned answer prose in the Copilot transcript, with existing citation and message behavior unchanged.

- [ ] **Step 1: Add a failing alignment regression**

  Add `keeps_answer_copy_left_aligned` in the Copilot chat surface tests. Render an assistant answer and assert the emitted `.copilot-answer-content` rule uses `text-align: left` and does not use `text-align: justify`.

- [ ] **Step 2: Run the regression and verify it fails**

  Run from `OrchestrationPlatform/frontend`:

  ```powershell
  npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx -t "keeps_answer_copy_left_aligned"
  ```

  Expected: FAIL because the current chat style justifies answer text.

- [ ] **Step 3: Apply the minimal alignment change**

  Change only the `.copilot-answer-content` alignment in `CopilotKitChatSurface.tsx` to left alignment; preserve its width, citations, and message layout.

- [ ] **Step 4: Run the focused chat regression**

  Run:

  ```powershell
  npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx
  ```

  Expected: the new alignment test passes. The previously documented restored-message layout assertion may still fail because of the preserved local edit in `CopilotKitChatSurface.tsx`; record it without changing that layout.

- [ ] **Step 5: Commit the isolated reading fix**

  Inspect both files first. Stage only this task's test and alignment hunk; `CopilotKitChatSurface.tsx` contains a preserved local layout edit, so verify `git diff --cached` excludes it. If the task hunk cannot be isolated safely, leave the change uncommitted and report why.

  ```powershell
  git diff --cached
  git commit -m "Improve Lattice Copilot answer readability"
  ```

### Task 2: Restyle the Copilot drawer with the selected palette

**Files:**
- Modify: `OrchestrationPlatform/frontend/app/globals.css`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/InvestigationCopilotPanel.tsx`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/investigation-copilot-panel.test.tsx`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilot-answer-content.test.tsx`

**Interfaces:**
- Consumes: Copilot-specific semantic tokens defined in `globals.css` and the corrected answer alignment from Task 1.
- Produces: a layered dark-first Copilot drawer in dark mode, a readable light-theme counterpart, and restrained palette-based interaction states.

- [ ] **Step 1: Run existing Copilot behavior tests before styling**

  Capture the current drawer in the running app in both themes and note the broad blue surface and bright selected-row treatment that the approved spec replaces.

  Run:

  ```powershell
  npm test -- features/lattice-next/tests/investigation-copilot-panel.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
  ```

  Expected: PASS before the visual changes.

- [ ] **Step 2: Define Copilot-local semantic tokens**

  Add an Aerospace Purple anchor and Copilot-only surface, raised-surface, text, muted-text, border, selected-state, primary-action, and focus tokens in `globals.css`. Scope the tokens with a Copilot theme class in `InvestigationCopilotPanel.tsx`; provide White/light-neutral values for light mode and Steel Grey-derived layers for dark mode. Keep existing generic Lattice tokens intact for the graph.

- [ ] **Step 3: Apply tokens to non-graph Copilot chrome**

  Use the new tokens for the panel header, conversation rail, selected/inactive conversation rows, chat surface, user message surface, citations, and composer. Keep selection semantic via `aria-current`; replace the full-surface bright selected fill with a quieter tonal surface and a clear brand marker. Use Deep Blue for primary actions and Aerospace Purple for limited secondary emphasis. Keep Copilot-specific selectors out of `CopilotCitedGraph` and the graph/canvas subtree.

- [ ] **Step 4: Add restrained interaction states and keep icons coherent**

  Use small OKLCH tone changes for hover/pressed states, clear disabled states, and a focus treatment visible in both themes. Keep the existing Tabler icon family and optical sizing; only replace an icon if a real affordance gap is found. Preserve reduced-motion behavior and contain scrolling within the drawer.

- [ ] **Step 5: Verify existing behavior and changed-file lint**

  Run:

  ```powershell
  npm test -- features/lattice-next/tests/investigation-copilot-panel.test.tsx features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
  npm run lint -- features/lattice-next/workspace/InvestigationCopilotPanel.tsx features/lattice-next/workspace/CopilotKitChatSurface.tsx
  npm run build
  git diff --check
  ```

  Expected: panel and answer-content tests pass; the chat suite has no new failure beyond the documented restored-message baseline. Changed-file lint has no new errors. The production build may still report the seven previously documented TypeScript errors; verify that this change adds none.

- [ ] **Step 6: Verify the rendered states**

  In the running app, inspect the Copilot drawer at desktop and mobile widths in light and dark themes. Check a selected and inactive conversation, long answer text/citations, composer, hover, disabled, and keyboard focus. Measure actual derived colors against WCAG AA thresholds; confirm the graph/canvas and cited-graph sidecar are visually unchanged.

- [ ] **Step 7: Commit only the Copilot visual changes**

  Inspect the worktree and stage only this task's hunks. `CopilotKitChatSurface.tsx` already contains a preserved local layout edit, so do not stage the whole file; verify `git diff --cached` excludes that pre-existing hunk before committing. If the task hunks cannot be isolated safely, leave the changes uncommitted and report why.

  ```powershell
  git add OrchestrationPlatform/frontend/app/globals.css OrchestrationPlatform/frontend/features/lattice-next/workspace/InvestigationCopilotPanel.tsx OrchestrationPlatform/frontend/features/lattice-next/tests/investigation-copilot-panel.test.tsx OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
  # Stage only the reviewed task hunks from CopilotKitChatSurface.tsx.
  git diff --cached
  git commit -m "Restyle Lattice Copilot with Tata palette"
  ```
