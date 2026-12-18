# Bidirectional Windchill Relationship Resolution Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the Copilot resolve Windchill Parts and related SAP, Configit, or Codebeamer records starting from either endpoint, using existing relationship evidence.

**Architecture:** Keep the universal relationship engine's pair-specific mappings as the single source of truth. Make query selection and factual evidence projection work from either endpoint, then carry validated mappings through the .NET runtime context so synthesis can answer from the selected side. Return all evidenced matches and preserve the canonical edge direction and provenance.

**Tech Stack:** TypeScript, Vitest, C#/.NET, xUnit.

**Spec:** [2026-12-17-bidirectional-windchill-relationship-resolution-design.md](../specs/2026-12-17-bidirectional-windchill-relationship-resolution-design.md)

## Global Constraints

- Resolve only against entities and evidence in the authorized, accepted investigation snapshot.
- Keep each pair's approved field wiring and evidence validation authoritative; do not implement a shared field-name heuristic across applications.
- Use the matching semantics already implemented by each approved field rule (trimmed exact values where specified); do not add case folding, fuzzy matching, or name/title matching to reverse lookup.
- Return every evidenced match when several exist, clearly identifying that there are multiple matches.
- If an endpoint, field value, or accepted relationship evidence is missing or invalid, return unresolved rather than guessing.
- Include the counterpart's facts only for fields requested by the query, together with the identity and relationship evidence needed to ground the answer.
- Preserve existing forward fact-scope candidate behavior for non-relationship questions; candidate scopes remain candidates and never become verified mapping evidence.
- Do not add or persist new relationship mappings, or make live source-system or model/API calls as part of reverse resolution.
- Do not add generic transitive closure, infer equality from a typed relationship, or report a path through Windchill as a direct relationship to a third application.
- Select the pair from the application and entity kind identified by the query plan, not from ID shape alone. If the starting application is not known or resolves to multiple entities, do not guess.

## Review Focus

- A target-system ID must select only its explicitly identified pair; test all three target-rooted workload plans include the pair's applications and endpoint identity fields (Task 1).
- A target identifier matching multiple Windchill Parts must return all verified links and mark the result as multiple, not pick one (Task 2).
- Candidate presence or missing/unaccepted evidence must not produce a reverse relationship or counterpart facts (Task 2).
- Configit and Codebeamer relationship evidence must retain request, snapshot, authorization, and citation bindings through the .NET contracts (Task 3).
- Configit and Codebeamer answer contexts must not promote their existing `assumed` candidate scopes to verified mappings (Task 4).

## Local Validation Note

The current environment has the .NET 10 runtime but not .NET 9. Prefix .NET test commands in PowerShell with `$env:DOTNET_ROLL_FORWARD = 'Major';` so the target framework can run; this is test-host configuration only.

---

### Task 1: Plan target-rooted pair requests

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`

**Interfaces:**
- Consumes: `QuestionInterpreter.Interpret`, `FactFieldNeedResolver.ResolveApplications`, and `FactFieldNeedResolver.ResolveFieldIds`.
- Produces: target-rooted workloads containing both Windchill and the named partner application, plus that pair's requested endpoint identity fields.

- [ ] **Step 1: Add target-rooted planning cases**

Add a table-driven `QuestionPlanningTests` case for:

| Question | Required applications | Required identity fields |
|---|---|---|
| `For SAP Material M-200, which Windchill Part is linked to it?` | `windchill`, `sap` | `windchill.part.identity`, `sap.material.material-number` |
| `For Configit Work Item 305, which Windchill Part is linked to it?` | `windchill`, `configit` | `windchill.part.identity`, `configit.work-item.native-id` |
| `For Codebeamer Requirement 1190, which Windchill Part is linked to it?` | `windchill`, `codebeamer` | `windchill.part.identity`, `codebeamer.requirement.requirement-id`, `requirement.native-id` |

Assert each interpreted workload includes both applications and every listed identity field, with no unrelated partner application.

- [ ] **Step 2: Run the focused planning tests**

Run from the repository root:

```powershell
$env:DOTNET_ROLL_FORWARD = 'Major'; dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests"
```

Expected: the tests pin the current target-rooted workload behavior; any missing pair application or identity field is exposed here.

- [ ] **Step 3: Update target-rooted pair planning**

Update `FactFieldNeedResolver` only if the new cases expose a gap, so the three target-rooted questions resolve to the pair applications and identity fields listed above. If the cases already pass, keep this task's change limited to regression coverage. Keep application selection explicit; do not infer a pair from identifier shape.

- [ ] **Step 4: Re-run the focused planning tests**

Run the same `dotnet test` command. Expected: all `QuestionPlanningTests` pass.

- [ ] **Step 5: Commit Task 1**

Commit only `FactFieldNeedResolver.cs` and `QuestionPlanningTests.cs`.

### Task 2: Resolve either endpoint from accepted relationship evidence

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-evidence-v1.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-evidence-v1.test.ts`

