# Thinking Loader Motion Design

## Intent

Make the Copilot waiting state feel less static with a restrained word transition, while keeping the existing loader and chat behavior intact.

## Goals

- Keep the existing gradient orb and animate only its label.
- Cycle through seven neutral labels in shuffled order without immediate repeats: “Thinking”, “Considering”, “Exploring”, “Working”, “Composing”, “Formulating”, and “Putting it together”.
- About every two seconds, fade and slide the current label up while the next enters from below.
- Keep the label area a fixed height to prevent layout shift.
- Respect reduced-motion preferences by showing a steady “Thinking” label.
- Keep the accessible status text stable so assistive technology does not announce every visual label.

## Non-goals

- Change CopilotKit, chat state, AI/runtime behavior, or request timing.
- Present labels as real pipeline phases or claim progress such as searching or validating.
- Replace the existing orb or add new dependencies.

## Constraints

- The loader is rendered only while the chat is waiting for its first assistant response.
- Use the existing Motion dependency and styling conventions.
- Stop the word cycle when the loader unmounts.

## Approaches

- **Keep the orb and animate only its label (selected):** adds the requested motion while preserving the existing visual cue and layout.
- **Replace the loader or show detailed pipeline steps (not selected):** replacement discards an established cue; detailed steps would imply phase telemetry the UI does not receive.

## Open to the implementer

- Choose transition timing and easing within the existing restrained motion style, keeping the dwell near two seconds and the transition short enough not to distract.
