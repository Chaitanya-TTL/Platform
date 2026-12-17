# Budgeted Broad Copilot Answer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace oversized partitioned map/reduce with bounded per-application summaries and a failure-isolated final answer through the real Copilot runtime.

**Architecture:** Build a deterministic manifest from the authorized compiled context, bound each included application's summary request, and keep relationship-chain derivation local to existing envelopes and accepted traversal edges. Return additive completeness, application-summary, chain, and gap fields; preserve a useful `Answer` when a summary or final synthesis fails, and make the frontend render those fields.

**Tech Stack:** C# / .NET, xUnit, Azure OpenAI model gateway, ASP.NET Core, TypeScript, Next.js, Vitest.

**Spec:** [2026-12-07-budgeted-broad-copilot-answer-design.md](../specs/2026-12-07-budgeted-broad-copilot-answer-design.md)

## Global Constraints

- Each application-summary prompt and the final synthesis prompt must fit the configurable 20,000 estimated-input-token ceiling by default; report per-call estimates and their total.
- Make at most one model summary call per included authorized application and at most one final synthesis call.
- Only authorized evidence from the compiled context may enter a model request.
- Use existing relationship envelopes and accepted traversal edges only; do not add relationship pairs or infer causality from co-occurring records.
- Keep application-summary coverage distinct from relationship-chain coverage.
- Preserve useful evidence-backed results on a summary or synthesis timeout; do not claim an unavailable application has no impacts.
- Keep the existing provider timeout and configured concurrency; approximately 20 seconds is a target for cached or pre-contextualized requests, not a new hard deadline.
- Keep telemetry summary-only. Report provider retries as unknown unless the gateway exposes them.
- Preserve unrelated worktree changes. The existing Windchill–SAP relationship envelope remains read-only.

## Review Focus

- A single oversized passage or candidate cannot fit: retain one-call-per-application behavior, account for omissions, and never exceed the prompt ceiling. Pin with `BuildBounded_RecordsOmissionsAndNeverSplitsIntoMultipleCalls`.
- One application's map call times out while other summaries succeed: preserve usable results and mark only the failed application unavailable. Pin with `AnswerAsync_PreservesSuccessfulApplicationSummariesWhenOneApplicationTimesOut`.
- Final synthesis times out after summaries succeed: return the deterministic structured partial answer. Pin with `AnswerAsync_ReturnsStructuredPartialAnswerWhenFinalSynthesisTimesOut`.
- An application is retrieval-unavailable, has no candidates, or has only unauthorized candidates: distinguish unavailable from no-evidence, exclude unauthorized candidates from prompts, and avoid revealing restricted evidence. Pin with `AnswerAsync_ExcludesUnauthorizedEvidenceAndDistinguishesUnavailableFromNoEvidence`.
- An unsupported cross-application transition or citation-label mismatch is present: retain an unresolved gap and derive the SAP target only from the selected relationship envelope. Pin with `AnswerAsync_UsesSelectedRelationshipTargetAndLeavesUnsupportedTransitionsUnresolved`.

## Baseline diagnosis

- The failed request used `UnifiedRuntime`; it returned HTTP 502 with
  `model-provider-timeout`.
- The trace showed 4 application packs expanded to 10 map work items, 2,425
  candidate deliveries, 1,550,845 pre-compaction estimated input tokens, and
  932,730 estimated tokens across the compact map requests; configured and
  observed maximum concurrency were both 2. Eight map results were usable;
  map took 126,559 ms and reduce did not run.
- A SAP map call with 375 candidates estimated 126,831 input tokens and timed
  out after 45,003 ms. Other observed calls were about 98,001 estimated /
  98,004 provider input tokens and 57,454 estimated / 57,457 provider input
  tokens.
- The development fallback for model input is 128,000 tokens and the
  `AiRuntimeOptions` timeout default is 45 seconds. Keep both current
  behaviors except for the new broad-prompt ceiling.
