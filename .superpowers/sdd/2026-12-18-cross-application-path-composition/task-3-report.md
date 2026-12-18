# Task 3 Implementation Report

## Status
Completed Task 3 and committed the frontend legacy fallback changes as `c8bc069` (`feat: compose legacy cross-application paths`). Existing unrelated Responses-v1 work remains unstaged/uncommitted and was not included.

## Implementation
- `factual-evidence-service.ts` now recognizes only the supported SAP/Configit, SAP/Codebeamer, and Configit/Codebeamer application pairs (with optional Windchill in the application set).
- For those pair requests, it retrieves both Windchill constituent edges from accepted universal evidence. Both edges must be accepted, domain-owner-confirmed, source-authoritative, verified against approved field wiring and authoritative projected facts, and retain endpoint evidence/citations.
- Broad requests include every complete shared-Windchill anchor. Explicit entity/native-ID scopes constrain the mappings to the requested endpoints; mismatched anchors and incomplete pairs yield no exposed path mappings. Existing one-hop retrieval remains on its original path for non-cross-pair requests.
- `context-builder.ts` limits supported cross-application connection requests to existing one-hop paths plus valid two-edge paths whose sole intermediate is Windchill and whose endpoints match the requested pair. Disconnected/malformed paths and deeper paths are omitted; impact chains are not presented as causal evidence for these connection requests.
- Kept the existing ontology evaluator and graph generation unchanged; no arbitrary-depth traversal or model invocation was added.
- Preserved and committed the three in-scope test-file edits already present in the checkout.

## Validation
Ran from `OrchestrationPlatform\frontend`:

`npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/tests/copilot-relationship-flow.test.ts features/lattice-next/tests/impact-path-generation.test.ts`

Result: 78 passed, 3 failed (81 total). The cross-application evidence-service regression, Windchill-only two-edge context regression, and impact-path generation cases pass. The three remaining failures are unrelated existing assertions in `copilot-relationship-flow.test.ts`:
1. `keeps a general summary investigation-wide across disconnected relationships` — expected 3 selected entities, got 4.
2. `keeps application-connection questions investigation-scoped` — expected 2 relationships, got 7.
3. `retains relationship and impact artifacts in the brief, prompt, and validated answer` — serialized payload contains the restricted-attribute sentinel.

`git diff --check` passed for the five committed files. Targeted ESLint reported no errors; it emitted one existing warning at `context-builder.ts:71` (`_max` unused). No full suite or live calls were run.

## Commit scope
The commit contains only the two production files and three requested tests. Responses-v1 edits, unrelated plan/spec files, and this report remain outside the commit.

## Review Round 1 Fix

### Root-cause corrections
- `context-builder.ts`: for supported cross-application path requests, one-hop relationship paths are now filtered to the requested partner-pair endpoints and exact endpoint scope. Two-edge filtering and normal non-cross-pair one-hop behavior remain unchanged.
- `factual-evidence-service.ts`: the cross-pair-only relationship-mapping branch now contains only Windchill/SAP, Windchill/Configit, or Windchill/Codebeamer constituent mappings applicable to the requested pair. Stock, causal, and direct-change mapping arrays are excluded from synthesis on cross-pair requests.

### Focused regression cases
- Added an unrelated SAP/Configit one-hop path to `copilot-relationship-flow.test.ts` and asserted it is omitted for a Configit/Codebeamer request while a normal relationship question retains an existing one-hop path.
- Extended `structured-fact-projection.test.ts` with SAP movement and Windchill change-notice fixtures around the cross-pair test and asserted change/movement entities do not enter cross-pair `relationshipMappings`.

### Red evidence
Before the production fix:
- One-hop regression:

  `npm test -- features/lattice-next/tests/copilot-relationship-flow.test.ts -t "keeps complete Windchill-mediated"`

  Result: 1 failed, 5 skipped. The new assertion failed because `fixture:path:unrelated-sap-configit-one-hop` was present in the cross-pair context.
- Cross-pair mapping regression:

  `npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts -t "returns only complete verified Windchill-mediated"`

  Result: 1 failed, 69 skipped. The assertion failed because change/movement-unrelated mapping entities were still present in the cross-pair response.

### Green evidence
After the production fix:
- `npm test -- features/lattice-next/tests/copilot-relationship-flow.test.ts -t "keeps complete Windchill-mediated"`: 1 passed, 5 skipped.
- `npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts -t "returns only complete verified Windchill-mediated"`: 1 passed, 69 skipped.

### Exact focused final command
Ran from `OrchestrationPlatform\frontend`:

`npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/tests/copilot-relationship-flow.test.ts features/lattice-next/tests/impact-path-generation.test.ts`

Exact result: 78 passed, 3 failed, 81 total.

Remaining known failures:
1. `keeps a general summary investigation-wide across disconnected relationships` — expected 3 selected entities, got 4.
2. `keeps application-connection questions investigation-scoped` — expected 2 relationships, got 7.
3. `retains relationship and impact artifacts in the brief, prompt, and validated answer` — serialized payload contains the restricted-attribute sentinel.

No full suite or live APIs were run. `git diff --check` passed.
