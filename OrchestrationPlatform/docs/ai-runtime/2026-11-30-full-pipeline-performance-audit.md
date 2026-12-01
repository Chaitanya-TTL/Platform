# Full Pipeline Performance Audit

**Audit date:** 2026-11-30

**Scope:** Copilot request routing through the Lattice AI runtime, PLM Brain retrieval adapters, context compilation, prompt assembly, model calls, aggregation, citation mapping, and final UI answer.
**Purpose:** Preserve answer quality while reducing response time. This is a read-only audit; no runtime behavior was changed and no new provider request was issued for this report.

## Executive Summary

The measured latency problem is primarily **model execution over very large prompts**, not local context compilation.

The clearest end-to-end trace took approximately **263.1 seconds**:

- Ten answer-stage calls consumed **245.9 seconds**.
- A separate conversation request-brief call consumed **14.8 seconds**.
- Context compilation consumed **1.63 seconds**.
- The remaining measured wall time is approximately **0.77 seconds**.

Thus, measured model time was about **99.1%** of that request's wall time; the ten answer calls alone were about **93.5%**. The request-brief call is a real additional model call, but its quality contribution has not been isolated.

A separate prompt-measurement trace assembled 15 prompts totaling **1,591,347 estimated input tokens** and **4,647,465 UTF-8 bytes**. Fourteen provider calls reported **1,487,352 input tokens**, **13,423 output tokens**, and **286,088 ms** cumulative model latency; one of the 15 stages was cancelled. This is a different historical run from the 10-stage latency trace and must not be combined with it.

The context compiler does not simply select a top-k subset. It partitions accepted claims, facts, application-participation records, and source passages into stages that fit the configured context budget; oversized passages are split. That preserves broad evidence coverage at the cost of more model calls. Each call then processes roughly 100k tokens, so aggregate input processing becomes very large.

**Measured exact repetition is not the main token driver.** In the 15-stage trace, the tracker reported 16,154 repeated estimated tokens across context metadata, request envelope, and provenance—about 1.0% of the estimated prompt total. It reported no repeated candidate payload or source metadata. The system instructions add another 22,380 tokens of repeated exposure across those 15 calls, measured separately. Most prompt volume is therefore the large per-stage payload, not exact cross-stage duplication.

The active runtime prompt is **v2** and configured stage concurrency defaults to **2**. A prior v4/concurrency-2 replay timed out without a completed answer, so it is not evidence that v4 improved or degraded latency or quality. There is no successful, controlled current-concurrency comparison in the available traces.

### Bottom line

1. Keep all accepted evidence available; do not introduce top-k selection, evidence caps, or answer caps as a latency shortcut.
2. First run a controlled **request-brief ablation** on follow-up questions. It is the only clearly identified non-answer model call and cost 14.8 seconds in the measured request; its quality value is unproven.
3. Measure the current concurrency-2 path, then tune stage concurrency under a fixed prompt and fixed replay set. Idealized calculations show meaningful headroom, but are not a forecast.
4. Do not spend the first optimization effort stripping provenance or citations: tracked exact repetition is small, and those fields preserve traceability.
5. Improve per-call telemetry before making prompt-format or provider-caching claims.

## Evidence and Confidence

### Trace A — end-to-end latency

- Trace/request ID: `f534fd49-5d00-4b02-b3b4-481f6d046776`.
- Approximately 10 answer stages; approximately 1.1 million aggregate input tokens.
- End-to-end wall time: approximately 263.1 seconds.
- Answer-stage model time: approximately 245.9 seconds.
- Request-brief model time: approximately 14.8 seconds.
- Context compilation: approximately 1.63 seconds.
- The historical trace predates the current bounded-concurrency implementation and behaves as a serial baseline.

### Trace B — prompt and usage measurement

- 15 prompts assembled; 14 provider calls reported usage; one stage was cancelled.
- Estimated assembled input: 1,591,347 tokens and 4,647,465 UTF-8 bytes.
- Provider-reported input/output: 1,487,352 / 13,423 tokens.
- Cumulative provider latency: 286,088 ms.
- Prompt assembly was approximately 34–73 ms per stage.
- The trace predates current concurrency-2 execution. A trace ID was not retained with the available summary.

### Evidence limitations