- Exact intent, retrieval/cache metrics, full per-call token totals, and the
  selected relationship-envelope target must be captured in the fixed-path
  real-runtime replay; do not infer missing values from this summary.

---

### Task 1: Building a bounded application manifest

**Files:**
- Modify: `Lattice.AI.Runtime.Azure\Models\AiRuntimeOptions.cs`
- Modify: `Lattice.AI.Runtime.Contracts\Generation\ModelContracts.cs`
- Modify: `Orchestration.API\AI\Composition\AiRuntimeServiceCollectionExtensions.cs`
- Modify: `Lattice.AI.Runtime\ContextCompilation\ApplicationAnswerPackBuilder.cs`
- Test: `Lattice.AI.Runtime.Tests\Generation\ModelConfigurationTests.cs`
- Test: `Lattice.AI.Runtime.Tests\ContextCompilation\ApplicationAnswerPackBuilderTests.cs`

**Interfaces:**
- Add `AiRuntimeOptions.BroadAnswerMaxPromptTokens`, default `20_000`, validated to `1..20_000`.
- Add `ModelConfiguration.BroadAnswerMaxPromptTokens`, default `20_000`, and map the option through `AddAiRuntime`.
- Add `BoundedApplicationAnswerPack(ApplicationAnswerPack Pack, int OmittedCandidateCount)`.
- Add `BoundedApplicationAnswerManifest(IReadOnlyList<BoundedApplicationAnswerPack> Applications, int CrossApplicationCandidateCount)`.
- Add `ApplicationAnswerPackBuilder.BuildBounded(ContextPackage ledger, Func<ApplicationAnswerPack, int> estimateInputTokens, int maxInputTokens) -> BoundedApplicationAnswerManifest`.

- [ ] **Step 1: Write `BuildBounded_RecordsOmissionsAndNeverSplitsIntoMultipleCalls`**

  Assert repeated builds yield the same selected candidates; each real application appears at most once; every returned pack estimates at or below the supplied limit; oversized candidates are counted as omitted rather than split into extra packs; and cross-application candidates do not create an extra summary-call entry.

- [ ] **Step 2: Run the focused tests and verify the new test fails**

  Run from `C:\dev\Platform-ai-runtime\OrchestrationPlatform`:
  `dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ModelConfigurationTests"`

- [ ] **Step 3: Implement the bounded manifest and configuration**

  Select candidates in the existing stable application-pack order. Return at most one bounded pack per real application, including an empty selection with its omission count when none of that application's candidates fit; keep the `cross-application` pack out of the application-summary call list. Omit an individually oversized candidate rather than splitting it into another call. If even an empty prompt shell exceeds the limit, return no pack so the service can mark that application unavailable without making a model call; derive its omission count from the original application pack. Do not change the existing `Partition` behavior used by other request paths.

- [ ] **Step 4: Run the focused tests and verify they pass**

  Run the same filtered `dotnet test` command. Expected: PASS, including configuration default/range validation and deterministic bounded-pack assertions.

### Task 2: Returning bounded summaries, supported chains, and partial results

**Files:**
- Modify: `Lattice.AI.Runtime.Contracts\Answers\AnswerContracts.cs`
- Modify: `Lattice.AI.Runtime\Application\ImpactAnswerService.cs`
- Modify: `Orchestration.API\AI\Api\EngineeringImpactController.cs`
- Modify: `Lattice.AI.Runtime\Prompts\IPromptAssembler.cs`
- Modify: `Lattice.AI.Runtime\Prompts\PromptAssembler.cs`
- Create: `Lattice.AI.Runtime\ContextCompilation\RelationshipAnswerCoverageBuilder.cs`
- Test: `Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs`
- Test: `Lattice.AI.Runtime.Tests\ContextCompilation\ApplicationAnswerPackBuilderTests.cs`
- Test: `Lattice.AI.Runtime.Tests\ContextCompilation\RelationshipAnswerCoverageBuilderTests.cs`
- Test: `Lattice.AI.Runtime.Tests\Prompts\PromptAssemblerTests.cs`

