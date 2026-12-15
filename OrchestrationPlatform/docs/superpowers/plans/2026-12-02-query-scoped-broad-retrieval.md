# Query-Scoped Broad Retrieval Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Reduce broad explicit-topic cross-application context by retrieving every source-backed record linked to exact matching topic evidence, without arbitrary caps.

**Architecture:** Mark supported cross-application representation questions as explicitly topic-scoped. Reuse the protected source-evidence route’s exact concept matching and expose whether it actually matched; only then scope fact and application-participation retrieval to the union of canonical entity IDs on all matching passages. Preserve the existing broad fallback when no match or no linked entity IDs exist.

**Tech Stack:** .NET 10 / C#, TypeScript, Next.js route handlers, Vitest, xUnit, existing source-evidence and PLM Brain contracts.

**Spec:** `docs/superpowers/specs/2026-12-02-query-scoped-broad-retrieval-design.md`

## Global Constraints

- Keep narrow-question behavior and the provider model, deployment, timeout, retry policy, and default concurrency unchanged.
- Apply topic scoping only when a supported explicit topic and requested applications are present, concept matching succeeds, and matched records contain canonical entity IDs.
- Preserve every matching source passage and every fact/participation record linked to the full resolved entity-ID set; do not rank, cap, truncate, or omit records within that scope.
- If no match or no linked IDs exist, retain the current investigation-wide fallback and report that the scope was not narrowed.
- Preserve authorization, snapshot/request binding, provenance, source text, material caveats, and final citation resolution.
- Exhaustive investigation-wide requests remain investigation-wide; do not claim the 20-second target unless live replay verifies it.

## Review Focus

- Topic extraction must not mistake application names or prompt wording for the subject; test the four-app Steering wording and an exhaustive summary.
- Concept matches must be exhaustive, not top-K; test that every matching record is returned.
- A no-match result must be explicitly unscoped and retain the current broad fallback; test route diagnostics and runtime behavior.
- Missing canonical IDs must not create an empty successful answer; test fallback to the original plans.
- Existing narrow retrieval and authorization/snapshot bindings must remain unchanged; retain their focused regressions.

---

### Task 1: Plan explicit cross-application topics

**Files:**
- Modify: `Lattice.AI.Runtime.Contracts/Requests/QuestionWorkloadPlan.cs`
- Modify: `Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Test: `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`

**Interfaces:**
- Consumes: `QuestionInterpretation`, requested source applications, and the original question.
- Produces: `QuestionWorkloadPlan.IsExplicitCrossApplicationTopic` (default `false`) and `QuestionWorkloadPlan.Concepts` containing the captured topic for the supported representation form.

- [ ] **Step 1: Write failing classification tests**

Add `Interpret_ExtractsExplicitTopicForCrossApplicationRepresentationQuestion` for “How is Steering represented across SAP, Configit, Windchill, and Codebeamer?”; assert the topic is exactly `Steering`, the explicit-topic flag is true, and all four requested applications remain present.

Add `Interpret_DoesNotExtractTopicForExhaustiveInvestigationSummary`; assert the explicit-topic flag is false and no inferred topic is added for “Summarize everything captured in this Steering investigation.”

- [ ] **Step 2: Run the tests and verify failure**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests"`

Expected: FAIL because the plan has no explicit-topic marker and the representation form does not produce a concept.

- [ ] **Step 3: Implement supported topic extraction**

Add the boolean init property to `QuestionWorkloadPlan`. In `QuestionWorkloadPlanner`, extract the non-greedy topic before “represented across” only when at least two source applications are explicit, the request is not exhaustive, and existing source-passage concept extraction did not apply.

- [ ] **Step 4: Run the focused planner tests**

Run the same `QuestionPlanningTests` command.

Expected: PASS, including the existing exact-field, source-passage, and impact-planning cases.

### Task 2: Scope all linked retrieval after confirmed concept matching

