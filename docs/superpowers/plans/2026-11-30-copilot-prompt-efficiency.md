# Copilot Prompt-Efficiency Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Reduce Copilot prompt tokens and latency by measuring and compacting duplicated prompt representation without reducing approved evidence or answer coverage.

**Architecture:** Instrument the existing `PromptAssembler` and stage plan to report section-level UTF-8 bytes and model-tokenizer estimates, plus exact repeated source/provenance payload across stages. Use those measurements to make only lossless prompt-projection changes, evaluate them against fixed replay inputs and a small matched Azure sample, and introduce bounded stage concurrency only if answer quality and evidence/citation coverage are preserved.

**Tech Stack:** .NET 10, C#, `System.Text.Json`, `Microsoft.ML.Tokenizers`, xUnit, Azure OpenAI.

**Spec:** User-approved performance requirements in the conversation dated 2026-11-30. No separate design file was requested.

## Global Constraints

- No evidence-dropping behavior.
- No top-k retrieval.
- No ranking cutoffs.
- No fixed caps on retrieval, evidence, or context selection. The bounded model-call concurrency in Task 5 is separate and must never limit evidence or stages.
- No arbitrary context-selection limits.
- Preserve approved evidence, exact fact values, units, currency values, citations, provenance linkage, source identity, and relationship identity.
- Compact only representations demonstrated by diagnostics to be duplicated or inefficient.
- Do not introduce parallel execution until replay evaluation demonstrates preserved answer quality and evidence/citation coverage.
- New prompt-size diagnostics may contain counts, byte/token measurements, and timing only; do not add source text, fact values, citation IDs, provenance IDs, or native IDs to those diagnostics. Leave existing trace fields unchanged.
- The existing model context-window behavior is out of scope; do not add or change a runtime answer-dropping gate as part of this work.

## Review Focus

- Multibyte UTF-8 evidence: diagnostics must count encoded bytes, not UTF-16 characters. Test in Task 1 with a passage containing non-ASCII text.
- Nested citations/provenance: report their volume without double-counting them as additive section totals, and preserve the original links. Test in Tasks 1 and 3.
- Shared versus conflicting source metadata: count only exact repeats across stages, never merge records that differ in source identity or revision. Test in Tasks 1 and 3.
- Empty and single-stage packages: emit valid zero/repetition metrics and leave prompt contents unchanged. Test in Task 1.
- Parallel stage completion and cancellation: preserve stage ordering and request cancellation semantics while never limiting the number of approved candidates. Test in Task 5.

---

### Task 1: Measuring prompt payload size and stage repetition

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Generation/PromptSizeMetrics.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Generation/ModelContracts.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptStageRepetitionTracker.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Add `PromptSectionSize(long Utf8Bytes, int EstimatedTokens)` and `PromptSizeBreakdown` in `Lattice.AI.Runtime.Contracts.Generation`.
- Define `PromptSizeBreakdown` with sections `SystemInstructions`, `ConversationHistory`, `RequestEnvelope`, `Graph`, `Facts`, `Evidence`, `Citations`, `Provenance`, `ApplicationDigests`, and `Total`. Citation/provenance measurements overlap their parent sections and are attribution metrics, not additive totals.
- Add nullable init-only `PromptSizeBreakdown? PromptSizeBreakdown` to `ModelRequest`; keep the existing `PromptAssembler.Assemble(...)` signature.
- `PromptRepetitionMetrics` reports repeated candidate content, request envelope, context metadata, source metadata, and provenance counts, UTF-8 bytes, and tokenizer-estimated tokens. `PromptStageRepetitionTracker.Observe(ModelRequest)` inspects the actual assembled user payload, records stable fingerprints in memory, and returns aggregate metrics; it never returns or logs raw IDs or values.