**Interfaces:**
- Add `ImpactAnswerResult.Completeness` (`string`, `complete` or `partial`), defaulting to `complete`, and `IssueCodes` (`IReadOnlyList<string>`), defaulting to an empty list.
- Add `ImpactAnswerResult.ApplicationSummaries` (`IReadOnlyList<AnswerApplicationSummary>`), `ImpactChains` (`IReadOnlyList<AnswerImpactChain>`), and `UnresolvedRelationshipGaps` (`IReadOnlyList<AnswerRelationshipGap>`), each defaulting to an empty list.
- Add `AnswerApplicationSummary(string ApplicationKey, string Status, string? Summary, IReadOnlyList<string> EvidenceIds, IReadOnlyList<string> SourceIds, int OmittedCandidateCount)`. Status values are `summarized`, `unavailable`, or `no-evidence-returned`.
- Add `AnswerImpactChain(string Status, IReadOnlyList<AnswerImpactChainEdge> Edges)`.
- Add `AnswerImpactChainEdge(string SourceApplication, string SourceRecordId, string TargetApplication, string? TargetRecordId, string? RelationshipType, string Basis, string Status, IReadOnlyList<string> EvidenceIds, IReadOnlyList<string> SourceIds)`.
- Add `AnswerRelationshipGap(string SourceApplication, string TargetApplication, string Status, string ReasonCode)`; do not fabricate target IDs or relationship types. Emit a gap only for a transition surfaced by existing relationship/traversal evidence or requested in the broad question; do not generate a Cartesian product of application pairs.
- Add `RelationshipAnswerCoverage(IReadOnlyList<AnswerImpactChain> ImpactChains, IReadOnlyList<AnswerRelationshipGap> UnresolvedRelationshipGaps)`.
- Add `RelationshipAnswerCoverageBuilder.Build(ContextPackage context) -> RelationshipAnswerCoverage`. It reads, but does not modify, `RelationshipResults`, `RelationshipContext`, and accepted traversal evidence.
- Consume Task 1's `BoundedApplicationAnswerManifest`; emit one map call per bounded application and at most one reduce/final call.

- [ ] **Step 1: Write focused failing tests**

  Add `RelationshipAnswerCoverageBuilderTests.Build_UsesAcceptedEdgesAndLeavesUnsupportedTransitionsUnresolved` and the four backend tests named in **Review Focus**. Also update `AnswerAsync_BroadMapInputsCoverEveryApprovedCandidate` to account for explicit omissions, and update `AnswerAsync_EmitsMapPhaseFailureWithoutCandidateIdentifiers` to expect a partial answer when other summaries are usable. Assert for a successful four-application request that every prompt estimate is `<= Math.Min(BroadAnswerMaxPromptTokens, MaxInputTokens - MaxOutputTokens)`, there is no more than one map request per included application, there is at most one final request, all successful summaries finish before final synthesis starts, and the trace reports actual application/final counts and aggregate estimated input tokens. Add `AnswerAsync_EmitsSanitizedBudgetAndStageTelemetry` to assert the budget, retrieval operation outcomes, cache counts, prompt-bundle/repetition metadata, per-call queue/token/latency values, stage durations, and absence of raw prompts or evidence identifiers.

- [ ] **Step 2: Run `ImpactAnswerServiceTests` and verify the new assertions fail**

  Run from `C:\dev\Platform-ai-runtime\OrchestrationPlatform`:
  `dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~RelationshipAnswerCoverageBuilderTests"`

- [ ] **Step 3: Implement relationship coverage builder**

  Implement `RelationshipAnswerCoverageBuilder.Build(ContextPackage context)` in `Lattice.AI.Runtime\ContextCompilation\RelationshipAnswerCoverageBuilder.cs` and test it in `Lattice.AI.Runtime.Tests\ContextCompilation\RelationshipAnswerCoverageBuilderTests.cs`. Reuse `ContextPackage.RelationshipResults`, `RelationshipContext`, and accepted traversal evidence without editing their builders or resolver rules. Require edge-level basis/status and evidence references. Use the selected structured target to validate `MAT7893`; never use citation labels or shared investigation membership as target selection. Keep the Windchill Change Notice-to-SAP-movement transition unresolved.

