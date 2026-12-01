# Question-Aligned Retrieval Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Avoid broad and unrelated retrieval for supported narrow questions when the requested evidence is sufficient, while retaining the existing broad fallback and answer behavior.

**Architecture:** Retrieve the evidence required by eligible narrow workload categories first and compile it through the existing context compiler. Add an explicit result signal for successful narrow compilation; only then defer the broad graph and unrelated fallback retrieval. If the narrow attempt is insufficient, reuse its results, retrieve the existing broader evidence, and compile as before. Let the protected application-context route supply its own accepted-snapshot versions when a narrow-first caller has no graph binding.

**Tech Stack:** .NET 10/C#, ASP.NET Core, Next.js route handlers, TypeScript, Vitest, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-01-question-aligned-retrieval-design.md`

## Global Constraints

- Do not add top-k selection, evidence/fact/stage/answer caps, ranking cutoffs, or any new answer-dropping gate.
- Do not remove relationships, source records, or evidence from ingestion.
- Do not change authorization behavior, answer schema, prompts, model selection, or citation resolution.
- Do not change broad, exhaustive, relationship/impact, or unsupported/follow-up workload behavior in this step.
- Do not use a pre-ingestion application regex.
- When broadening is needed, invoke the existing broader retrieval paths and compile the complete evidence as before.

## Review Focus

- **Empty or unavailable fact evidence:** retain the current exact-fact graph/source fallback; cover in `AnswerAsync_BroadensToGraphAndSourceWhenExactFactRetrievalIsEmpty` and the existing `AnswerAsync_ContinuesToModelWhenRequestedRetrieverFails` failure theory.
- **Empty or unavailable source passages:** invoke broad fallback and still answer from broader evidence where available; add tests in `ImpactAnswerServiceTests`.
- **Empty or unavailable application participation:** invoke broad fallback and preserve current application-coverage behavior; add tests in `ImpactAnswerServiceTests`.
- **Mixed narrow categories with only partial evidence:** do not accept a partial narrow context; prove the missing category triggers broad fallback in `ImpactAnswerServiceTests`.
- **Versionless and version-bound application-context requests:** derive versions only for unbound requests, preserve exact supplied-version matching and authorization/request/trace binding; cover with `allowsAnUnboundApplicationContextRequestAndPreservesAuthorization`, `passesPairedCallerVersionsThrough`, and `rejectsPartiallyBoundApplicationContextRequest`.
- **Same-application ambiguous field alias:** preserve all matching field IDs for a single alias when candidates share one source application; cover with `Interpret_PreservesSameApplicationCandidatesForAmbiguousAlias`.

---

### Task 0: Preserve Same-Application Alias Candidates

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`

**Interfaces:**
- Consumes: the shared `FactualFieldRegistry` and the existing application-filtered alias matching.
- Produces: a single matched alias that resolves to multiple fields in the same source application returns all those field IDs. For “What brand code is recorded for the product under investigation?”, the workload contains both `configit.product-model.code` and `configit.work-item.brand-code`, and only `configit` as its source application.

- [x] **Step 1: Write the failing planning test**

Add `Interpret_PreservesSameApplicationCandidatesForAmbiguousAlias` to `QuestionPlanningTests`. Assert that the brand-code question returns both Configit field IDs, includes only the `configit` source application, includes `ExactStructuredFact`, and has no clarification reasons. Retain the existing behavior for ambiguous matches spanning applications and separate unmatched field phrases.

- [x] **Step 2: Run the focused planning tests and verify failure**

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~QuestionPlanningTests
```

Expected: the new test fails because the resolver currently returns an empty field list for an alias matching multiple field IDs.

- [x] **Step 3: Preserve same-application alternatives in `FactFieldNeedResolver.ResolveFieldIds`**

When a single matched alias range resolves to multiple field IDs from one source application, retain those IDs as candidates. Do not apply the existing “multiple separate fields need conjunction” rule to alternatives generated by that one alias range. Keep the current empty result for a single alias spanning multiple source applications and for multiple distinct field requests without a conjunction.

- [x] **Step 4: Run the focused planning tests**

Run the command from Step 2.

Expected: all `QuestionPlanningTests` pass, including existing ambiguity and exact-field cases.

