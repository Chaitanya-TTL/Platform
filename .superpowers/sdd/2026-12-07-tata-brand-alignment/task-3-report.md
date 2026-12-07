# Task 3: Align discovery and investigation history

## Changed files

- `OrchestrationPlatform/frontend/features/lattice-next/discovery/DiscoveryWorkspace.tsx`
- `OrchestrationPlatform/frontend/features/lattice-next/discovery/RecentInvestigations.tsx`
- `OrchestrationPlatform/frontend/features/lattice-next/tests/discovery-workspace.test.tsx`
- `.superpowers/sdd/2026-12-07-tata-brand-alignment/task-3-report.md`

## Implementation

- Applied the scoped brand tokens to discovery search, source selection, result selection, actions, dialogs, recent investigations, and history.
- Used Electric Blue for light-theme primary actions and selection, Turquoise for dark-theme action/focus emphasis, and Deep Blue for dark surfaces. Neon Purple was not needed for these surfaces.
- Retained neutral text and semantic warning, error, and success treatments; left logos, typography, routes, shell, graph/canvas and BOM code untouched.
- Moved the discovery source-filter gaps/padding from 10px to 12px and the form top margin from 28px to 24px; kept responsive gutters and layout behavior.
- Replaced the test's implementation-class assertion with accessible search-label and source-name assertions.

## TDD evidence

- Before styling, the focused discovery test passed: 6 tests.
- Updated the existing test assertions before applying component styling. Since this is a presentation-only change with no new or changed interaction/state behavior, no artificial failing behavior assertion was added; the new semantic assertions preserve the existing accessibility/behavior contract.
- After styling, the focused discovery test passed: 6 tests.

## Validation

Commands were run from the repository root, with the working directory changed to `OrchestrationPlatform\frontend`.

1. Baseline focused test:

   Command: `Set-Location 'OrchestrationPlatform\frontend'; npm test -- features/lattice-next/tests/discovery-workspace.test.tsx`

   Output: `Test Files 1 passed (1); Tests 6 passed (6); exit code 0.`

2. Final focused test:

   Command: `Set-Location 'OrchestrationPlatform\frontend'; npm test -- features/lattice-next/tests/discovery-workspace.test.tsx`

   Output: `Test Files 1 passed (1); Tests 6 passed (6); exit code 0.`

3. Changed-file lint:

   Command: `Set-Location 'OrchestrationPlatform\frontend'; npm run lint -- features/lattice-next/discovery/DiscoveryWorkspace.tsx features/lattice-next/discovery/RecentInvestigations.tsx features/lattice-next/tests/discovery-workspace.test.tsx`

   Output: ESLint completed with exit code 0 and no diagnostics.

4. Full frontend test suite:

   Command: `Set-Location 'OrchestrationPlatform\frontend'; npm test -- --reporter=dot 2>&1 | Select-Object -Last 80; Write-Output "EXITCODE=$LASTEXITCODE"`

   Output: `Test Files 15 failed | 98 passed (113); Tests 19 failed | 562 passed | 2 skipped (583); Duration 16.51s; EXITCODE=1.` The discovery test file passed. Visible unrelated failures included two `security-hardening.test.ts` expectations, a `copilotkit-chat-surface.test.tsx` markup expectation, and a `file-copilot-conversation-store.test.ts` timeout.

5. Production build:

   Command: `Set-Location 'OrchestrationPlatform\frontend'; npm run build 2>&1 | Select-Object -Last 80; Write-Output "EXITCODE=$LASTEXITCODE"`

   Output: Next.js compiled successfully, then failed TypeScript checking in untouched Copilot/retrieval files: missing `ApplicationInventoryProjection` and `StructuredEvidenceGap` exports; implicit `group` type; unsupported `revision` property; missing `GenericFactV1.fieldLabel` (two references); and missing `lifecycleEligible` / `revisionEligible` fields. The build also reported the existing dynamic-filesystem tracing warning in `kernel/evidence/storage/evidence-storage-utils.ts`. Exit code 1.

6. Contrast review for the changed palette combinations:

   - White on Electric Blue: 12.72:1
   - Turquoise on Deep Blue: 7.46:1
   - Dark action hover (Deep Blue text on darkened Turquoise): 6.03:1
   - Steel Grey and token-muted text on White: 14.94:1 and 5.25:1
   - Token-muted text on Deep Blue: 8.73:1

   Command: `git diff --check -- 'OrchestrationPlatform/frontend/features/lattice-next/discovery/DiscoveryWorkspace.tsx' 'OrchestrationPlatform/frontend/features/lattice-next/discovery/RecentInvestigations.tsx' 'OrchestrationPlatform/frontend/features/lattice-next/tests/discovery-workspace.test.tsx'`

   Output: Exit code 0, no whitespace errors; Git emitted only its LF-to-CRLF working-copy warning.

## Self-review

- Changes are limited to the two requested discovery components and the named discovery test, plus this report.
- Kept route scope, DM Sans, responsive layout, search/history behavior, semantic statuses, logos, and unrelated working-tree edits intact.
- Full-suite and build checks remain blocked by failures in unrelated files; the focused discovery tests and changed-file lint pass.

## Round 1 follow-up

- Updated only the active search-status tone to use `text-[var(--lattice-color-electric-blue)] dark:text-[var(--lattice-color-turquoise)]`. Warning and neutral/error branches remain unchanged.
- Test command: `Set-Location 'OrchestrationPlatform\frontend'; npm test -- features/lattice-next/tests/discovery-workspace.test.tsx`
- Output:

  ```text
  ✓ features/lattice-next/tests/discovery-workspace.test.tsx (6 tests) 26ms

  Test Files  1 passed (1)
       Tests  6 passed (6)
    Duration  2.89s
  ```
