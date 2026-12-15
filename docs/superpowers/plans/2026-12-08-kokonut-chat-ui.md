# Kokonut Chat UI Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Apply Kokonut UI's AI Chat presentation to the existing Lattice Copilot without changing its chat or AI architecture.

**Architecture:** Keep CopilotKit/AG-UI as the source of truth for messages, thread state, submission, and run state. Mount Kokonut's AI Chat as the custom `chatView` renderer, adapting the existing `ChatViewProps` into controlled messages, status, composer, and callbacks. Do not add AI SDK `useChat`.

**Tech Stack:** Next.js 16, React 19, CopilotKit v2, AG-UI, Tailwind CSS v4, Kokonut UI, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-08-kokonut-chat-ui-design.md`

## Global Constraints

- Frontend presentation and interaction changes only; no AI prompts, runtime, backend, or model changes.
- Preserve existing CopilotKit state, callbacks, thread persistence, streaming, errors, archived behavior, answer rendering, citation/evidence panel, and user-message editing.
- Use Kokonut's `@kokonutui/ai-chat` source as the UI starting point; do not retain its demo data or introduce AI SDK `useChat`.
- Reuse installed `motion` and `cn`; add only any dependency required by the registry component.

## Review Focus

- Empty and restored threads must show Lattice content, never Kokonut demo messages; pin this in the chat-surface test.
- Submitted and streaming states must reflect CopilotKit run state and keep the latest turn/jump behavior correct; pin both status mappings in the chat-surface test.
- Validated answer text must continue through Lattice markdown rendering, with citation markers hidden and the evidence action opening the current support panel; pin in the chat-surface test.
- Archived or connecting conversations must not allow sending or editing; retain and extend the existing archived/connecting assertions.
- Retry must retain the existing safe failure and billing gate rather than allowing unrestricted re-runs; retain the existing retry-control tests.

---

### Task 1: Adapting Kokonut Chat UI to CopilotKit

**Files:**
- Create: `OrchestrationPlatform/frontend/components/kokonutui/ai-chat.tsx` via the Kokonut shadcn registry.
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`
- Modify dependency manifest/lockfile only if the registry requires a package not already installed.

**Interfaces:**
- Consumes: CopilotKit's existing `Message[]`, `isRunning`, `isConnecting`, `handleSubmit`, validated `CopilotAnswerContext`, and citation/edit callbacks.
- Produces: The Kokonut conversation presentation controlled by CopilotKit's messages and state; sends and existing Lattice actions continue through their current handlers.

- [x] **Step 1: Install Kokonut's generated AI Chat source** from the configured registry. This generated source is not yet connected to the product.

Run: `Set-Location OrchestrationPlatform\frontend; npx shadcn@latest add @kokonutui/ai-chat`

Expected: `components/kokonutui/ai-chat.tsx` is added and the registry-required dependencies are recorded without replacing existing configuration.

- [x] **Step 2: Add focused failing assertions** in `copilotkit-chat-surface.test.tsx` for mapping restored user/assistant messages into the Kokonut UI without demo content, submitted/streaming status mapping, and preserving the Lattice citation and edit actions.
- [x] **Step 3: Run the focused test and confirm it fails** because the current surface still renders the existing chat UI.

Run: `Set-Location OrchestrationPlatform\frontend; npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`

Expected: FAIL in the new Kokonut presentation and prop assertions; existing chat-surface tests remain otherwise unchanged.

- [x] **Step 4: Adapt the installed UI within `CopilotKitChatSurface.tsx`** to consume existing CopilotKit messages and status, route submit through `handleSubmit`, and preserve the existing Lattice answer renderer, citation/evidence action, user edit action, and safe retry control. Do not introduce independent chat state or an AI SDK hook.

- [x] **Step 5: Run the focused chat-surface test** and verify all existing and new assertions pass.

Run: `Set-Location OrchestrationPlatform\frontend; npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`

Expected: PASS, including restored-thread, archive, citation, editing, and retry-safety cases.

- [x] **Step 6: Lint the changed frontend files.**

Run: `Set-Location OrchestrationPlatform\frontend; npx eslint features/lattice-next/workspace/CopilotKitChatSurface.tsx features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx components/kokonutui/ai-chat.tsx`

Expected: PASS with no lint errors.

- [x] **Step 7: Run workspace regression tests and inspect the rendered chat in the existing local browser.**

Expected: Workspace tests pass; restored conversation shows Kokonut's message/actions/composer while answer citations remain in the evidence panel.

Verification note: targeted ESLint passed and workspace tests passed (40 tests). `npx tsc --noEmit` still reports errors in unrelated copilot contract/retrieval files; it reported no errors in the changed chat files.