### Task 1: Support Unbound Application-Context Retrieval

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/ApplicationParticipationEvidence.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Evidence/PlmBrainServiceContracts.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainClient.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ApplicationContext/FakeApplicationContextRetriever.cs`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Modify: `OrchestrationPlatform/frontend/app/api/internal/v1/investigations/[investigationId]/application-context/route.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Create: `OrchestrationPlatform/frontend/app/api/internal/v1/investigations/[investigationId]/application-context/route.test.ts`
- Update compile-time fakes: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/FactEvidence/PlmBrainFactEvidenceRetrieverTests.cs` and `OrchestrationPlatform/Lattice.AI.Runtime.Tests/SourceEvidence/PlmBrainSourceEvidenceRetrieverTests.cs`

**Interfaces:**
- Consumes: `ApplicationContextQuery`, `ApplicationContextPlanV1`, `FactualEvidenceSnapshotBinding`, and the protected route’s existing authorization context.
- Produces: `ApplicationContextQuery.SourceVersion` and `.OntologyVersion` may be `null`; `PlmBrainApplicationContextRequest` carries either both versions or neither. `retrieveApplicationContext(..., binding, authorization)` accepts an omitted binding and returns the resolved snapshot and ontology versions.

- [x] **Step 1: Write failing route and service tests**

Add route tests proving:
- A request containing only a valid `plan`, or an explicit `null`/`null` version pair, is authorized and calls `retrieveApplicationContext` with an undefined binding.
- A request containing both versions forwards the exact pair.
- A request containing only one version is rejected as a malformed binding.

Add a factual-evidence service test proving an unbound application-context request returns the current snapshot/ontology versions and participation evidence. Keep the existing supplied-version mismatch test in `structured-fact-projection.test.ts`.

- [x] **Step 2: Run the focused frontend tests and verify failure**

Run from `OrchestrationPlatform\frontend`:

```powershell
npm test -- "app/api/internal/v1/investigations/[investigationId]/application-context/route.test.ts" "features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts"
```

Expected: the new unbound route/service tests fail because the route currently requires both versions.

- [x] **Step 3: Implement optional application-context version binding**

Make the application-context query and client request versions nullable. Update the protected route to accept either absent/null version fields or a complete pair, and pass `undefined` to `retrieveApplicationContext` for an unbound request. Allow the factual-evidence service to call its existing snapshot loader without a binding. Update `FakeApplicationContextRetriever` to return its synthetic `source-v1`/`ontology-v1` binding when the query is unbound. Keep request authorization, accepted-snapshot loading, returned version values, and all supplied-version equality checks unchanged.

- [x] **Step 4: Run focused frontend and .NET adapter tests**

Run the frontend command from Step 2 and:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PlmBrainFactEvidenceRetrieverTests|FullyQualifiedName~PlmBrainSourceEvidenceRetrieverTests"
```

Expected: both commands pass; existing bound-version tests remain green.

- [ ] **Step 5: Commit the route-contract change**

```text
feat: allow unbound application-context retrieval
```

Include the required Copilot co-author trailer when creating the commit.

### Task 2: Report Narrow-Compilation Readiness

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`

**Interfaces:**
- Consumes: `QuestionWorkloadPlan` and the existing compiler acceptance rules.
- Produces: `ContextCompilationResult.NarrowWorkloadSatisfied`, `true` only when the compiler returns a ready narrow context containing evidence for every requested narrow category (including the existing `ExplicitOnePerApplication` requirement); `false` for broad/full compilation or an incomplete narrow attempt.

- [x] **Step 1: Write failing compiler tests**

Add tests proving complete exact-fact, source-passage, and application-inventory narrow packages set `NarrowWorkloadSatisfied` to `true`, while a mixed narrow plan missing one requested evidence category leaves it `false` and retains the current full-compilation fallback behavior. Include the `ExplicitOnePerApplication` evidence requirement. Keep the existing exact-fact broadening tests.

- [x] **Step 2: Run the focused compiler tests and verify failure**

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~ContextCompilerTests
```

Expected: the new assertions fail because the result does not yet expose narrow-readiness.

- [x] **Step 3: Implement the narrow-readiness result signal**

Add the result property and set it in `ContextCompiler.Compile` only when `HasRequestedNarrowEvidence` succeeds and the narrow result is ready. Do not change candidate acceptance, omission, authorization, or broad compilation behavior.

- [x] **Step 4: Re-run the focused compiler tests**

Run the command from Step 2.

Expected: all `ContextCompilerTests` pass.

- [ ] **Step 5: Commit the compiler result signal**

```text
feat: report narrow context readiness
```

Include the required Copilot co-author trailer when creating the commit.