**Interfaces:**
- Consumes: the pair-scoped `FactEvidencePlanV1`, accepted canonical relationship evidence, and source-authoritative endpoint facts.
- Produces: canonical Windchill-to-partner mapping evidence and requested counterpart facts for SAP, Configit, and Codebeamer, regardless of which endpoint is selected.

- [ ] **Step 1: Add failing reverse-resolution service tests**

In `structured-fact-projection.test.ts`, add or retain forward-rooted regression cases for all three pairs, then add target-rooted SAP Material, Configit Work Item, and Codebeamer Requirement cases. Each direction must assert the linked endpoint is returned only when the corresponding accepted universal relationship edge exists, and that mapping output retains both endpoint IDs, field paths/values, evidence IDs, and citations.

For each pair, add a multiple-match case asserting every evidenced Windchill Part is returned and the resolution is marked ambiguous. Add negative cases for missing/unaccepted evidence, non-authoritative endpoints/facts, and edge field paths or values that do not match that pair's approved field wiring; each must produce no mapping or counterpart facts. Add a cross-pair case asserting a shared Windchill endpoint does not become an inferred direct relationship between the other applications. Preserve current forward candidate facts for non-relationship field-scope questions without representing those candidates as verified mappings.

- [ ] **Step 2: Verify the new service tests fail**

Run from `OrchestrationPlatform\frontend`:

```powershell
npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts
```

Expected: the target-rooted mapping assertions fail because current service selection only uses Windchill-rooted IDs and Configit/Codebeamer mappings are empty.

- [ ] **Step 3: Project the existing pair mappings in either direction**

Update `createFactualEvidenceService().retrieveFacts` to identify the selected endpoint from the pair-scoped plan's application, entity kind, and relationship rule; reject mismatches. Validate each edge's field paths against that pair's approved wiring and verify its values against source-authoritative endpoint facts using the existing trimmed exact semantics. Derive counterpart IDs only from verified mappings, then include requested facts for those IDs only when their evidence is source-authoritative and citation-bound. Preserve the mapping's canonical Windchill-to-partner orientation.

Add `WindchillConfigitRelationshipMappingEvidenceV1` following the existing Codebeamer mapping-evidence shape. Extend Configit and Codebeamer resolution states to represent `resolved` and `ambiguous` results, while retaining the existing unresolved/not-applicable states. Candidate-only results do not count as mappings.

- [ ] **Step 4: Verify the service and evidence-contract tests**

Run from `OrchestrationPlatform\frontend`:

```powershell
npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/contracts/factual-evidence-v1.test.ts
```

Expected: both files pass, including all three pairs in both directions, every ambiguous match, invalid/unaccepted evidence rejection, and the existing candidate-scope regressions.

- [ ] **Step 5: Commit Task 2**

Commit only the factual evidence service, evidence contract, and their two test files.

### Task 3: Bind Configit and Codebeamer mappings through runtime contracts

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillConfigitRelationshipContext.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: Task 2's Configit/Codebeamer mapping evidence and resolution states, plus the existing SAP evidence contract.
- Produces: bound Configit and Codebeamer mapping collections through `FactEvidenceRetrievalResult`, `ContextCompilationInput`, and `ContextPackage`, tied to the same investigation snapshot and authorization as their facts.

- [ ] **Step 1: Add failing mapping-binding tests**

Add tests proving valid Configit and Codebeamer mappings reach context compilation only when the mapping contains the query-selected endpoint: a Windchill selection must match the canonical source endpoint; a partner-system selection must match the canonical target endpoint. Missing or ambiguous selected endpoints, mismatched investigation/snapshot/authorization/request/trace binding, missing endpoint evidence, noncanonical mapping application tokens, and nonmatching values must be rejected. Verify pair-specific trimmed-exact value semantics, `resolved` and `ambiguous` states requiring corresponding bound mappings, and `assumed` remaining candidate-only.