- [ ] **Step 1: Write failing tests** named `Assemble_ReportsUtf8BytesAndTokenEstimatesByPromptSection`, `Assemble_ReportsCitationAndProvenanceAsOverlappingAttribution`, `RepetitionTracker_CountsOnlyExactRepeatedPayloadAcrossStages`, and `AnswerAsync_TracesPromptSizeMetricsWithoutRawEvidence`.
  - Assert section bytes are measured from UTF-8 serialization and token estimates use `ModelInputTokenBudget.EstimateTextTokens` with the configured tokenizer model.
  - Assert the assembled total matches the existing `ModelRequest` total; citation/provenance attribution is explicitly non-additive and does not change totals.
  - Assert the new prompt-size metric object contains only numeric size values; do not add source text, fact values, or identifiers to it.
  - Assert empty packages report zero repetition and preserve the original assembled messages.
- [ ] **Step 2: Run the focused tests and verify they fail**:

  ```powershell
  dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~ImpactAnswerServiceTests"
  ```

- [ ] **Step 3: Implement metrics in `PromptAssembler.Assemble(...)`** using the same structured prompt projection that produces the actual user message. Measure system instructions, conversation history, request/context envelope, graph claims, facts, source references/passages, application participation, and separate citation/provenance attribution. Report exact UTF-8 byte counts and tokenizer-based section estimates; retain `EstimatedInputTokens` as the assembled total.
- [ ] **Step 4: Implement `PromptStageRepetitionTracker.Observe(ModelRequest)`** and use it in `ImpactAnswerService.AnswerAsync` across the approved stages. Compare exact prompt fragments by stable IDs; report repeated content, envelope, context metadata, source metadata, and provenance counts/bytes/tokens after their first occurrence.
- [ ] **Step 5: Add numeric-only details to `prompt.assembled` trace output** and the aggregate repeated-payload details to a stage-plan trace event. Do not include source content, identifier lists, or raw serialized sections.
- [ ] **Step 6: Run the focused tests and verify they pass**, then commit the diagnostics-only change.

### Task 2: Capturing the unmodified baseline

**Files:**
- No new report file; deliver the measured breakdown in the task response.
- Reuse traces from `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`.

**Interfaces:**
- Consumes the numeric `PromptSizeBreakdown` and `PromptRepetitionMetrics` emitted by Task 1.
- Produces a baseline table by request and stage: bytes, estimated section tokens, provider-reported total input tokens, stage count, latency, and repeated source/provenance totals.

- [ ] **Step 1: Run the focused .NET tests and offline golden evaluation** before collecting a live baseline:

  ```powershell
  dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~GoldenEvaluationTests"
  ```

- [ ] **Step 2: Replay the same large investigation revision and question once** with the existing prompt representation; capture only aggregate diagnostics and provider-reported usage. Use the user-approved small Azure comparison allowance.
- [ ] **Step 3: Report exact measurements and identify candidate duplication** in graph, facts, source evidence, citations, provenance, application participation, and across-stage metadata. Label tokenizer-derived section counts as estimates and provider usage as actual totals; do not infer missing values from counts alone.
- [ ] **Step 4: Confirm compaction targets**: proceed only for measured repeated or structurally redundant representations. If a category does not demonstrate meaningful duplication, leave it unchanged.

### Task 3: Compact only measured duplication

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Keep `ContextPackage`, `ApprovedContextPlan`, and retrieval results unchanged.
- Keep `PromptAssembler.Assemble(...)` and `ModelRequest` call sites unchanged.
- Add a typed model-facing prompt projection only for the specific repeated structures identified in Task 2.

- [ ] **Step 1: Write failing losslessness tests** named `Assemble_CompactProjectionPreservesEveryApprovedEvidenceField` and `AnswerAsync_CompactProjectionKeepsEveryApprovedCandidateRepresented`.
  - Cover exact source fact values, normalized values, units, currencies, citation IDs, evidence IDs, source-native identity, revisions, provenance linkage, relationship IDs, and passage text.
  - Assert the union of stage candidate IDs is unchanged and no approved record is omitted.
