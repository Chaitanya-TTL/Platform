# Thinking Loader Motion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a subtle, accessible, randomized label cycle to the existing Copilot thinking indicator without changing chat or AI behavior.

**Architecture:** Keep the existing spinning gradient orb and change only the label inside `Thinking` in the Kokonut chat component. Use a small pure helper to produce the approved seven-label shuffled cycle, then use a short upward fade/slide transition in a fixed-height clipped area. Stop cycling for reduced-motion preferences.

**Tech Stack:** React 19, Motion (`motion/react`), Vitest.

**Spec:** [2026-12-08-thinking-loader-motion-design.md](../specs/2026-12-08-thinking-loader-motion-design.md)

## Global Constraints

- Keep chat state, request timing, CopilotKit wiring, and AI/runtime behavior unchanged.
- Keep the existing orb; animate only its label.
- Use the approved seven labels: “Thinking”, “Considering”, “Exploring”, “Working”, “Composing”, “Formulating”, and “Putting it together”.
- Dwell near two seconds per label, with a brief upward fade/slide transition.
- Keep the label area fixed-height and clipped to prevent layout shift.
- Show static “Thinking” for reduced-motion preferences and keep the accessible status label stable.
- Use existing dependencies; add no packages.

## Review Focus

- The shuffled cycle contains all seven labels, starts with “Thinking”, and has no repeated labels; cover the sequence behavior in a focused unit test.
- Reduced-motion preference leaves the visible word static; verify this in the browser with reduced motion enabled.
- The label remains a single stable status for assistive technology while its visual text changes; assert the status markup in the focused component test.
- The animation does not change the loader row height; inspect the fixed-height clipped label in the browser.
- The cycle is scoped to the waiting indicator and is cleaned up when it unmounts; verify by completing a response in the browser and confirming no further label changes.

---

### Task 1: Animate the Kokonut thinking label

**Files:**
- Modify: `OrchestrationPlatform/frontend/components/kokonutui/ai-chat.tsx` — add the cycle helper and implement the label transition within `Thinking`.
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx` — cover the cycle helper, stable accessible status, and visible label semantics.

**Interfaces:**
- Consumes: Existing `Thinking` rendering for the submitted state; existing `MotionConfig reducedMotion="user"` and `motion/react`.
- Produces: `createThinkingLabelCycle(random?: () => number): string[]`, a deterministic-testable shuffled cycle beginning with “Thinking”, plus the same waiting indicator and status semantics with visual label updates only while it is mounted.

- [x] **Step 1: Write failing focused tests** for `createThinkingLabelCycle`: assert it starts with “Thinking”, contains each approved label exactly once, and can be tested with a deterministic random function. Also assert the thinking indicator exposes a stable `role="status"` / `aria-label="Thinking"` and marks the animated visible label as decorative.

- [x] **Step 2: Run the focused test** with `npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`; confirm it fails because the cycle helper and animated-label semantics are missing.

- [x] **Step 3: Implement `createThinkingLabelCycle(random?: () => number): string[]`** in `ai-chat.tsx`; keep “Thinking” first and Fisher–Yates shuffle the remaining approved labels using the optional random function.

- [x] **Step 4: Implement the label transition** in `Thinking`: rotate near every two seconds, animate old text up/out and new text from below/in, and keep the transition clipped to a fixed-height slot. Do not start the cycle when reduced motion is requested, and clean up its timer on unmount.

- [x] **Step 5: Verify the focused suite** with `npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`; confirm it passes.

- [x] **Step 6: Verify the full workspace suite and lint** with `npm test -- features/lattice-next/workspace` and `npx eslint components/kokonutui/ai-chat.tsx features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`; confirm no failures or lint warnings.

- [ ] **Step 7: Verify the visual behavior** in the existing local app: observe the label transition and fixed height, enable reduced motion to confirm a static label, and complete a response to confirm the cycle stops with the loader.

Execution note: Step 7 was not performed because the shared app was idle and triggering the loader would submit a real Copilot request. See the plan ledger for the verification limitation.
