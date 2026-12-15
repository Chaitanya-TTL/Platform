where # Broad Copilot Answer Latency Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Keep narrow answers behaviorally unchanged and make representative broad Copilot answers complete end-to-end in under 20 seconds by compacting all approved evidence into application-aware map work and synthesizing the results.

**Architecture:** Reuse the current validated `ContextPackage` as the evidence/citation authority. Keep the current narrow stage pipeline; for broad requests only, build compact packs that preserve every approved candidate, execute every map pack concurrently up to measured deployment capacity, and synthesize the map results before resolving citations against the original package.

**Tech Stack:** C# / .NET 10, existing `Lattice.AI.Runtime` context compiler, prompt catalog/assembler, `IModelGateway`, `AnswerCandidateParser`, runtime telemetry, xUnit tests, and live API replay.

**Spec:** `docs/superpowers/specs/2026-12-01-broad-copilot-answer-latency-design.md`

## Global Constraints

- Narrow questions remain behaviorally unchanged and target under 10 seconds; broad/complex questions target under 20 seconds end-to-end.
- Every candidate in the current approved ledger remains model-visible to at least one map request; every generated work item is processed.
- Do not add a runtime answer-dropping gate, response cap, top-k cutoff, completeness gate, or partial-answer fallback.
- Do not change authorization, retrieval eligibility, evidence approval, or citation-resolution policy.
- Do not increase the Azure provider timeout or disable SDK retries.
- Do not change or overwrite the user's current v2 prompt edits; add map/reduce prompt assets separately.
- Keep the configured model and deployment unchanged for the first comparison.
- Do not add hybrid retrieval in the first implementation.
- If all approved evidence cannot meet the latency target after lossless compaction and parallelization, report the measured gap rather than hiding candidates.

## Review Focus

- A relationship claim supported by multiple applications must be included once in a shared pack and retain all supporting source references.
- Two identical source facts with matching values and provenance may share compact metadata, but conflicting facts or provenance must remain distinct and visible.
- A long source passage split across work items must preserve all text segments, evidence IDs, and citation IDs.
- A broad compilation may have a valid approved `Package` while its legacy stage plan reports `ContextWindowExceeded`; broad processing must use the package without bypassing `Denied` or other evidence-approval outcomes.
- If any map call fails or is cancelled, the request must not return a partial answer; preserve the current failure and cancellation behavior.

---

### Task 0: Capture the live baseline before implementation

**Files:**
- Modify: `OrchestrationPlatform/docs/superpowers/specs/2026-12-01-broad-copilot-answer-latency-design.md`

**Interfaces:**
- Consumes: the currently running pre-change API/UI, the authorized Steering investigation snapshot, and the four fixed replay questions in Task 4.
- Produces: a baseline record in the design doc with per-question elapsed time, workload/retrieval applications, stage/model call counts, estimated/provider tokens, citations, answer correctness, and investigation snapshot revision where available.

- [ ] **Step 1: Run the four fixed questions in fresh conversations**

Use the two narrow controls and two broad cases listed in Task 4. Capture each question from submission through rendered completion. Do not change timeout, model deployment, prompt version, or retrieval settings.

- [ ] **Step 2: Record baseline results**

For each question, record all requested telemetry fields and the observed answer/citations in the design document. Treat timeouts and uncited answers as failures/unverified, not as successful fast runs.

- [ ] **Step 3: Confirm baseline comparison inputs**

Verify the pre-change baseline and candidate replay use the same investigation snapshot revision and model deployment; record any unavoidable mismatch as a limitation rather than attributing it to the code change.

### Task 1: Build lossless application-aware evidence packs

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs`

**Interfaces:**
- Consumes: an evidence-approved `ContextPackage`.
- Produces:
  - `ApplicationAnswerPackBuilder.Build(ContextPackage ledger) -> IReadOnlyList<ApplicationAnswerPack>`
  - `ApplicationAnswerPackBuilder.Partition(ApplicationAnswerPack pack, Func<ApplicationAnswerPack, int> estimateInputTokens, int maxInputTokens) -> IReadOnlyList<ApplicationAnswerPack>`
  - `ApplicationAnswerPack(string ApplicationKey, ContextPackage Package, IReadOnlyList<string> CandidateIds)`
- `ApplicationKey` is the source application name for application packs and the exact literal `"cross-application"` for claims whose evidence spans multiple applications or has no resolvable source application.

- [ ] **Step 1: Write the failing builder tests**

Add tests named:

- `Build_AssignsEveryLedgerCandidateToAtLeastOnePack`
- `Build_PlacesMultiApplicationClaimsInSharedPackWithAllSources`
- `Build_PreservesConflictingFactsAsSeparateCandidates`
- `Build_PreservesPassageEvidenceAndCitationIds`
- `Partition_SplitsAnOversizedPackWithoutDroppingCandidates`

Use synthetic claims, facts, participation, and passages with distinct candidate IDs and known source IDs. Assert the union of pack candidate IDs equals the ledger candidate IDs, each source/citation association remains present, a multi-application claim retains every backing source in the shared pack, and a deliberately over-budget pack partitions into fitting packs with the same candidate union.

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~ApplicationAnswerPackBuilderTests`