**Files:**
- Modify: `frontend/app/api/internal/v1/investigations/[investigationId]/source-evidence/route.ts`
- Test: `frontend/app/api/internal/v1/investigations/[investigationId]/source-evidence/route.test.ts`
- Modify: `Lattice.AI.Runtime/Evidence/PlmBrainServiceContracts.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Evidence/SourceEvidenceRecords.cs`
- Modify: `Orchestration.API/AI/Adapters/PlmBrainSourceEvidenceRetriever.cs`
- Test: `Lattice.AI.Runtime.Tests/SourceEvidence/PlmBrainSourceEvidenceRetrieverTests.cs`
- Modify: `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: Task 1’s `QuestionWorkloadPlan.IsExplicitCrossApplicationTopic`, the existing source-evidence `QuestionWorkloadPlan`, and each returned passage’s `CanonicalEntityIds`.
- Produces: `PlmBrainSourceEvidenceResponse.QueryDiagnostics` and `SourceEvidenceRetrievalDiagnostics` carrying `ConceptFilterApplied` and `ConceptMatchCount`; for confirmed explicit-topic matches, fact/application-context plans carry the sorted distinct union of linked entity IDs.

- [ ] **Step 1: Write failing route and retriever diagnostics tests**

Add route tests for (a) returning every concept-matching record with `conceptFilterApplied: true` and its match count, and (b) preserving broad fallback with `conceptFilterApplied: false` when no concept matches. Add a retriever test asserting the query diagnostics map into `SourceEvidenceRetrievalResult.Diagnostics`.

- [ ] **Step 2: Run the route and retriever tests**

Run:

```powershell
cd OrchestrationPlatform\frontend
npm test -- "app/api/internal/v1/investigations/[investigationId]/source-evidence/route.test.ts"
```

Run the .NET selection:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~PlmBrainSourceEvidenceRetrieverTests"
```

Expected: FAIL because query-match diagnostics are not returned or mapped.

- [ ] **Step 3: Add explicit query-match diagnostics**

In the protected source-evidence route, return `queryDiagnostics.conceptFilterApplied` only when at least one requested concept matched, and `queryDiagnostics.conceptMatchCount` as the number of matching records. Keep returning every matching record; preserve the existing no-match broad fallback. Add the typed response/retrieval diagnostic properties and map them in `PlmBrainSourceEvidenceRetriever`.

- [ ] **Step 4: Write failing runtime scope tests**

Add `AnswerAsync_BroadExplicitTopicScopesFactsAndParticipationToEveryMatchedEntity` asserting that confirmed concept matches pass the sorted distinct union of all passage `CanonicalEntityIds` into both fact and application-context retrieval, while retaining every matched passage.

Add `AnswerAsync_BroadExplicitTopicWithoutConfirmedLinkedMatchesRetainsInvestigationScope` asserting no-match and empty-ID results preserve the original empty linked-entity filters.

- [ ] **Step 5: Run the runtime tests and verify failure**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~PlmBrainSourceEvidenceRetrieverTests"
```

Expected: the new scope assertions fail while existing retrieval and citation behavior remains covered.

- [ ] **Step 6: Implement guarded entity-scope propagation**

In `ImpactAnswerService`, derive linked IDs only when the workload marks an explicit cross-application topic and source-evidence diagnostics confirm matching; require at least one nonblank canonical ID. Apply the same sorted distinct set to the fact and application-context plans only when their existing linked-entity lists are empty. Emit only `conceptFilterApplied`, matched-passage count, and linked-entity count in telemetry. On every other outcome, use the original plans unchanged.

- [ ] **Step 7: Run focused runtime and route tests**

Run both commands from Steps 2 and 5.

Expected: PASS with no changes to narrow queries, no-match fallback, authorization, snapshot binding, or citation resolution.

### Task 3: Verify the replay and record measured outcomes

**Files:**
- Modify: `docs/superpowers/specs/2026-12-01-broad-copilot-answer-latency-design.md`
- Modify: `docs/superpowers/specs/2026-12-02-query-scoped-broad-retrieval-design.md`
- Modify: `.superpowers/sdd/2026-12-01-lossless-map-payload-compaction/progress.md`

- [ ] **Step 1: Build and run the focused runtime regression set**

Run:

```powershell
dotnet build OrchestrationPlatform\Lattice.AI.Runtime\Lattice.AI.Runtime.csproj --no-restore
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~PlmBrainSourceEvidenceRetrieverTests|FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"
```

Expected: build succeeds and the selected tests pass.

- [ ] **Step 2: Run the focused frontend route test**

Run the `npm test` command from Task 2, Step 2.

Expected: all source-evidence route tests pass.

- [ ] **Step 3: Replay the fixed four-application question**

Rebuild/restart the Development API and UI, use a fresh conversation on Steering revision 1, and submit the exact question from Task 1. Capture submission-to-rendered-completion time, concept-match state, passage/entity/fact/participation counts, map work-item/token counts, provider outcomes, and resolved citations. Do not retry repeatedly or change model, deployment, timeout, the no-match fallback, or concurrency.

- [ ] **Step 4: Record the result honestly**

Append the baseline and post-change measurements to the broad latency design, update this design’s acceptance status, and update the SDD ledger. Record failures or a result over 20 seconds as misses; do not assert success based only on token reduction or unit tests.
