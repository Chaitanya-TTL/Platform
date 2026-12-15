# Copilot Chat Polish Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Refine the thinking-label pace, composer focus treatment, and interactive cursors without changing chat or AI behavior.

**Architecture:** Keep the existing Kokonut `AIChat` component and CopilotKit integration. Change only the existing thinking timer and composer classes, and add chat-scoped CSS for focus and cursor feedback.

**Tech Stack:** React 19, TypeScript, Tailwind CSS, Vitest, local browser.

**Spec:** `docs/superpowers/specs/2026-12-08-copilot-chat-polish-design.md`

## Global Constraints

- Do not change CopilotKit, AI/runtime behavior, or request lifecycle.
- Keep keyboard focus feedback, but make the composer treatment neutral.
- Do not change cursor styling globally outside the Copilot chat.
- Add no dependencies or new interaction patterns.

## Review Focus

- **Reduced-motion preference:** preserve the existing no-cycle behavior; verify the focused chat tests still pass.
- **Pointer-focused composer:** remove the cyan textarea shadow and indigo wrapper styling; any remaining focus cue must be neutral; verify in the browser.
- **Keyboard-focused composer:** retain a visible neutral focus cue; verify with keyboard focus in the browser.
- **Dark appearance:** ensure the neutral composer focus cue remains visible in dark mode; verify in the browser.
- **Disabled controls and non-chat UI:** preserve disabled-control behavior and keep pointer styling scoped to the chat; inspect enabled and disabled cursors in the browser.

---

### Task 1: Refining Kokonut chat interaction polish

**Files:**
- Modify: `OrchestrationPlatform/frontend/components/kokonutui/ai-chat.tsx:791-1004`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx:797-985`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`

**Interfaces:**
- Consumes: Existing `AIChat` label cycle, composer, and Copilot chat root.
- Produces: The same component props and behavior, with a 2300 ms label interval, neutral composer focus feedback, and pointer cursors for enabled chat controls.

- [x] **Step 1: Confirm the current regressions before editing**

  In the browser on the local Lattice page, focus the composer by pointer and keyboard and inspect computed focus styles. Confirm the current cyan shadow/indigo treatment. Check enabled chat buttons and links report `cursor: default`; confirm a disabled send button remains `not-allowed`.

- [x] **Step 2: Write the exact timer regression test and watch it fail**

  Add `scheduleThinkingLabelCycle` coverage in `copilotkit-chat-surface.test.tsx`: with fake timers, assert the callback has not run at 2299 ms, runs once at 2300 ms, and does not run again 2300 ms after cleanup. Load the not-yet-exported helper dynamically so the red result is an assertion failure, not a module-load error.

- [x] **Step 3: Implement the timer with a testable scheduler**

  Export `scheduleThinkingLabelCycle(onAdvance: () => void): () => void` from `ai-chat.tsx`; schedule `onAdvance` every 2300 ms and return a cleanup that clears the interval. Use it in the existing effect. Keep reduced-motion handling and the existing animation unchanged.

- [x] **Step 4: Update composer focus classes**

  In `ai-chat.tsx`, replace both indigo `has-[textarea:focus-visible]` composer treatments with subtle neutral focus-visible colors, including dark-mode variants.

- [x] **Step 5: Add scoped focus and cursor rules**

  In the existing style block in `CopilotKitChatSurface.tsx`, add a selector for `.lattice-copilot-chat .lattice-kokonut-textarea:focus-visible` that removes the global cyan `box-shadow` while preserving the neutral wrapper focus cue. Add `cursor: pointer` for enabled chat buttons and links, and preserve `cursor: not-allowed` for disabled buttons. Do not edit `globals.css`.

- [x] **Step 6: Run focused regression tests**

  Run from `OrchestrationPlatform/frontend`:

  ```powershell
  npm test -- features\lattice-next\workspace\tests\copilotkit-chat-surface.test.tsx
  ```

  Expected: the timer regression and existing chat/thinking-label cases pass.

- [x] **Step 7: Verify the exact UI behavior in the browser**

  Recheck the focused composer’s computed `box-shadow` and neutral focus cue after pointer and keyboard focus, including dark appearance. Check enabled chat buttons/links report `cursor: pointer` and disabled buttons remain `not-allowed`. Confirm the implementation uses the exact 2300 ms timer value and that reduced-motion handling remains unchanged. Do not send a Copilot request for this check.
