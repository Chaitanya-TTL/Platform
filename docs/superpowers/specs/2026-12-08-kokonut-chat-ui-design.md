# Kokonut chat UI design

## Intent

Bring Kokonut UI's AI Chat conversation layout and interactions to the Lattice
Copilot while preserving the existing CopilotKit chat system.

## Goals

- Use the Kokonut AI Chat source as the UI starting point rather than recreating
  its visual design from scratch.
- Keep CopilotKit/AG-UI responsible for messages, submission, streaming,
  thread persistence and selection, and run state.
- Preserve Lattice-specific answer rendering, citation/evidence-panel actions,
  user-message editing, and current error/archived states.
- Limit changes to frontend presentation and interaction wiring already owned
  by the current chat surface.

## Non-goals

- No changes to AI prompts, runtime, backend, models, or chat architecture.
- Do not add AI SDK `useChat` or replace CopilotKit's message and thread flow.
- Do not copy Kokonut's demo conversation into the product.

## Approaches

- Replace the existing CopilotKit surface with Kokonut's standalone AIChat:
  simplest initial drop-in, but changes the existing chat presentation boundary
  and risks losing current Lattice behaviors. Rejected.
- Use Kokonut's component source as the presentation starting point within the
  existing CopilotKit surface. Keep the CopilotKit provider and chat wrapper,
  and mount Kokonut AI Chat as the custom `chatView` renderer with controlled
  messages, status, composer, and existing Lattice callbacks. Chosen to meet
  the UI-only requirement.

## Constraints and implementation calls

- The existing CopilotKit surface remains the source of truth for chat state and
  callbacks.
- Preserve Kokonut's conversation layout and interaction styling while adapting
  message rendering and actions to the existing Lattice answer/citation model.
- Keep all changes within the frontend.

## Implementation contract

- Keep CopilotKit as the only source of conversation and run state.
- Render validated assistant answers through `CopilotAnswerContent`, adding
  only the existing evidence-panel action to Kokonut's copy and rating actions.
- Keep the composer controlled by the existing CopilotKit submit/edit handlers;
  archived and connecting states stay read-only.
- Keep the stop control synchronized to CopilotKit's live run state without
  showing a stale thinking indicator for a restored thread.
- Keep retry outside Kokonut's generic retry action, behind the existing safe
  failure and billing gate.
