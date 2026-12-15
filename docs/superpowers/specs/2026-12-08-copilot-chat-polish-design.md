# Copilot Chat Polish Design

## Intent

Make the Copilot chat's thinking state, focused composer, and clickable controls feel more deliberate without changing chat behavior.

## Goals

- Keep the existing thinking indicator and move between its labels every 2.3 seconds.
- Replace the composer’s indigo focus treatment with a subtle neutral focus-visible treatment; keep keyboard focus visible.
- Show a pointer cursor for enabled buttons and links within the Copilot chat. Disabled buttons retain a not-allowed cursor.

## Non-goals

- Change CopilotKit, AI/runtime behavior, or request lifecycle.
- Remove keyboard focus feedback or alter focus behavior.
- Change cursor styling globally outside the Copilot chat.
- Add dependencies or new interaction patterns.

## Constraints

- The word cycle and composer styles live in the existing Kokonut chat component.
- Copilot-specific actions and shared chat controls must receive consistent cursor feedback.
- The blue composer treatment comes from a global `textarea:focus-visible` cyan shadow and local indigo focus styles. Override both only for the Kokonut composer.

## Approaches

- **Keep a keyboard focus indicator, but make it neutral (selected):** preserves keyboard usability while removing the strong blue treatment.
- **Remove the focus indicator entirely (not selected):** removes the unwanted color but makes keyboard focus harder to locate.
- **Add cursor styles to buttons one by one (not selected):** misses future and shared controls; a chat-scoped rule covers all enabled buttons and links consistently.

## Implementation notes

- Set the label dwell to exactly 2300 ms; keep the existing transition and reduced-motion behavior.
- Remove the global cyan shadow from the composer textarea and replace local indigo focus styling with a subtle neutral cue, only for keyboard-visible focus.
- Scope pointer cursors to enabled buttons and links under the Copilot chat; preserve a not-allowed cursor for disabled buttons.