Expected: FAIL because `ApplicationAnswerPackBuilder` and `ApplicationAnswerPack` do not yet exist.

- [ ] **Step 3: Implement `ApplicationAnswerPackBuilder.Build(ContextPackage ledger)`**

Group facts, application participation, and source passages by `SourceApplication`. Assign each claim using its evidence IDs and the ledger's matching `Sources`; route multi-application or unresolved claims to `"cross-application"`. Include each required source reference in every relevant pack. Generate deterministic pack IDs from the ledger package ID and application key. In `Partition`, use the supplied estimator to split an oversized pack deterministically by candidates; do not rank, filter, cap, or omit candidates. Preserve all references when creating each partition.

- [ ] **Step 4: Run focused builder tests**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~ApplicationAnswerPackBuilderTests`

Expected: PASS; every candidate and associated source/citation survives pack construction.

- [ ] **Step 5: Commit the task**

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\ContextCompilation\ApplicationAnswerPackBuilder.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\ContextCompilation\ApplicationAnswerPackBuilderTests.cs
git commit -m "feat: build lossless application answer packs"
```

### Task 2: Add compact map and reduce prompt assembly

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v1/manifest.json`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v1/system-policy.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v1/domain-guidance.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v1/impact-task.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/reduce/v1/manifest.json`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/reduce/v1/system-policy.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/reduce/v1/domain-guidance.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/reduce/v1/impact-task.md`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/SourceControlledPromptCatalog.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/IPromptAssembler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptGovernanceTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`

**Interfaces:**
- Consumes: Task 1's `ApplicationAnswerPack`; existing `PromptBundle`, `PromptAssembler`, and `AnswerCandidate` types.
- Produces:
  - Catalog IDs `engineering-impact-map/v1` and `engineering-impact-reduce/v1`, both returning `answer-v2`.
  - `IPromptAssembler.AssembleMap(ImpactAnswerRequest request, ApplicationAnswerPack pack, PromptBundle prompt, ModelConfiguration configuration) -> ModelRequest`, implemented by `PromptAssembler`.
  - `IPromptAssembler.AssembleReduce(ImpactAnswerRequest request, ContextPackage ledger, IReadOnlyList<AnswerCandidate> mapResults, PromptBundle prompt, ModelConfiguration configuration) -> ModelRequest`, implemented by `PromptAssembler`; use the ledger for request/package correlation metadata, but serialize map results rather than the original fact/passage payload.

- [ ] **Step 1: Write failing prompt catalog and assembly tests**

Add tests asserting:

- Both v1 prompt bundles load through `SourceControlledPromptCatalog.GetRequired` and use `answer-v2`.
- Existing `engineering-impact/v2` loads byte-for-byte unchanged.
- Map assembly includes the question, application key, every pack candidate, source/evidence/citation IDs, and exact values.
- Reduce assembly includes every map result in order and does not serialize the entire original fact/passage payload a second time.
- Both requests preserve the request context, model configuration ID, output schema, and token estimate.
- Exercise both methods through an `IPromptAssembler` reference so the orchestration service's injected interface exposes them.

- [ ] **Step 2: Run the focused tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PromptGovernanceTests|FullyQualifiedName~PromptAssemblerTests"`

Expected: FAIL because the map/reduce prompt resources and assembler methods do not yet exist.

- [ ] **Step 3: Add separately versioned embedded map/reduce prompts**

Register all eight prompt files as embedded resources in `Lattice.AI.Runtime.csproj`. Extend `SourceControlledPromptCatalog.GetRequired` only for the two exact IDs and `v1`; preserve current `engineering-impact/v2` behavior and files. Map instructions require complete representation of pack candidates with exact values and supplied references. Reduce instructions require a coherent cross-application answer using only map results and supplied references, with no stronger relationship predicates than evidence supports.

- [ ] **Step 4: Implement compact typed map/reduce serialization**