- [ ] **Step 2: Run the focused runtime tests**

Run from the repository root:

```powershell
$env:DOTNET_ROLL_FORWARD = 'Major'; dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerServiceTests"
```

Expected: the new mapping propagation/binding tests fail before implementation.

- [ ] **Step 3: Carry and validate Configit mappings**

Add the Configit mapping evidence record and `WindchillConfigitRelationshipMappings` properties to the fact retrieval result, compilation input, and context package. Implement `GetBoundCodebeamerRelationshipMappings` in `ImpactAnswerService` and `GetBoundFactCodebeamerRelationshipMappings` in `ContextCompiler`, which currently return empty collections; add the analogous `GetBoundConfigitRelationshipMappings` and `GetBoundFactConfigitRelationshipMappings`. In both runtimes, bind the selected entity to the canonical source endpoint when the selected system is Windchill, or to the canonical target endpoint when it is the partner system; reject unresolved/ambiguous selected entities. Match mapping application tokens to the exact canonical pair IDs, and apply each pair's trimmed-exact value rule when comparing mapping values with endpoint facts. Update Configit and Codebeamer resolution validation to accept `resolved` and `ambiguous` only with matching bound mappings, preserving request and evidence bindings.

- [ ] **Step 4: Re-run the focused runtime tests**

Run the same `dotnet test` command. Expected: valid Configit and Codebeamer evidence is retained and invalidly bound mapping evidence is excluded.

- [ ] **Step 5: Commit Task 3**

Commit only the Configit contract, Configit/Codebeamer mapping propagation and binding code, and corresponding tests.

### Task 4: Expose verified bidirectional links to answer synthesis

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillConfigitRelationshipContext.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillConfigitRelationshipContextBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillCodebeamerRelationshipContextBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillSapRelationshipContextBuilderTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillConfigitRelationshipContextBuilderTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillCodebeamerRelationshipContextBuilderTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs`

**Interfaces:**
- Consumes: bound pair mappings and resolution states from Tasks 2–3, plus the query's selected application and requested field IDs.
- Produces: answer-pack relationship contexts containing all verified mappings and only the requested, provenance-bound counterpart facts.

- [ ] **Step 1: Add failing context-builder tests**

For SAP, Configit, and Codebeamer, test that a target-rooted query retains the canonical Windchill-to-partner mapping, requested Windchill counterpart facts, and source/target evidence. Test that multiple mappings remain present with an ambiguous status, while an `assumed` candidate-only result is not described as a verified mapping.

Add an answer-pack test proving Configit mappings and facts survive packaging alongside the existing SAP and Codebeamer contexts.

- [ ] **Step 2: Run the focused context tests**

Run from the repository root:

```powershell
$env:DOTNET_ROLL_FORWARD = 'Major'; dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~WindchillSapRelationshipContextBuilderTests|FullyQualifiedName~WindchillConfigitRelationshipContextBuilderTests|FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests"
```

Expected: reverse-context, multiple-match, or Configit packaging assertions fail before implementation.

- [ ] **Step 3: Build evidence-backed answer contexts**

Have the Configit builder consume the bound mapping evidence added in Task 3. Have the Codebeamer builder consume its existing mapping evidence instead of constructing an empty mapping list. Ensure SAP, Configit, and Codebeamer contexts include mappings and requested counterpart facts for resolved or ambiguous evidence, without upgrading candidate-only `assumed` scopes to verified relationships.

- [ ] **Step 4: Re-run the focused context tests**

Run the same `dotnet test` command. Expected: all three pair contexts and the answer pack preserve both-direction relationship evidence and all verified matches.

- [ ] **Step 5: Commit Task 4**

Commit only the runtime context builders, answer-pack propagation, contracts, and corresponding tests.

## Final Verification

- From `OrchestrationPlatform\frontend`, run:

```powershell
npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/contracts/factual-evidence-v1.test.ts features/lattice-next/plm-brain/universal/tests/universal-relationship-engine.test.ts
```

- From the repository root, run:

```powershell
$env:DOTNET_ROLL_FORWARD = 'Major'; dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~WindchillSapRelationshipContextBuilderTests|FullyQualifiedName~WindchillConfigitRelationshipContextBuilderTests|FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests"
```

- The previous full frontend run reported 19 failed tests across 15 files, 686 passed, and 2 skipped; there is no pre-change full-suite run to establish a baseline. Report this status separately and do not attribute those failures to this feature without evidence.
