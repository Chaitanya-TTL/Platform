# Task 4: Align non-graph investigation chrome

## Changed files

- `OrchestrationPlatform/frontend/features/lattice-next/workspace/InvestigationCopilotPanel.tsx`
- `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx`
- `OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotAnswerContent.tsx`
- `OrchestrationPlatform/frontend/features/lattice-next/components/ResolutionProgressPanel.tsx`
- `OrchestrationPlatform/frontend/features/lattice-next/workspace/LatticeNextWorkspace.tsx`

## Implementation

- Applied the Lattice-only palette and surface, text, border, spacing, and focus tokens to the Copilot dialog/history, chat, retry/citation controls, progress panel, restored/loading screens, recovery screen, and Copilot launcher.
- Electric Blue is used for light-mode primary actions and selected conversations. Dark-mode actions and selection use Turquoise on Deep Blue. Neutral content uses Steel Grey and White; Neon Purple was not needed.
- Kept semantic success, warning, and error treatments semantic. Light-mode warning and error copy uses darker shades of the same status colors for contrast; dark-mode status treatments remain in their existing families.
- Aligned the adjusted chat input gutters and control spacing to 4px increments; preserved responsive gutters and layout behavior.
- Left DM Sans configuration and typography unchanged. The theme toggle continues to use `.dark`.
- In `LatticeNextWorkspace.tsx`, only the outer loading/restored/recovery wrappers and Copilot launcher were changed. No graph/canvas subtree, graph component, cited-graph branch, toolbar, or inspector was edited.

## TDD and baseline evidence

This is a presentation-only change; it adds no new or changed interaction/state behavior. No tests were added merely to assert color constants. The existing focused tests were run before styling and rerun after styling.

Baseline command, from `OrchestrationPlatform\frontend`:

```text
npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
```

Baseline output:

```text
Test Files  1 failed | 1 passed (2)
     Tests  1 failed | 25 passed (26)
```

`copilot-answer-content.test.tsx` passed (5 tests). The one known failure is `copilotkit-chat-surface.test.tsx > keeps the Lattice welcome hidden when the selected thread has restored messages`: the assertion expects `lattice-copilot-message-content flex min-h-0 flex-1 flex-col justify-end`, while the existing local user edit renders `lattice-copilot-message-content flex flex-col`. That exact local edit remains unchanged and is excluded from the commit.

Post-change focused command:

```text
npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
```

Post-change output:

```text
Test Files  1 failed | 1 passed (2)
     Tests  1 failed | 25 passed (26)
```

The same restored-message assertion remains the only focused failure; answer-content remains green. No message flex layout was changed to mask it.

## Validation

### Full frontend test suite

Command, run once from `OrchestrationPlatform\frontend`:

```text
npm test -- --reporter=dot 2>&1 | Select-Object -Last 120; Write-Output "EXITCODE=$LASTEXITCODE"
```

Current output summary:

```text
Test Files  14 failed | 99 passed (113)
     Tests  18 failed | 563 passed | 2 skipped (583)
Duration 9.94s
EXITCODE=1
```

The known restored-message assertion is among the failures. Other suite failures are unrelated to this presentation-only task and were not changed. The Task 3 report recorded a different prior full-suite count; this report records the current run rather than carrying that earlier count forward.

### Changed-file lint

Command:

```text
npm run lint -- features/lattice-next/workspace/InvestigationCopilotPanel.tsx features/lattice-next/workspace/CopilotKitChatSurface.tsx features/lattice-next/workspace/CopilotAnswerContent.tsx features/lattice-next/components/ResolutionProgressPanel.tsx features/lattice-next/workspace/LatticeNextWorkspace.tsx
```

Output: exit code 0; 0 errors and 12 existing unused-symbol warnings in `LatticeNextWorkspace.tsx`.

### Whitespace and contrast checks

Command:

```text
git diff --check -- OrchestrationPlatform/frontend/features/lattice-next/workspace/InvestigationCopilotPanel.tsx OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx OrchestrationPlatform/frontend/features/lattice-next/workspace/CopilotAnswerContent.tsx OrchestrationPlatform/frontend/features/lattice-next/components/ResolutionProgressPanel.tsx OrchestrationPlatform/frontend/features/lattice-next/workspace/LatticeNextWorkspace.tsx
```

Output: exit code 0, no whitespace errors. Git reported the existing LF-to-CRLF working-copy warning for `LatticeNextWorkspace.tsx`.

Contrast calculation used the existing token colors and WCAG relative-luminance ratio, including opacity-derived chat surfaces:

```text
white on Electric Blue: 12.72:1
Deep Blue on Turquoise: 7.46:1
light muted text on light subtle surface: 5.07:1
dark muted text on dark subtle surface: 7.82:1
light chat text on 5%-Steel-Grey user bubble: 13.61:1
dark chat text on 5%-White user bubble: 14.19:1
```

## Self-review

- The cited-graph JSX branch in `InvestigationCopilotPanel.tsx` is unchanged. Its surrounding dialog chrome uses the scoped palette; graph content and data are untouched.
- `LatticeNextWorkspace.tsx` diff is limited to the requested outer loading/restored/recovery wrappers and Copilot launcher; the graph subtree is unchanged.
- No changes were made to logos, `PlatformShell.tsx`, BOM comparison, graph/canvas files or CSS, graph controls, inspectors, or non-Lattice routes.
- The pre-existing `CopilotKitChatSurface.tsx` user-owned class edit is preserved exactly and was intentionally left unstaged/uncommitted.
- No dependency or typography changes were made.

## Round 1 follow-up

- Updated only `StateIcon` in `ResolutionProgressPanel.tsx`: queued uses `text-[var(--lattice-text-muted)]`; running uses Electric Blue in light mode and Turquoise in dark mode. Ready/success and failed/error classes and all state behavior are unchanged.
- No direct progress-panel test exists. No color-constant assertion was added; the requested focused Copilot regression suites were run after the change.

Focused test command, from `OrchestrationPlatform\frontend`:

```text
npm test -- features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
```

Output:

```text
copilot-answer-content.test.tsx: 5 tests passed
copilotkit-chat-surface.test.tsx: 20 passed, 1 failed
Test Files  1 failed | 1 passed (2)
     Tests  1 failed | 25 passed (26)
```

The sole failure remains the pre-existing restored-message assertion: expected `lattice-copilot-message-content flex min-h-0 flex-1 flex-col justify-end`, received the preserved local edit `lattice-copilot-message-content flex flex-col`.

Changed-file lint command:

```text
npm run lint -- features/lattice-next/components/ResolutionProgressPanel.tsx
```

Output:

```text
eslint features/lattice-next/components/ResolutionProgressPanel.tsx
Exit code 0; no diagnostics.
```