- Trace A and Trace B are separate historical runs. Their totals are not interchangeable.
- Per-stage prompt section figures, retrieval sub-stage durations, queue time, time-to-first-token, and provider retry counts were not retained in the available trace summary. The runtime has section metrics and per-call durations, but the raw per-stage values needed for a finer breakdown are unavailable here.
- The difference between Trace B's 1,591,347 estimated tokens and 1,487,352 provider-reported input tokens is **not** evidence of a 103,995-token estimator error: the first count covers 15 assembled prompts and the latter covers 14 provider responses, with a cancelled stage.
- A previous v4 replay timed out at about 130 seconds. It changed prompt version and ran with concurrency 2, so it is not a controlled comparison with either historical trace.
- No successful v4 answer or matched v2/v4 quality comparison exists in the available evidence.
- OpenAI developer-documentation fetches for prompt caching and latency guidance returned HTTP 403. No Azure-specific prompt-caching capability or performance guarantee is asserted in this report.

## End-to-End Execution Path

| Stage | What the code does | Evidence |
|---|---|---|
| 1. User question and thread | The Copilot UI posts the user message to the CopilotKit route. The turn executor loads the investigation snapshot/thread and records a trace. | [`CopilotKitChatSurface.tsx`](../../frontend/features/lattice-next/workspace/CopilotKitChatSurface.tsx#L826), [`execute-copilot-turn.ts`](../../frontend/features/lattice-next/copilot/execute-copilot-turn.ts#L253) |
| 2. Routing | The turn executor selects UnifiedRuntime, legacy, or blocked routing based on runtime readiness. | [`execute-copilot-turn.ts`](../../frontend/features/lattice-next/copilot/execute-copilot-turn.ts#L332) |
| 3. API ingress and authorization | The engineering impact controller establishes request/trace context, resolves authorization, and calls the runtime service. | [`EngineeringImpactController.cs`](../../Orchestration.API/AI/Api/EngineeringImpactController.cs#L20) |
| 4. Conversation request brief | If conversation history is non-empty, the runtime calls the model with the full history and current question to create a brief. This happens before deterministic turn interpretation. | [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L142), [`GenerateRequestBriefAsync`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L2222) |
| 5. Interpretation and scope | Conversation-turn interpretation, entity/scope planning, and query planning are performed in runtime code. No separate LLM question-interpreter call was identified. | [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L153) |
| 6. Retrieval | Base impact/investigation evidence is retrieved; source passages, fact evidence, and application context are retrieved conditionally through PLM Brain adapters. The service awaits these retrievals in sequence. | [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L589), [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L742), [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L914), [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L1078) |
| 7. Context compilation and stage plan | The compiler normalizes/approves the context package, builds candidate decisions, then partitions stage items against the input-token budget. | [`ContextCompiler.cs`](../../Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs#L17), [`ContextCompiler.cs`](../../Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs#L1253) |
| 8. Prompt assembly | Each stage gets a structured JSON context plus system instructions, policy, domain/task guidance, selected history, and any request brief that fits. Prompt section and repetition metrics are computed. | [`PromptAssembler.cs`](../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs#L41), [`PromptAssembler.cs`](../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs#L73), [`PromptAssembler.cs`](../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs#L200), [`PromptAssembler.cs`](../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs#L298) |
| 9. Stage model execution | The runtime prepares batches of up to `MaxConcurrentAnswerStages` and uses `Task.WhenAll` within each batch. Each call returns one structured answer candidate. | [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L1754), [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L1919) |
| 10. Parsing and aggregation | Each stage output is parsed against the required JSON schema. The runtime then deterministically joins summaries and concatenates impacts, facts, application contexts, warnings, and source-evidence assertions. There is no separate final synthesis model call in this path. | [`AnswerCandidateParser.cs`](../../Lattice.AI.Runtime/Generation/AnswerCandidateParser.cs#L10), [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L2141), [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L2152) |
| 11. Citation resolution and UI mapping | Citation IDs are resolved against returned sources. The frontend maps runtime assertions into displayed claims and citation markers. | [`ImpactAnswerService.cs`](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs#L2177), [`engineering-impact-runtime-routing.ts`](../../frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts#L179) |

### Validation behavior (existing, not a latency recommendation)

- The answer parser rejects malformed JSON, unsupported schema versions, missing required properties, and assertions with missing evidence/source IDs. A parse failure fails that stage and therefore the request.
- Citation resolution is deterministic. The runtime records requested, resolved, and unresolved IDs; it does not make another model call for validation.
- The frontend filters displayed citations to known source IDs and citation-ID format. Fact and source-evidence claims with no mapped citation IDs are not included in the mapped answer. These are existing response behaviors, not new audit recommendations.
- These checks are not a material latency contributor in the measured traces. This audit recommends **no new validation, gate, or answer-dropping behavior**.

## Latency Breakdown

### Trace A: measured wall-time split

| Component | Duration | Share of 263.1s |
|---|---:|---:|
| Ten answer-stage model calls | 245.9s | 93.5% |
| Request-brief model call | 14.8s | 5.6% |
| Context compilation | 1.63s | 0.62% |
| Remaining measured work (arithmetic residual) | ~0.77s | ~0.29% |
| **Total** | **~263.1s** | **100%** |

The combined model time is about **260.7 seconds / 99.1%** of wall time. The answer-stage average is about 24.6 seconds per call, although individual durations are not available in the retained summary.

The residual is a calculated remainder, not a separately measured retrieval total. It includes interpretation, retrieval, prompt assembly, aggregation, citation resolution, and any other unitemized work. It suggests that those stages were not the dominant cost in this request, but the available summary does not provide their individual durations.

### Trace B: provider execution

Trace B reports 286.088 seconds cumulative latency over 14 provider calls, but not an end-to-end wall duration suitable for percentage calculation. It therefore cannot be used to calculate a second model-vs-non-model latency share.

### Latency conclusions

1. **Model execution dominates.** This is directly measured in Trace A.
2. **The additional request brief is material but secondary.** It added 14.8 seconds in Trace A and runs only when conversation history exists.
3. **Context compilation is measurable but small** at 1.63 seconds in Trace A.
4. **Retrieval is not yet a demonstrated bottleneck.** Code awaits the retrieval calls sequentially, but the trace summary lacks their individual durations. The end-to-end residual is small in Trace A; retrieve-stage parallelization should therefore be measured before being prioritized over model-call changes.
5. Prompt assembly itself is not a measured bottleneck: Trace B records approximately 34–73 ms per stage, compared with tens of seconds per model call.

## Token and Prompt Breakdown

### Aggregate tokens

| Measurement | Trace A | Trace B |
|---|---:|---:|
| Assembled/estimated input | ~1.1M across 10 stages | 1,591,347 across 15 prompts |
| Provider-reported input | Not retained in the summary | 1,487,352 across 14 completed calls |
| Provider-reported output | Not retained in the summary | 13,423 across 14 calls |
| UTF-8 prompt bytes | Not retained in the summary | 4,647,465 |

In Trace B, reported input was about **99.1%** of input-plus-output tokens. The system is paying the latency cost of repeatedly processing very large input contexts; answer generation/output volume is comparatively small.

### What the prompt contains

The prompt assembler serializes a structured package containing claims, source records, exact/normalized engineering facts, application participation, source passages, diagnostics, omissions, provenance, validity/freshness fields, evidence IDs, and citation IDs. The source-passage text is sent as content, not merely as a pointer. System instructions and domain/task guidance are also included on each stage call.

The compiler makes stage packages from the accepted candidate set. Candidate payloads are assigned to a stage; source references are filtered to the evidence IDs associated with that stage's items. Shared package metadata and system instructions are repeated across calls.

### Measured repetition

For Trace B, cross-stage exact-repeat tracking reported:

- Repeated candidate payload: **0 tokens**.
- Repeated source metadata: **0 tokens**.
- Repeated context metadata: **5,922 estimated tokens**.
- Repeated request envelope: **2,198 estimated tokens**.
- Repeated provenance: **8,034 estimated tokens**.
- Total of the tracked categories above: **16,154 estimated tokens**, about **1.0%** of 1,591,347 estimated prompt tokens.

The runtime system instructions were about **1,492 tokens per stage**, or **22,380 tokens** over 15 stages. This is a separate measurement from the repeated-payload categories above.

These metrics do **not** prove there is no duplication: they count exact repeated payloads across stages and do not capture semantic overlap, all within-stage repetition, or every form of repeated history. Citation/provenance attribution fields can overlap broader prompt categories; do not add overlapping diagnostic subtotals together.

**Conclusion:** some metadata, provenance, and fixed instructions are repeatedly serialized, but the observed exact repetition is a small fraction of total input. Removing evidence/provenance to chase this fraction risks answer quality while leaving the dominant large stage payload intact.

## Why There Are Many Stages and Why They Are Large

`ContextCompiler.CreateApprovedPlan` forms items from all compiled claims, engineering facts, application-participation records, and source-evidence passages. It deterministically orders them, then builds each stage by searching for the largest next contiguous group that fits the configured estimated context budget. It splits a passage that is too large to fit by itself.

Therefore:

- Stage count grows with the accepted evidence volume and the per-stage context allowance.
- Ten stages do not mean ten independent user questions or ten planning steps; they are ten model answer passes over partitions of the accepted evidence.
- The prompt is large because each stage is already close to the context allowance and includes its partition's source content plus package metadata and instructions.
- The compiler does not apply a global top-k cap as its primary strategy. It increases stage count to carry the accepted set through the model.
- The compiler can mark an individual item oversized if it cannot fit even by itself; that is an edge case to inspect in its diagnostics, not the observed cause of the 10-stage latency trace.

## Root-Cause Analysis

### 1. Dominant cause: repeated large-context model prefill

The system sends approximately 1.1–1.6 million aggregate estimated input tokens across stage calls in the measured runs. The 10-stage trace directly attributes about 245.9 seconds to those answer calls. Large prompt processing is therefore the primary measured root cause.

### 2. Extra LLM request for conversation brief

When history exists, `GenerateRequestBriefAsync` sends the full conversation history and current question to the model before turn interpretation. The final answer prompt then includes selected conversation history and, when it fits, the generated brief. This is a confirmed second use of a model on conversational material. Its 14.8-second cost is measured in Trace A; its incremental answer-quality value is not.

This is the best first ablation candidate, not a proven useless call. It may improve follow-up resolution; removing it without a held-out follow-up comparison could regress that behavior.

### 3. Stage count multiplies answer-call latency

Each partition requires a separate answer call. This is the current architecture's way of preserving more context than a single request can hold. The stage count itself is not arbitrary, but ten expensive model calls multiply latency. Bounded concurrency was added later; no successful matched trace establishes its current speedup.

### 4. Duplicate serialization exists, but is not the main cost

The prompt assembler serializes a structured context for each stage. The compiler also serializes candidate packages repeatedly to estimate token size while packing stages. This is redundant local work and can be simplified without dropping information, but compilation measured 1.63 seconds in Trace A. It is not the first optimization target.

### 5. Retrieval serialization/latency remains under-instrumented

Retrieval is awaited sequentially in the runtime path. That is a potential optimization only if the calls are independent and materially slow. Available traces do not support a latency estimate for parallelizing them. Given Trace A's small residual after model and compilation durations, it is not currently a demonstrated primary cause.

### 6. Provider-side latency components are not exposed

The gateway records total call duration and token usage. The trace explicitly says provider SDK retries are not exposed; time-to-first-token, queueing, throttling, and separate network/provider compute time are also not present in the available evidence. This prevents a deeper split of model execution time into prompt prefill vs provider queue vs generation.

## Assessment of Intermediate Work and Architectural Baggage

| Component | Evidence-based assessment | Recommendation |
|---|---|---|
| Request-brief model call | Confirmed extra model call on history-bearing requests; 14.8s in Trace A. It receives full history before turn interpretation; final prompts also carry selected history and optionally the brief. Quality contribution is unmeasured. | Run a controlled on/off ablation for follow-ups. Do not remove until answer quality and continuity are compared. |
| Per-stage answer calls | Produce the actual structured answer for each partition. No separate final synthesis call exists. These calls are expensive but are part of the current method for presenting all accepted evidence within the configured context window. | Preserve evidence. Test concurrency and lossless input efficiency before changing the partitioning policy. |
| Deterministic aggregation | Joins summaries and concatenates structured assertions; no additional LLM call. | Retain unless evaluation demonstrates a correctness issue; it is not a latency driver. |
| Citation resolution | Deterministic mapping/diagnostics after model output. | Retain; measured as a local post-processing step and not implicated in minutes of latency. |
| Context compiler token estimation | Re-serializes packages while testing candidate group sizes and serializes again for the final prompt. This is computationally repetitive. | Consider only after model-path improvements; a full removal could save no more than the measured 1.63s compilation time on Trace A. Preserve the same accepted candidate set. |
| Exact repetition tracker | Adds local serialization/token-count work and provides useful diagnostic data. | Keep while auditing prompt efficiency; do not treat it as a production answer stage. Benchmark its CPU cost only if local compilation becomes material. |
| Prompt metadata/provenance | Repeated, but tracked repetition is around 1% of estimated prompt total. Provenance supports attribution and citations. | Do not remove fields based on these traces. Try lossless encoding or reusable prefixes only with exact output/citation comparisons. |
| Sequential retrieval adapters | Code awaits base evidence and then conditional source/fact/application retrieval. Individual durations are unavailable. | Measure each call and dependency first. Parallelize only independent calls and validate PLM Brain capacity/consistency. |

## Answers to the Key Questions

1. **What percent of latency is model execution?** About 99.1% including the request brief and 93.5% for answer stages alone in Trace A.
2. **Why many stages?** The compiler partitions accepted evidence across stages to fit the configured input budget. Evidence volume—not a fixed number of reasoning steps—drives stage count.
3. **Why so many prompt tokens?** Each stage sends large structured evidence payloads and passage text, plus instructions and shared metadata. The per-stage prompts are approximately 100k tokens in the available traces.
4. **Is the same information sent repeatedly?** Yes, some shared fields and instructions; exact repeated payload measured about 1% of the estimated total in Trace B. The majority is not exact cross-stage repetition.
5. **Metadata/provenance/citations/graph serialization?** Yes. Stage packages serialize metadata/provenance and source IDs; citations and provenance are represented in structured fields. The measured repeated provenance category was 8,034 estimated tokens. No measured trace attributes a large fraction of total tokens to exact duplicate graph/evidence content.
6. **Are intermediate calls improving quality?** No controlled ablation establishes this. The request brief is the only identified model-in-the-middle call; its latency is known and quality effect is not.
7. **Which internal calls are necessary?** The partition answer calls generate the answer segments. The request-brief call is conditional and is the first ablation candidate. The final aggregation/citation mapping is deterministic and invokes no model.
8. **What can be deterministic?** Question/turn interpretation, scope planning, evidence retrieval, serialization, token budgeting, stage grouping, aggregation, citation resolution, and UI mapping are already deterministic/code-driven. The brief could potentially be replaced by existing structured conversation state, but that is an unproven quality change.
9. **How do mature systems typically address this class of problem?** The applicable general patterns are: keep evidence selection separate from answer generation; use bounded parallelism for independent calls; use a deterministic reducer when generated outputs already have a stable schema; reuse/cache stable prompt prefixes only when the serving provider/model supports it; and instrument per-call latency, tokens, retries, and queue/first-token time. These are general patterns, not verified claims about this Azure deployment.
10. **What would not be rebuilt first in a PoC?** A second LLM pass over full conversation history without an ablation, redundant full-object serialization for every token-budget probe, and any further orchestration layer that does not change answer quality or latency measurably. The current multi-stage path is more sophisticated than a one-pass RAG flow, but its evidence-preservation behavior is valuable and should not be replaced with a smaller, lossy context.

## Ranked Optimization Opportunities

| Rank | Opportunity | Expected impact | Risk and evidence |
|---:|---|---|---|
| 1 | **Ablate request brief for history-bearing turns** | Trace A shows up to 14.8s (5.6% of that request) attributable to the extra call. First-turn requests see no saving. | Follow-up continuity may regress. Run the same follow-up set with brief on/off and compare resolved subjects, answer correctness, citations, and latency. This is the most directly measurable first experiment. |
| 2 | **Measure and tune stage concurrency** | On the serial 10-stage baseline, ideal equal-duration scheduling at concurrency 2 would reduce answer-stage wall time from 245.9s to about 123s. Including the same brief/compile/residual gives an idealized total near 140s (~47% lower). Four-way concurrency would give an idealized three waves (~74s stage time, ~91s total). These are mathematical bounds, **not forecasts**. | Actual provider latency may increase under concurrency due to throttling, queueing, or shared capacity. Current code defaults to 2, but the available v4 replay timed out and is not a controlled successful measurement. Compare same prompt and question at 1/2/4 concurrency; observe p50/p95, failures, actual token usage, and quality. |
| 3 | **Add missing model-call telemetry** | No direct response-time reduction, but it identifies provider queue/prefill/generation/retry causes and makes later optimization evidence-based. | Low answer-quality risk. Record per-call wall time, time-to-first-token if available, actual usage, stage sequence/count, concurrency, retries/throttles, and per-section token estimates. Avoid logging sensitive full prompts by default. |
| 4 | **Losslessly compact stable prompt representation / investigate prefix reuse** | Potentially reduces repeated input processing, but current exact-repeat metrics only show a small repeated fraction. No defensible latency percentage is available. | Dropping field meaning, exact values, citations, provenance, or source identity could regress quality. Preserve all semantic information and compare structured outputs and citations. Confirm Azure deployment support before claiming prompt-cache gains. |
| 5 | **Measure retrieval fan-out; parallelize only independent calls** | Unknown. Runtime currently awaits retrieval operations sequentially; Trace A does not isolate their durations and leaves only a small aggregate residual after measured model/compile time. | Parallel calls can increase PLM Brain load or create inconsistent snapshots if dependencies exist. First add per-retriever spans and verify shared snapshot/version semantics. |
| 6 | **Reduce repeated compiler serialization/tokenization without changing accepted candidates** | At most the measured 1.63s compilation duration in Trace A; likely a secondary improvement. | Incorrect incremental accounting could change stage boundaries or omit candidates. Require identical candidate-to-stage mapping and estimated budgets in regression tests. |

## Recommended Implementation Order

1. **Capture a reproducible baseline without changing prompt or concurrency.** Use the same investigation snapshot and fixed question set. Record prompt version, concurrency, per-stage estimated and provider-reported tokens, call duration, request-brief duration, retrieval spans, and total wall time. No answer-quality gate should be added to production.
2. **Run request-brief ablation on follow-up questions.** Compare current v2 with the brief enabled/disabled, changing no other variable. Evaluate continuity, entity/scope resolution, facts, citations, source-application coverage, answer availability, and latency. If it does not materially improve quality, remove or bypass that call; if it does, target only the smallest history input that preserves the improvement.
3. **Benchmark concurrency 1, 2, and 4 under the same active prompt.** The active prompt is v2. Do not use the failed v4 replay as a concurrency result. Choose the fastest setting that keeps provider failures and quality stable; do not add a stage-count limit.
4. **Instrument retrieval and provider sub-stages.** Measure base PLM Brain retrieval, source passages, facts, and application context individually; capture provider retries/throttling and first-token timing if the SDK exposes them.
5. **Test lossless prompt efficiency.** Preserve every accepted evidence item, exact source value, unit/currency, provenance, evidence ID, citation ID, and application identity. Compare field-level output, citation validity, coverage, latency, and actual provider tokens.
6. **Only then optimize compiler serialization.** Verify that an optimized estimator yields exactly the same accepted candidate set and stage membership before attributing any user-visible benefit.

### Quality-preserving replay criteria

Use the existing easy/medium/hard and follow-up questions, with fixed snapshot revisions. Compare:

- Exact facts and their units/currency.
- Claim-to-source citation correctness and unresolved citation IDs.
- Source-application and evidence coverage.
- Follow-up resolution and answer availability.
- Structured output parsing success and user-visible answer completeness.
- End-to-end latency, per-stage latency, estimated and provider-reported tokens, and timeout/failure rate.

These are evaluation measurements, not new runtime checks that suppress answers.

## Post-audit workload-alignment update

The runtime now carries the typed question workload into context compilation. For exact-field, source-passage, and application-inventory workloads, the compiler first attempts a context containing only the corresponding retrieved facts, passages, or participation records. It uses that context only when the requested evidence is accepted; otherwise it compiles the original full evidence. Impact, exhaustive, and follow-up workloads remain broad.

This changes model context and potential stage count, **not primary retrieval fan-out**: subjectless requests still fetch investigation-wide graph evidence, and optional evidence providers still run to preserve fallback coverage. A synthetic regression case with 30 graph relationships required multiple 800-token stages, while the same graph plus one available requested fact compiled to one stage. This is a stage-count test, not a live latency or answer-quality measurement.

The baseline replay, request-brief ablation, concurrency 1/2/4 comparison, and production-scale workload-to-retrieval measurement remain outstanding. No latency improvement is claimed from this change.

## .NET Hot-Path Pattern Scan

**Scope:** 13 C# files directly on the runtime/model/retrieval path: `ImpactAnswerService`, `ContextCompiler`, `PromptAssembler`, `PromptStageRepetitionTracker`, `ModelInputTokenBudget`, `AnswerCandidateParser`, `QuestionInterpreter`, `ConversationTurnInterpreter`, `AzureOpenAiModelGateway`, `AiRuntimeOptions`, `PlmBrainClient`, `PlmBrainSourceEvidenceRetriever`, and `PlmBrainFactEvidenceRetrievers`.

| Scan recipe | Hits |
|---|---:|
| Literal `IndexOf` without `StringComparison` | 0 |
| `Substring` calls | 0 |
| Literal `StartsWith`/`EndsWith` without comparison | 0 |
| Literal `Contains` calls | 1 |
| `.ToLower()` / `.ToUpper()` | 0 |
| Three-or-more chained `Replace` calls on one line | 0 |
| `params` declarations/usages | 2 |
| LINQ `All`/`Any` over `char` | 0 |
| Static readonly `Dictionary` declarations | 0 |
| Static readonly `FrozenDictionary` declarations | 0 |
| `new List<T>` sites | 24 |
| `new Dictionary<T>` sites | 7 |
| LINQ `Select`/`Where`/`Cast`/`Take`/`Aggregate` call sites | 197 |
| `RegexOptions.Compiled` occurrences | 16 |
| `GeneratedRegex` occurrences | 0 |
| `new Regex(...)` constructions | 0 |
| `new HttpClient(...)` constructions | 0 |
| `new JsonSerializerOptions(...)` constructions | 0 |
| `async void`, `.Result`, or `.Wait()` | 0 |
| Class declarations | 13 sealed; 1 static (non-inheritable) |

This pattern scan is not a profile. It found no obvious inheritable unsealed class, synchronous waits, per-call `HttpClient` construction, or uncompiled `new Regex` hot-path issue. The LINQ/list/dictionary counts are not findings by themselves; the measured compiler serialization/tokenization loop is the relevant local-work candidate, and its measured duration is small compared with model calls.

## Known Issues and Open Questions

- Current concurrency 2 has not been validated in a successful matched live comparison in the available trace set.
- The most recent v4 replay timed out, so v4 is not promoted and no quality/latency claim can be made from it.
- The active prompt remains v2; v4 assets are staged.
- Exact per-stage prompt-section token counts and raw model-call durations are not available in the retained trace summary.
- Provider SDK retry counts are explicitly not exposed by `IModelGateway`.
- No experiment isolates the quality contribution of the request brief.
- Retrieval awaits are sequential in code, but per-retriever timing and dependency data are missing.
- The actual Azure deployment-to-model mapping is configuration-dependent; the code uses a configured deployment name. Do not infer the deployed model solely from the tokenizer name.
- `MaxOutputTokens` defaults to 1,024 in `AiRuntimeOptions`; this is not the measured latency cause. This audit does not recommend reducing output allowance.
- The code contains existing schema/citation handling described above. No new answer gate is proposed.

## Key Source Files

- [ImpactAnswerService.cs](../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs) — orchestration, request brief, retrieval, stage execution, aggregation, citation resolution.
- [ContextCompiler.cs](../../Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs) — candidate context and budgeted stage packing.
- [PromptAssembler.cs](../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs) — context JSON, system instructions, history selection, request-brief injection, prompt metrics.
- [PromptStageRepetitionTracker.cs](../../Lattice.AI.Runtime/Prompts/PromptStageRepetitionTracker.cs) — exact-repeat measurements and category accounting.
- [ModelInputTokenBudget.cs](../../Lattice.AI.Runtime/Generation/ModelInputTokenBudget.cs) — tokenizer-backed estimates and budget checks.
- [AnswerCandidateParser.cs](../../Lattice.AI.Runtime/Generation/AnswerCandidateParser.cs) — structured answer parsing.
- [AzureOpenAiModelGateway.cs](../../Lattice.AI.Runtime.Azure/Models/AzureOpenAiModelGateway.cs) and [AiRuntimeOptions.cs](../../Lattice.AI.Runtime.Azure/Models/AiRuntimeOptions.cs) — model request, output allowance, timeout, and concurrency configuration.
- [PlmBrainClient.cs](../../Orchestration.API/AI/Adapters/PlmBrainClient.cs), [PlmBrainSourceEvidenceRetriever.cs](../../Orchestration.API/AI/Adapters/PlmBrainSourceEvidenceRetriever.cs), and [PlmBrainFactEvidenceRetrievers.cs](../../Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs) — retrieval adapters.
- [execute-copilot-turn.ts](../../frontend/features/lattice-next/copilot/execute-copilot-turn.ts) and [engineering-impact-runtime-routing.ts](../../frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts) — frontend routing and response mapping.