### Task 3: Retrieve Narrow Evidence Before Broad Evidence

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Api/ImpactAnswerAuthorizationTests.cs` only if constructor/query assertions require updating.

**Interfaces:**
- Consumes: `QuestionWorkloadPlan` (including same-application alias candidates from Task 0), the optional application-context versions from Task 1, and `ContextCompilationResult.NarrowWorkloadSatisfied` from Task 2.
- Produces: `AnswerAsync(ImpactAnswerRequest request, AuthorizationContext authorization, RuntimeRequestContext requestContext, CancellationToken cancellationToken)` uses category-specific evidence first for plans whose categories are limited to `ExactStructuredFact`, `SourcePassage`, and `ApplicationInventory`. A successful narrow compile proceeds through the existing model pipeline without broad retrieval. An incomplete narrow attempt retrieves the existing broad evidence, reuses already retrieved narrow results, and compiles again.

- [x] **Step 1: Write failing runtime routing tests**

Add tests proving:
- `AnswerAsync_UsesSourcePassageWithoutGraphOrUnrequestedEvidenceWhenPassageExists`: a source-passage-only question with a valid passage does not call graph, fact, or application-context retrievers.
- `AnswerAsync_UsesApplicationInventoryWithoutGraphOrUnrequestedEvidenceWhenParticipationExists`: an application-inventory-only question with valid participation does not call graph, fact, or source-passage retrievers.
- `AnswerAsync_BroadensSourcePassageWorkloadWhenEvidenceIsUnavailable` and `AnswerAsync_BroadensApplicationInventoryWorkloadWhenEvidenceIsEmpty`: empty or unavailable narrow evidence invokes broad fallback and can still answer from graph evidence.
- `AnswerAsync_BroadensMixedNarrowWorkloadWhenRequestedEvidenceIsIncomplete`: a mixed narrow plan missing one requested evidence type invokes broad fallback.
- Existing broad-summary, subject-impact, and exact-fact-empty fallback tests retain their current retrieval behavior.

- [x] **Step 2: Run the focused runtime tests and verify failure**

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~ImpactAnswerServiceTests
```

Expected: the successful source-passage and application-inventory cases fail because graph and fallback retrieval currently run eagerly.

- [x] **Step 3: Implement narrow-first routing in `ImpactAnswerService.AnswerAsync`**

For eligible narrow plans, call only the retrievers required by the plan. Run versioned fact/application-context retrieval before source-passage retrieval: the first versioned request may be unbound, and later versioned requests use the returned source/ontology pair. Source-passage `SourceVersion` is index-scoped and has no ontology version, so it must not be used as a graph snapshot binding. Construct request-correlated empty base graph evidence for the preliminary compilation, using the narrow result's versions where available (source-passage-only input may use the existing empty version values because source-passage binding is request-scoped). Continue directly only when `NarrowWorkloadSatisfied` is true. Otherwise, invoke the existing broad retrieval paths, reuse initial narrow results rather than repeating their calls, and compile the combined evidence. Update the application-context bound-result comparison to require version equality only when the query supplied versions, while always requiring non-empty response versions and matching investigation/authorization/request/trace IDs. Keep non-eligible plans on the existing retrieval path.

Retain per-retrieval trace events and add a clear disposition/reason when broad graph retrieval is deferred or when fallback is invoked. Do not add an answer rejection condition.

- [x] **Step 4: Run focused runtime, compiler, and authorization tests**

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerAuthorizationTests"
```

Expected: all tests pass, including the fallback and broad-workload cases.

- [ ] **Step 5: Commit the runtime routing change**

```text
perf: defer broad retrieval for narrow questions
```

Include the required Copilot co-author trailer when creating the commit.

### Task 4: Verify the Change With Matched Requests

**Files:**
- No code files. Report results in the final task summary; do not create an unrequested benchmark document.

**Interfaces:**
- Consumes: existing local runtime traces and a fixed set of representative investigation questions.
- Produces: a before/after comparison of retrieval calls, graph evidence counts, context stages/model calls, estimated and provider-reported input tokens, latency, failures/throttling, answer quality, evidence coverage, and citation coverage.

- [ ] **Step 1: Replay the same narrow and broad questions**

Use at least one exact fact, source-passage, application-inventory, relationship, and broad-summary question against the same investigation and runtime configuration.

- [ ] **Step 2: Compare trace outcomes**

Verify successful narrow questions defer the graph and unrelated fallback retrievals; verify empty/unavailable narrow evidence still broadens. Report the metrics listed above. If no comparable pre-change trace or live provider usage is available, state that latency savings are unquantified rather than infer them from unit tests.