- [ ] **Step 4: Implement per-application calls and failure isolation**

  Replace broad-path partitioned work items with Task 1's bounded manifest and Task 2's `RelationshipAnswerCoverageBuilder`. Compute the effective input budget as `Math.Min(modelConfiguration.BroadAnswerMaxPromptTokens, modelConfiguration.MaxInputTokens - modelConfiguration.MaxOutputTokens)` and apply it to both application summaries and final synthesis. Keep the configured concurrency limit. Collect each application's result independently; continue after an application timeout, preserve successful summaries and locally derived chains/gaps, and call final synthesis at most once when its bounded prompt fits. Build `applicationSummaries` from the present application packs, map outcomes, `requestedButUnobservedApplications`, and per-source retrieval outcomes already available in `AnswerAsync`; distinguish failed/unavailable retrieval from completed retrieval with no candidates, and never label a timeout/no evidence as “no impacts.” A pack with no candidates fitting its budget is unavailable with a prompt-budget issue and makes no model call. If final synthesis fails or cannot fit, construct the deterministic structured response from the manifest and successful results. Return `Answer` with partial completeness/issues only when at least one evidence-backed summary, fact, application context, or supported edge is present; otherwise preserve an explicit non-success outcome.

- [ ] **Step 5: Extend sanitized stage traces**

  Report effective prompt budget, route/intent and prompt-bundle identifier, retrieval operation outcomes, included/unavailable/no-evidence application counts, candidates before and after authorization filtering, each map/final call's application, estimated/provider input tokens, queue wait, latency and outcome, aggregate input tokens, cache hits/misses, prompt-repetition metrics, retries when observable (otherwise `unknown`), partial-output section counts/statuses, and retrieval/prompt/map/final/total durations. Reuse existing trace fields where they already satisfy the report; add only missing summary metrics. Do not add raw prompts, passages, evidence IDs, or provenance to summary traces. Include completeness and issue codes in the controller's `answer.completed` summary.

- [ ] **Step 6: Run the focused backend tests and verify they pass**

  Run the same filtered `dotnet test` command. Expected: PASS; existing narrow-answer tests remain unchanged and passing within this selection.

### Task 3: Preserving partial structure in the Copilot client

**Files:**
- Modify: `frontend\features\lattice-next\copilot\engineering-impact-runtime-client.ts`
- Modify: `frontend\features\lattice-next\copilot\engineering-impact-runtime-routing.ts`
- Modify: `frontend\features\lattice-next\copilot\contracts.ts`
- Modify: `frontend\features\lattice-next\workspace\CopilotKitChatSurface.tsx`
- Test: `frontend\features\lattice-next\copilot\tests\engineering-impact-runtime-client.test.ts`
- Test: `frontend\features\lattice-next\copilot\tests\engineering-impact-runtime-routing.test.ts`
- Test: `frontend\features\lattice-next\workspace\tests\copilotkit-chat-surface.test.tsx`

**Interfaces:**
- Extend `EngineeringImpactRuntimeResponse` with optional completeness, issue-code, application-summary, impact-chain, and unresolved-gap fields; default absent fields to complete/empty for compatibility with existing responses.
- Preserve the parsed structured fields in `runtime` and render partial status, unavailable application sections, supported chains, and unresolved gaps in the assistant answer.
- Continue mapping source references to citations only when the response references those sources.
- Use these response shapes: `completeness?: "complete" | "partial"`; `issueCodes?: string[]`; `applicationSummaries?: Array<{ applicationKey: string; status: "summarized" | "unavailable" | "no-evidence-returned"; summary: string | null; evidenceIds: string[]; sourceIds: string[]; omittedCandidateCount: number }>`; `impactChains?: Array<{ status: string; edges: Array<{ sourceApplication: string; sourceRecordId: string; targetApplication: string; targetRecordId: string | null; relationshipType: string | null; basis: string; status: string; evidenceIds: string[]; sourceIds: string[] }> }>`; `unresolvedRelationshipGaps?: Array<{ sourceApplication: string; targetApplication: string; status: string; reasonCode: string }>`.

