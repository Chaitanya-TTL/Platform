# Broad Copilot Answer Latency Design

**Status:** Approved; implementation in progress  
**Date:** 2026-12-01

## Intent

Reduce the end-to-end latency of complex and broad Copilot answers by changing how the existing approved evidence is compacted, grouped, and sent to the model. The user-set targets are **under 10 seconds for narrow questions** and **under 20 seconds for complex or broad questions**. These are response targets, not timeout values.

The design must preserve cross-application coverage, exact facts, evidence provenance, and citations. It must not satisfy the latency target by truncating the answer, dropping evidence behind a cap or gate, returning a partial answer early, or increasing the provider timeout.

## Current Behavior and Evidence

The current path is:

1. `ImpactAnswerService` interprets the request, retrieves evidence, and asks `ContextCompiler` to compile an approved context.
2. `ContextCompiler` creates a ledger and partitions claims, facts, application participation, and source passages into token-budgeted context stages.
3. `ImpactAnswerService` assembles a prompt for every stage, executes stages in configured-size batches, and waits for each batch before starting the next.
4. The service combines stage candidates by concatenating their summaries and combining their structured facts, impacts, application contexts, and source evidence. It does not currently have a distinct final synthesis call.
5. Citation resolution runs against the assembled answer and the original evidence.

Relevant implementation is in [`ImpactAnswerService.cs`](../../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs), [`ContextCompiler.cs`](../../../Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs), and [`PromptAssembler.cs`](../../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs).

Previous live traces show the broad route can produce 18 stages, with individual prompts around 99k–103k estimated input tokens. Some runs had hundreds of thousands of observed input tokens in total, took over a minute, and returned no citations before timing out. Some of those requests were simple lookups that had been routed broadly, so they are not a controlled broad-question benchmark and will not be used to change narrow routing here.

### Controlled pre-change replay — 2026-12-01

All four fixed questions were run in fresh conversations against Steering investigation revision 1, with the current model configuration unchanged. Elapsed time is from the UI's submitted-turn timer through rendered completion. A response without citations is unverified, not a grounded success.

| Question | UI elapsed | Workload and trace | Result |
|---|---:|---|---|
| “What is the unrestricted SAP stock for this material?” | 11.921 s | Narrow; no fact candidates or citations in the answer. | Answer said “10 units”; unverified. |
| “What is the Configit product-model code?” | 7.736 s | Narrow; two Configit fact candidates, no citations. | Included `OP` and `STR`; unverified. |
| “Summarize everything captured in this Steering investigation.” | 86.3 s (server turn 86.206 s) | Broad; 19 stages, 6 model invocations started (5 responses and 1 timeout), with 2 concurrent calls per wave. Estimated input was 101,219–103,667 tokens per call. Trace counts: 1,547 facts, 1,441 source passages, 490 application-participation entries, 3,478 candidate decisions, and 54 omission reports. Five completed calls reported 513,718 input and 4,086 output tokens; retry counts are not exposed. | Failed with “The answer model request timed out.” Zero citations. |
| “How is Steering represented across SAP, Configit, Windchill, and Codebeamer?” | 126.9 s (server turn 126.516 s) | Broad; 19 stages, 8 model invocations started (7 responses and 1 timeout), with 2 concurrent calls per wave. Estimated input was 101,236–103,684 tokens per call. Trace counts: 1,547 retrieved facts; 1,503 compiled facts, 1,441 source passages, 480 application-participation entries, 3,478 candidate decisions, and 54 omission reports. Seven completed calls reported 719,154 input and 6,229 output tokens; retry counts are not exposed. | Failed with “The answer model request timed out.” Zero citations. |

Both broad cases missed the `<20 s` target by more than a minute and returned no answer. The evidence supports a context/orchestration bottleneck: broad compilation takes about 3–7 seconds, while the current runner serializes 19 stages into sequential two-call waves, repeatedly sending approximately 100k-token prompts. These measurements do not establish provider capacity or retry behavior. The two narrow controls are not both verified successes: the stock result exceeded its `<10 s` target and neither narrow answer had citations.