Declare `AssembleMap` and `AssembleReduce` on `IPromptAssembler` and implement them in `PromptAssembler`. The map serializer must retain all semantically meaningful fields currently sent for each candidate: exact/source/normalized values, units/currency/precision, dimensions, lifecycle/freshness/completeness, derivation and provenance, relationship meaning, and evidence/citation linkage. Deduplicate only repeated envelope and source/provenance metadata; retain the full ledger outside model serialization for final citation resolution.

- [ ] **Step 5: Run prompt-focused tests**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PromptGovernanceTests|FullyQualifiedName~PromptAssemblerTests"`

Expected: PASS; prompt v2 governance assertions and map/reduce payload coverage assertions pass.

- [ ] **Step 6: Commit the task**

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\Lattice.AI.Runtime.csproj OrchestrationPlatform\Lattice.AI.Runtime\Prompts\SourceControlledPromptCatalog.cs OrchestrationPlatform\Lattice.AI.Runtime\Prompts\IPromptAssembler.cs OrchestrationPlatform\Lattice.AI.Runtime\Prompts\PromptAssembler.cs OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\map OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\reduce OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptGovernanceTests.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptAssemblerTests.cs
git commit -m "feat: add map reduce prompt bundles"
```

### Task 3: Orchestrate parallel maps and one final synthesis

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: `ApplicationAnswerPackBuilder.Build`, `IPromptAssembler.AssembleMap`, `IPromptAssembler.AssembleReduce`, and `IModelGateway.GenerateAsync`.
- Produces: broad request flow `all packs -> all map candidates -> one reduce candidate -> existing CreateAcceptedResult/citation resolution`; narrow flow remains the existing approved-stage loop.

- [ ] **Step 1: Write failing broad map/reduce orchestration tests**

Add tests named:

- `AnswerAsync_BroadRequestUsesApprovedLedgerWhenLegacyStagePackingExceedsBudget`
- `AnswerAsync_BroadRequestRunsEveryApplicationPackAndOneReduceCall`
- `AnswerAsync_BroadMapInputsCoverEveryApprovedCandidate`
- `AnswerAsync_BroadReduceReceivesEveryMapCandidateInStableOrder`
- `AnswerAsync_BroadFinalCitationsResolveAgainstOriginalLedger`
- `AnswerAsync_BroadMapFailureDoesNotReturnPartialAnswer`
- `AnswerAsync_NarrowRequestKeepsExistingStageCallCountAndPromptVersion`

Use `ConcurrentTrackingModelGateway` and synthetic data for Codebeamer, Configit, SAP, and Windchill. Exercise both fixed broad replays: the exhaustive investigation summary and the four-application representation request whose workload categories are empty but whose requested applications are explicit. Also cover investigation-wide `SubjectImpact` and an explicit-subject impact request. Assert that an approved non-null package is used for broad maps even when the legacy stage plan reports `ContextWindowExceeded`; denied compilation still returns `AnswerDisposition.Deny` without model calls. Assert every generated map call completes before the reducer starts, active concurrency does not exceed `ModelConfiguration.MaxConcurrentAnswerStages`, stable pack ordering is used when combining results, and final sources resolve from the original ledger.

- [ ] **Step 2: Run the selected tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~AnswerAsync_Broad"`

Expected: FAIL because broad requests still use the legacy context-stage loop and have no reducer invocation.

- [ ] **Step 3: Implement broad pack partitioning against actual assembled token estimates**

For each application pack, pass an estimator to `ApplicationAnswerPackBuilder.Partition` that calls `AssembleMap` with the selected map prompt and returns `ModelRequest.EstimatedInputTokens`. Split oversized packs deterministically by candidate order and reassemble until each pack fits the available input allowance. Split an oversized source passage into contiguous text segments, retaining its parent record and all evidence/citation IDs. If a single non-passage candidate still cannot fit, preserve the current `ContextWindowExceeded` failure behavior instead of dropping it. Keep the existing narrow stage plan and compilation behavior unchanged.

- [ ] **Step 4: Implement bounded-concurrency execution of every map work item**

Execute all map requests with the existing configured concurrency limit. Collect results in deterministic pack order, not provider completion order. Parse each response with `IAnswerCandidateParser` and keep each candidate linked to its originating pack for trace reporting.

- [ ] **Step 5: Add one reduce invocation after all maps complete**

Load `engineering-impact-reduce/v1`, assemble one reduce request from every map candidate, call the existing `IModelGateway`, parse with the existing `IAnswerCandidateParser`, and pass the resulting candidate into the existing accepted-result and citation-resolution flow using the original `ContextPackage` and evidence. Keep current cancellation propagation and all-work completion behavior; any map failure returns the current failed disposition and no partial answer.

- [ ] **Step 6: Keep narrow processing on the current path**

