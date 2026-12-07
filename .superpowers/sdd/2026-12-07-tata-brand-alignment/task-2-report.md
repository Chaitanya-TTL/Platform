# Task 2: Scope the shared shell to Lattice routes

## Implementation

- Added a Lattice-route predicate covering `/lattice`, `/item-explorer`, and `/item-360`; `/bom-comparison` does not match it.
- Applied `.lattice-brand-scope` only to the shared shell root on those Lattice routes.
- Used the existing scoped surface, border, text, action, and focus variables for the shell background, sidebar, header, navigation, active selection, skip link, and keyboard focus.
- Kept the shared shell's existing non-Lattice styling and layout classes on the non-Lattice branch.
- Preserved the pre-existing local BOM-comparison sidebar changes in `PlatformShell.tsx`; those hunks were intentionally left unstaged.
- Left graph/canvas components, logos, banners, theme behavior, and typography untouched.

## Tests and checks

- Required route-scope test: **passed** (4 tests). It covers all three Lattice paths and verifies that BOM comparison is not scoped.
- Existing `app/navigation.test.tsx` run alongside it: **passed** (3 tests); the untracked file was not modified.
- ESLint on the new test and shell with the pre-existing `react-hooks/set-state-in-effect` rule violations suppressed: **passed**.
- Unmodified ESLint on `PlatformShell.tsx` reports two existing `react-hooks/set-state-in-effect` errors in the local-storage and pathname effects (lines 59 and 64); these effects were not changed.
- The wider test suite was not run. Its known baseline Copilot restored-message layout failure was not rechecked.

## Self-review

- The brand scope is not applied on BOM comparison, and no new brand classes are selected for non-Lattice routes.
- The selected navigation item uses Electric Blue with white text; dark-mode hover links use Turquoise rather than Electric Blue as a foreground on Deep Blue. Focus styling uses the light/dark scoped focus token.
- Existing responsive gutters, sidebar collapse behavior, mobile navigation, accessibility labels, and skip-to-content behavior remain intact.
- No dependencies or downloaded assets were added.

## Commit boundary

Only the Task 2 brand-specific shell changes, the new route-scope test, and this report are intended for the Task 2 commit. Pre-existing user changes in `PlatformShell.tsx` and other dirty files are excluded.

## Round 1: Dark-mode secondary-text contrast

- Updated the logo subtitle and navigation details to use `text-[var(--lattice-text-muted)]` on Lattice routes and retain `text-slate-500` elsewhere.
- Added assertions for both rendered elements in both route contexts. Before the fix, the focused test failed on the missing Lattice token while the existing navigation tests and non-Lattice assertions passed.
- Verification command: `npm test -- components/platform-shell/PlatformShell.brand.test.tsx app/navigation.test.tsx`
- Verification output: **passed** — 2 test files, 9 tests.