`MaxConcurrentAnswerStages` defaults to 2. The current runner processes each batch concurrently, but batches sequentially. `PromptAssembler` serializes extensive fact, source, citation, and provenance data for each stage; `PromptStageRepetitionTracker` already measures repeated prompt content and metadata. Existing tests assert that all context stages are processed, stage order is preserved, citations and later-stage facts survive, active calls cancel, and a later-stage failure does not return a partial answer.

The working tree currently contains user edits to the v2 `domain-guidance.md` and `impact-task.md` prompt files. This design does not authorize overwriting or reverting those edits.

### Candidate live replay — 2026-12-02

Both broad candidate replays used fresh conversations, Steering investigation revision 1, and the unchanged `gpt-4o-mini-2024-07-18` deployment. No timeout or concurrency setting was changed.

| Question | UI and server elapsed | Candidate workload | Result |
|---|---|---|---|
| “Summarize everything captured in this Steering investigation.” | UI: 233.8 s; server turn: 233,676 ms; map phase: 222,656 ms. | 14 map requests; 3,424 candidate deliveries; estimated map input 1,420,501 tokens versus 2,280,386 before compaction; 11 model responses and 3 timeouts; successful calls reported 1,039,872 input and 8,597 output tokens; observed concurrency 2. | Failed with “The answer model request timed out.” No reducer result and zero citations. |
| “How is Steering represented across SAP, Configit, Windchill, and Codebeamer?” | Browser transport failed after about 97.3 s with `ERR_NETWORK_IO_SUSPENDED`; no UI answer rendered. The server continued processing and recorded a failed turn at 228,827 ms; map phase: 223,229 ms. | 14 map requests; 3,424 candidate deliveries; estimated map input 1,420,627 tokens versus 2,280,414 before compaction; 11 model responses and 3 timeouts; successful calls reported 1,039,958 input and 7,240 output tokens; observed concurrency 2. | Server returned “The answer model request timed out.” No reducer result and zero citations. |

Both candidate broad cases fail the `<20 s` acceptance target. Compaction reduced estimated input by about 38%, but the remaining 1.42 million estimated tokens, 14 map calls, and three timed-out calls still dominate. For the cross-application replay, the first model invocation did not start until about 39.7 seconds after submission; context compilation itself took 3.0 seconds, so roughly 34 seconds elapsed after compilation before model work began. The browser transport failure in that run is distinct from the eventual server-side model timeout and is not a successful or fast answer.

These runs establish the measured gap, not provider capacity or a safe higher concurrency. The map stage failed before reduction, so answer quality, citations, and cross-application synthesis could not be evaluated. Candidate narrow controls have not been replayed; narrow-path preservation and its `<10 s` target remain unverified. Do not claim acceptance or increase concurrency without deployment-capacity evidence.

## Goals

- Make each representative narrow replay complete in under 10 seconds without changing narrow routing or retrieval behavior.
- Make each representative complex/broad replay complete in under 20 seconds from question submission to the final answer rendered in the UI.
- Retain the current approved evidence and citation-resolution source of truth.
- Produce a connected cross-application answer instead of merely concatenating independent stage summaries.
- Reduce repeated prompt overhead and avoid serial waves of many large calls.
- Measure full-pipeline latency, per-stage latency, model calls, estimated and provider-reported tokens, application coverage, exact fact coverage, and citation resolution.

## Non-Goals and Constraints

- Do not alter narrow-question routing, `QuestionInterpreter`, `FactFieldNeedResolver`, or the existing narrow retrieval path.
- Do not change authorization, retrieval eligibility, existing evidence approval, or citation-resolution policy.
- Do not add a runtime answer-dropping gate, response cap, top-k cutoff, completeness gate, or partial-answer fallback.
- Keep every candidate in the current approved ledger model-visible to at least one map request. Do not select or drop candidates to meet a latency target; every generated work item must be processed.
- Do not increase the Azure provider timeout or disable SDK retries to make timing appear better.
- Do not activate prompt v4 or alter the user's uncommitted v2 prompt edits.
- Do not add hybrid retrieval in the first implementation. Consider it only if fixed replay evaluation shows that it improves evidence recall without losing required facts or citations.
- Keep the configured model and deployment unchanged for the first comparison so latency changes can be attributed to pipeline changes.
- Offline evaluation is allowed to measure quality and performance; it must not become a new runtime gate that discards answers.