Select map/reduce for existing workload plans containing `ExhaustiveInvestigation`, for investigation-wide `SubjectImpact` questions with no explicit `CandidateEntityId` and not restricted to exactly one `SourceApplication`, or for cross-application narrative requests with no other workload category and more than one requested `SourceApplication`. Keep exact-fact, source-passage, application-inventory, single-application subject-impact, explicit-subject impact, and follow-up workloads on the current path. Do not change `QuestionInterpreter`, `FactFieldNeedResolver`, narrow retrieval, existing `engineering-impact/v2` prompt selection for narrow requests, or current narrow stage ordering.

- [ ] **Step 7: Run focused orchestration tests**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~ImpactAnswerServiceTests`

Expected: PASS; broad tests prove complete map coverage plus one reducer, and existing narrow tests pass unchanged.

- [ ] **Step 8: Commit the task**

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs OrchestrationPlatform\Lattice.AI.Runtime\ContextCompilation\ApplicationAnswerPackBuilder.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs
git commit -m "feat: synthesize broad answers from parallel maps"
```

### Task 4: Instrument and verify broad-answer latency

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/superpowers/specs/2026-12-01-broad-copilot-answer-latency-design.md`

**Interfaces:**
- Consumes: Task 3's map/reduce flow and existing `ICopilotExecutionTrace`.
- Produces: structured map/reduce trace events with phase, pack/application, candidate count, estimated tokens, provider usage/duration where available, and failure status. Do not add evidence or prompt text to telemetry.

- [ ] **Step 1: Write failing map/reduce trace tests**

Add tests named:

- `AnswerAsync_EmitsMapPhaseCountsTokensAndDurations`
- `AnswerAsync_EmitsReducePhaseCountsTokensAndDuration`
- `AnswerAsync_EmitsNoRawEvidenceInMapReduceTraceSummary`

Capture `ICopilotExecutionTrace` events using the existing test trace fixture. Assert map and reduce events include counts and timing, failures are represented, and summary payloads do not contain raw evidence values or prompt text.

- [ ] **Step 2: Run the trace tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~AnswerAsync_EmitsMap|FullyQualifiedName~AnswerAsync_EmitsReduce"`

Expected: FAIL because map/reduce phase summaries are not yet emitted.

- [ ] **Step 3: Add payload-free map/reduce telemetry**

Emit structured events for map pack count, application key, candidate count, estimated input tokens, provider token counts, provider duration, reduce duration, max concurrency, and citation resolution counts. Do not emit evidence text, full prompt payloads, raw fact values, or raw source identifiers as metric dimensions. Preserve existing timeout and retry behavior.

- [ ] **Step 4: Run focused trace and regression tests**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests"`

Expected: PASS; existing narrow tests retain their behavior and map/reduce traces contain the asserted summary fields.

- [ ] **Step 5: Run matched live replay against the fixed baseline**

Using the same authorized Steering investigation snapshot and deployment, run each narrow and broad question against the pre-change baseline and candidate in a fresh conversation. The pre-change baseline must be recorded before Task 1 modifies source code; preserve that baseline in the design document for comparison:

- Narrow controls: “What is the unrestricted SAP stock for this material?” and “What is the Configit product-model code?”
- Broad cases: “Summarize everything captured in this Steering investigation.” and “How is Steering represented across SAP, Configit, Windchill, and Codebeamer?”

Measure question submission through rendered completion. Record per-call prompt estimates, provider usage, call durations, concurrency, application coverage, exact-value coverage, citation resolution, and total elapsed time. Do not change timeout or model deployment during the comparison. Test the existing concurrency setting and higher settings only when deployment capacity supports them; retain the setting that improves broad latency without increasing 429s, timeouts, or evidence loss. Record every run; report p50, p95, and worst-case alongside individual results. A timeout or failed request is a failed case, not a fast answer.

- [ ] **Step 6: Compare against acceptance targets**

Expected for each representative case: narrow elapsed time `< 10,000 ms`; broad elapsed time `< 20,000 ms`; all approved candidates represented in map inputs; citations resolve against the original ledger; required values/application coverage are preserved or improved. If any target or evidence-coverage expectation is missed, record the exact case and measured bottleneck; do not add a runtime gate or omit evidence to make it pass.

- [ ] **Step 7: Update the design with measured results and commit**

Add baseline/candidate measurements and any remaining gap to the design document. Do not claim the target is met unless every fixed representative case meets its threshold.

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs OrchestrationPlatform\docs\superpowers\specs\2026-12-01-broad-copilot-answer-latency-design.md
git commit -m "test: measure broad answer latency and coverage"
```