- [x] **Step 1: Write failing parser and routing tests**

  Verify a partial `Answer` response and its issue codes are accepted, an unavailable application and an unresolved gap are preserved/rendered, supported edges retain their evidence-backed citations, and older responses without the new fields still parse as complete.

- [x] **Step 2: Run the focused Vitest files**

  Run from `C:\dev\Platform-ai-runtime\OrchestrationPlatform\frontend`:
  `npm test -- features/lattice-next/copilot/tests/engineering-impact-runtime-client.test.ts features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx`

- [x] **Step 3: Implement compatible parsing and rendering**

  Validate the new field shapes without weakening existing required-field, source, citation, or disposition validation. Render structured completeness and gaps while retaining current behavior for legacy responses.

- [x] **Step 4: Run the focused Vitest files and verify they pass**

  Run the same `npm test` command. Result: 3 files passed, 69 tests passed.

### Task 4: Replaying through the actual Copilot runtime

**Files:**
- No source files; this is the end-to-end acceptance replay using the running local UI/runtime and sanitized API trace.

**Interfaces:**
- Consume the completed API/client behavior from Tasks 1–3. Do not substitute direct service composition or a manually written answer for the Copilot UI replay.

- [ ] **Step 1: Restart/reload the local API and frontend with the completed source**

  Confirm the actual Copilot UI uses the rebuilt `UnifiedRuntime`; do not change provider timeout or relationship data.

- [ ] **Step 2: Replay the exact broad question in Copilot**

  Ask: `Summarize everything captured in this investigation and explain the cross-application engineering impacts and impact chains.`

- [ ] **Step 3: Replay both route-isolation controls in Copilot**

  Ask:
  1. `What SAP Material is connected to Windchill Part |  OR:wt.part.WTPart:1717121?`
  2. `For Windchill Part OR:wt.part.WTPart:1717121, what SAP Material is connected to it, and for each plant what is the exact blocked stock value and unit?`

- [ ] **Step 4: Verify and report the sanitized replay measurements**

  Record route/intent, retrieval operations, applications covered, summary and chain coverage, map/final calls, every estimated/provider input-token count and total, cache hits/misses, retrieval/prompt/map/reduce/total latency, timeout configuration and failure stage, HTTP status, disposition, completeness and issue codes, supported-chain counts by evidence status, and unresolved gaps. The broad run passes only if it returns a full or explicit partial answer with useful preserved evidence; each model prompt stays within 20,000 estimated input tokens; no application has more than one summary call; and there is no more than one final call.

---

## Self-review

- **Spec coverage:** The manifest and per-prompt ceiling are in Task 1; call limits, failure isolation, relationship-chain/gap semantics, and trace metrics are in Task 2; partial-result parsing/rendering is in Task 3; real broad and narrow replays are in Task 4.
- **Step scan:** Each test, implementation, verification, and replay step has one observable result. No commit step is included because the worktree already contains unrelated user changes.
- **Type consistency:** Task 1 produces `BoundedApplicationAnswerManifest`; Task 2 consumes it and adds `ImpactAnswerResult` completeness/issue/application/chain/gap fields; Task 3 parses those same response fields.
- **Review focus:** Each failure mode has a named test in Task 1 or Task 2. The two route-isolation controls additionally verify the live relationship selection and stock facts.
- **Proportion:** Four tasks separate manifest/configuration, backend behavior, client behavior, and live acceptance; no unrelated subsystem is included.