## Approaches Considered

### A. Losslessly compact the current staged pipeline

Deduplicate repeated serialization and provenance references, reduce redundant model-facing metadata, and keep the existing stage orchestration.

**Trade-off:** Lowest architectural risk and likely lower tokens per stage, but it does not remove the number of stage calls or the sequential batch waves.

### B. Use coverage-first hybrid retrieval and one synthesis

Combine exact/keyword and semantic matching across participating applications, then send the retrieved evidence to one synthesis call.

**Trade-off:** Could greatly reduce context, but any relevance filter risks excluding evidence needed for a broad answer. It is not selected for the initial implementation; it may be evaluated later and must not use a fixed top-k cutoff.

### C. App-aware parallel map/reduce with lossless compaction — selected

Build compact, citation-linked evidence packs from the current approved ledger, group by source application, process the packs in parallel, and synthesize the map results into one cross-application answer. Pair this with lossless deduplication. Use hybrid retrieval only if replay evaluation demonstrates better coverage.

**Why selected:** It addresses both repeated/oversized model context and serialized stage latency while retaining the current retrieval and evidence-approval behavior. It also adds a real synthesis step, improving coherence over concatenated stage summaries.

**User decision:** Every approved candidate must remain visible to the map model. Initial implementation may deduplicate only equivalent representations and repeated metadata; it may not use question relevance to hide candidates from the model.

## Proposed Design

### 1. Preserve the existing request and evidence boundary

Keep request interpretation, authorization, source retrieval, scope planning, and evidence approval unchanged. The new orchestration begins from the validated `ContextPackage` ledger, which remains authoritative for facts, claims, provenance, and citations.

The current compiler combines ledger validation with model-stage token packing. For broad requests, the new packer must be allowed to use the validated ledger even when the old stage packer reports `ContextWindowExceeded`; it then applies lossless compaction and partitions every candidate into map work. Do not bypass `Denied`, evidence-binding failures, or other existing evidence-approval outcomes. Keep the existing compilation and stage-packing path unchanged for narrow requests.

This keeps narrow behavior untouched and prevents the latency work from silently changing which source records are retrieved or approved.

### 2. Build compact, application-aware map packs

Add a deterministic pack-building step that reads the validated ledger and creates model-facing packs:

- Group engineering facts, application participation, and source passages by their `SourceApplication`.
- Associate a single-application claim with the application represented by its evidence sources.
- Put claims supported by multiple applications, or claims whose source application cannot be resolved safely, in a shared cross-application pack.
- Attach the source references needed by each pack, deduplicating repeated references while retaining every evidence ID and citation ID.
- Ensure every ledger candidate is included in at least one model-visible work item. Do not use relevance ranking, a candidate count cap, or omission fallback in this step.

The model-facing representation may omit repeated envelope fields or redundant metadata only when the full ledger retains them and the omitted representation does not change exact values, units, lifecycle state, freshness, relationship meaning, uncertainty, source identity, or citation linkage. Exact fact values and all IDs used for citation resolution must remain unchanged. Identical duplicate records may be compacted only when their values and provenance agree; conflicting values remain distinct.

If a pack exceeds the configured model input allowance, split it into smaller work items and process all of them. The split must preserve the complete set of candidates and citations; it is not permission to truncate or discard content. If the full approved evidence still cannot fit after lossless compaction and partitioning, report that measured limitation rather than hiding candidates to claim the latency target.

### 3. Run map work in parallel

Use one map request per application pack where it fits. Run independent map requests concurrently, with concurrency tuned from measured deployment capacity rather than assumed. If an application pack requires multiple pieces, run all pieces and include all results in the reduce stage.

Map prompts should use the current answer schema and return citation-linked facts, claims, source evidence, and concise application findings. They must not invent values, strengthen relationship predicates, or remove material uncertainty. Role-specific prompt assets, if needed, must be versioned separately from the existing `engineering-impact/v2` files.

### 4. Add one cross-application synthesis

After all map requests complete, make a final reduce request using the compact map outputs and shared cross-application claims. The reduce prompt should produce one coherent answer using the existing answer-v2 response shape. It must preserve exact structured values and source IDs from map results, and connect applications only with predicates supported by the supplied evidence.