- [ ] **Step 2: Run the focused tests and verify they fail** using the Task 1 test command.
- [ ] **Step 3: Implement a typed prompt projection** that factors only the duplication proven by Task 2 (for example, repeated source/provenance metadata represented once per stage and referenced by stable IDs). Keep the complete approved ledger and retrieval behavior untouched; do not add selection limits, ranking changes, caps, or failure checks.
- [ ] **Step 4: Add a representative large-package test** asserting a lower measured prompt byte/token total than the baseline while preserving all source-backed payload and linkage.
- [ ] **Step 5: Run the focused tests and verify they pass**, then commit the lossless prompt-projection change.

### Task 4: Evaluating the compact prompt before parallel execution

**Files:**
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Evaluation/GoldenEvaluationTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Existing fixtures: `OrchestrationPlatform/evals/engineering-impact/v1/`

**Interfaces:**
- Consumes the original and compact prompt projections over identical investigation revisions, questions, model deployment, output settings, and answer evaluation.
- Produces matched baseline/candidate measurements for answer quality, evidence coverage, citation coverage, stage count, input/output token usage, and latency.

- [ ] **Step 1: Add a replay assertion** that every approved candidate remains rendered and reaches the model in the compact projection; the answer's citations remain resolvable to the same evidence.
- [ ] **Step 2: Run offline golden evaluation and prompt/service tests**. The existing golden report uses fixture model responses and marks `LiveModelQualityEvaluated` false; do not present it alone as proof of live answer quality.
- [ ] **Step 3: Run a small matched Azure A/B sample** on the same fixed investigation revision and questions, first including the large-volume case. Record actual provider input/output tokens, latency, stage count, observed provider error/429 status, answer quality, evidence coverage, and citation coverage. Keep the sample within the user's approved small number of billable comparisons.
- [ ] **Step 4: Compare matched results**. Require no loss of approved evidence, no reduction in required evidence/citation coverage, and no answer-quality regression on the evaluated cases before proceeding. Report token and latency changes separately; do not infer provider retry counts because `IModelGateway` does not expose them.
- [ ] **Step 5: If quality or coverage regresses, stop before parallelization** and report the evidence; do not add runtime rejection behavior to hide the regression.

### Task 5: Bounded stage parallelism after quality preservation

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Generation/ModelContracts.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AiRuntimeOptions.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Add `MaxConcurrentAnswerStages` to `AiRuntimeOptions` and `ModelConfiguration`, defaulting to `2`; validate that it is positive and map it in `AiRuntimeServiceCollectionExtensions`. This limits in-flight model calls only, never evidence, candidates, stages, or context content.
- Preserve ordered aggregation by stage sequence and preserve user cancellation behavior.

- [ ] **Step 1: Confirm Task 4's quality/coverage acceptance criteria pass** before changing execution control flow.
- [ ] **Step 2: Write failing tests** named `AnswerAsync_RespectsConfiguredStageConcurrencyAndPreservesStageOrder` and `AnswerAsync_CancellationStillCancelsAllActiveStageCalls`.
  - Use a tracking model gateway to assert maximum simultaneous calls never exceeds the configured concurrency.
  - Assert the final answer aggregates stage results in original stage order and all approved candidate IDs are still attempted.
- [ ] **Step 3: Implement bounded concurrent stage execution** in `ImpactAnswerService`, collecting each result by its original sequence and preserving existing provider-failure and user-cancellation semantics. Do not cancel sibling stages because of a new answer-quality or evidence-count condition.
- [ ] **Step 4: Run the focused tests and offline golden evaluation**, then run the same matched Azure sample used in Task 4 at concurrency `1` and `2`.
- [ ] **Step 5: Compare latency, total tokens, observed 429/provider errors, answer quality, and evidence/citation coverage**. Retain bounded parallelism only if it improves latency without quality/coverage regression or unacceptable provider throttling; report results before changing the default above `2`.
- [ ] **Step 6: Commit the concurrency change** only after the comparison passes.