The existing citation-resolution path must resolve the final answer against the original approved ledger, not against a reduced or model-authored source list. Keep the existing all-stage completion behavior; do not return a partial answer when a map or reduce request fails.

### 5. Retain and extend measurement without changing answer behavior

Reuse current trace and prompt-size telemetry. For map and reduce work, record:

- application/work-item group and candidate counts;
- per-pack and complete-request estimated input tokens;
- provider-reported input/output tokens when available;
- prompt-assembly, provider, map, reduce, citation-resolution, and end-to-end durations;
- provider status, retry timing, and `Retry-After` when exposed safely;
- citations requested/resolved and participating applications represented.

Do not log raw evidence or prompt payloads to add these measurements. Preserve current timeout and retry behavior.

## Evaluation and Acceptance

Create a fixed replay set with separate narrow controls and complex/broad cases. Broad cases must exercise multi-application narratives, cross-application claims, exact values, source passages, and relevant partial/stale evidence. Use fresh conversations for equivalent baseline and candidate runs, and record the same input evidence and model deployment for both.

The evaluation must report every case plus p50, p95, and worst-case latency; do not hide misses behind an average. Measure from UI question submission through the rendered final answer. A timeout or failed request is a failed case, not a fast answer.

In deterministic tests, assert that every unique approved candidate ID and its evidence/citation IDs appear in at least one map input, and that no unique candidate disappears during partitioning or compaction.

Acceptance targets:

- Each narrow control remains behaviorally unchanged, keeps its citation behavior, and completes in under 10 seconds.
- Each representative complex/broad case completes in under 20 seconds without increasing the timeout.
- Required facts, application coverage, source citations, and supported relationship predicates are preserved or improved against the same-input baseline.
- Cross-application outputs read as one synthesized product/lifecycle answer rather than a concatenation of independent summaries.
- No new runtime answer-dropping gate or cap is introduced.

The existing synthetic few-shot evaluation measures prompt structure and estimated input tokens; it explicitly does not measure live model quality or latency. It may be reused for structural checks, but it is not sufficient to certify these acceptance targets. Use replay and live provider measurements for the end-to-end comparison.

## Risks and Decisions

- **Provider capacity may limit parallelism.** Measure deployment latency, concurrency, and throttling before selecting the map concurrency. Do not disable retries; do not claim a provider cause without status evidence.
- **Per-application evidence may still be too large.** Process all required work items and measure the result. If lossless compaction and parallelization do not achieve the target, return with evidence before proposing a retrieval/model change that could affect coverage.
- **Map outputs can omit useful facts.** Preserve source IDs and exact values in structured map outputs; test against labeled evidence and citations. This is an offline evaluation concern, not a new runtime rejection gate.
- **Cross-app claims may be misgrouped.** Use evidence-source identity to assign claims; keep multi-source or unresolved claims in the shared pack.
- **Prompt changes may conflict with the user's local edits.** Keep those edits intact and put any map/reduce role instructions in separate versioned assets.

## Components Expected to Change After Approval

- [`ImpactAnswerService.cs`](../../../Lattice.AI.Runtime/Application/ImpactAnswerService.cs): orchestrate application maps, parallel execution, reduce synthesis, and existing citation resolution.
- [`PromptAssembler.cs`](../../../Lattice.AI.Runtime/Prompts/PromptAssembler.cs): serialize compact map/reduce context while retaining the authoritative ledger separately.
- A focused evidence-pack builder near the context compilation code, reusing [`ContextPackage.cs`](../../../Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs) as input and preserving its evidence identity.
- Versioned map/reduce prompt assets separate from the user's modified v2 prompt files.
- [`ImpactAnswerServiceTests.cs`](../../../Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs), context compiler tests, and prompt assembler tests: preserve candidate/citation coverage, prove app grouping and concurrency, and test that the reducer produces the final schema.
- A fixed broad-answer replay/evaluation set and a live measurement report; existing retrieval-only and prompt-token-only evaluations are not substitutes.

This approved design has implementation work in progress. The broad-answer latency target remains unmet, and the complete fixed-set candidate replay is not yet complete.
