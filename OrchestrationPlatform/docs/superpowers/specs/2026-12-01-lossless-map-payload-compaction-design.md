# Lossless Map Payload Compaction Design

**Status:** Draft for user review  
**Date:** 2026-12-01  
**Parent design:** `2026-12-01-broad-copilot-answer-latency-design.md`

## Intent

Continue the broad-answer latency work after its first live candidate replay missed the target by a wide margin. Preserve every approved ledger candidate and its meaning while reducing repeated model-input tokens, then test higher map concurrency only at a level supported by measured deployment behavior.

The target remains under 20 seconds from question submission through the rendered broad answer. This is a latency objective, not permission to increase provider timeouts, alter the model deployment, or return partial answers.

## Evidence from the First Candidate Replay

The summary replay was run against Steering investigation revision 1 after rebuilding the Development API with the current runtime. The UI showed `5:02.9`; map-phase telemetry ended as cancelled after `297,349 ms`, before reduction. The measured map work comprised:

- 4 application packs and 20 generated map work items.
- 3,424 candidate deliveries across the generated work items.
- 2,303,366 estimated input tokens across the 20 work items.
- Configured map concurrency of 2.
- Per-call estimates ranging from about 24,500 to 126,976 tokens; the largest calls each contained roughly 117–222 candidate deliveries.
- 18 calls had started when cancellation was recorded; several provider calls had timed out. No reduce call or grounded final answer was produced.

The request was not a valid success against the latency target. The scale of the lossless map workload and large serialized inputs explain why the current implementation cannot meet the target at concurrency 2. They do not establish deployment capacity for higher concurrency, nor do they identify a provider retry or quota policy.

## Goals

- Preserve every unique approved candidate and every distinct exact value, conflict, provenance link, evidence ID, citation ID, source reference, relationship meaning, uncertainty, and full source-passage text.
- Reduce map request size by compacting the wire representation and representing exact duplicate content once only when its semantic content and provenance are identical.
- Retain a deterministic mapping from compact references to the original ledger IDs so final citations continue to resolve against the original ledger.
- Run all generated map work using a measured concurrency setting that improves broad latency without introducing provider throttling, timeouts, or evidence loss.
- Keep the existing answer-v2 response shape and final reduce/citation-resolution path.
- Verify the fixed replay set against the same snapshot, model, and deployment; report failed cases as failures.

## Non-Goals and Constraints

- Do not filter, rank, cap, truncate, or omit approved candidates or source-passage text.
- Do not merge records with conflicting values or provenance.
- Do not add a runtime completeness check, answer rejection gate, partial-answer fallback, or any other behavior that can drop an answer.
- Do not change authorization, retrieval eligibility, evidence approval, narrow routing, or citation-resolution policy.
- Do not change the provider timeout, retry policy, model, deployment, or user-owned v2 prompt files.
- Do not add a second model, external compression service, or new dependency.
- A compact-reference decoder is representation translation only; it must not reject an answer or substitute evidence.

## Approaches Considered

### A. Lossless compaction only

Use a versioned sparse/column-oriented map payload: define field keys once, move repeated pack-level values into shared metadata tables, omit null-valued optional fields with documented null semantics, and use short references for repeated candidate, evidence, citation, and source IDs. Store exact original IDs in a pack-local lookup table and translate map references back before the existing answer parser and citation resolver. Keep concurrency at 2.

**Trade-off:** Lowest provider-capacity risk and directly reduces repeated serialization. With 20 work items, however, concurrency 2 may still require too many waves to finish under 20 seconds.

### B. Lossless compaction plus capacity-checked parallelism — selected

Apply the same compact representation, then compare concurrency 2 and 4 on the same deployment, as allowed by the local setup guide. Retain the higher setting only if live runs demonstrate improved latency without HTTP 429 responses, provider timeouts, or evidence loss. Leave the configured default unchanged until that evidence exists.

**Trade-off:** Best chance of meeting the latency target while preserving all evidence. Parallel load can trigger throttling, so the concurrency increase is an experiment, not an assumed production-safe default.

**User decision:** The user selected Approach B. No code change is approved until this design is reviewed.

## Proposed Design

### 1. Build a lossless compact pack representation

Add a typed, versioned representation for model-facing map packs. The encoder must preserve the information carried by the current map serializer:

- exact source values and JSON types, normalized values, units, currency, precision, dimensions, and derivation details;
- claim statements, relationship meaning, entity references, confidence, rationale, and material uncertainty;
- source application, entity and record identity, revision, lifecycle, freshness, completeness, timestamps, and provenance;
- all candidate, evidence, citation, and source references;
- complete passage text and its segment order.

Move invariant envelope fields and repeated metadata to pack-level catalogs. Use compact field names or positional columns only with an explicit schema legend. Omit an optional field only when it is null; keep null distinct from an empty string, empty list, zero, or false. Preserve every non-null value exactly.

Exact duplicate records may share a content row only when every serialized non-identity field is equal, including exact JSON value types, lifecycle/freshness, uncertainty, and complete provenance. The only fields excluded from that equality comparison are candidate, evidence, citation, and source-reference IDs, which are represented as aliases on the shared row. Preserve array order during this comparison; if any non-identity field differs or is ambiguous, keep the records separate. The compact row must retain aliases for every original candidate and its evidence/citation/source identifiers. Conflicting records remain separate rows. Compact identifiers are scoped to one map request, deterministic for replay, and reversible through a mapping to the original ledger identifiers.

Passage text is never shortened or summarized by the encoder. Repeated passage text may be represented once only when the text and all relevant provenance match; all original passage IDs and citation references remain represented.

### 2. Preserve the existing answer and evidence boundary

The full approved `ContextPackage` remains in memory as the authoritative ledger. Map prompts receive only their compact pack. After a map response is parsed, translate any recognized compact reference in structured identifier fields back to the original ID before storing the map result. Leave non-reference text and unrecognized strings unchanged; this translation must not introduce a new answer-rejection path.

The reducer receives every completed map result in stable work-item order. Its existing answer-v2 schema and the existing final citation resolver remain unchanged. The resolver continues to use the original ledger, not the compact alias table as a new authority.

### 3. Measure compaction before execution

Use the existing model tokenizer to record, for each work item and the whole run:

- estimated tokens before and after compact encoding;
- candidate aliases and unique content rows;
- counts of facts, claims, participation records, passages, sources, provenance entries, and reference aliases;
- per-application work-item count and total estimated tokens.

Telemetry contains counts and sizes only, not prompt text, evidence values, raw IDs, or credentials. The measured token reduction is informational; it does not decide whether a candidate is sent.

### 4. Test supported concurrency without changing provider behavior

Use the existing `AiRuntime:MaxConcurrentAnswerStages` setting and compare 2 with 4 on the same model deployment. The local setup guide documents both comparison values. Keep request timeout, SDK retries, model, deployment, and retrieval settings fixed.

For each run, capture per-call latency and provider-reported token usage, plus HTTP status and `Retry-After` when the provider exposes them. Do not infer rate limiting from a timeout. Do not change the default concurrency unless both broad replay questions meet the target and the run has no provider throttling, provider timeouts, or evidence-coverage loss.

## Acceptance

- A structural round-trip test proves all candidate references, typed exact values, conflicts, source/provenance associations, and full passage text survive encoding and reference decoding.
- Exact duplicate sharing occurs only for identical answer-relevant content and provenance; conflicting records remain distinct.
- Every approved ledger candidate maps to at least one model-visible compact row, and every original evidence/citation/source ID remains recoverable.
- Replay coverage is measured without runtime gates: report structural map-input coverage, participating applications, required exact-value presence, and citation-resolution counts. Review each final answer against a fixed, documented checklist for factual support and material caveats; record misses as evaluation results, never as a reason to block or discard the answer.
- Existing narrow behavior, v2 prompt files, retrieval, approval, and citation resolution remain unchanged.
- No new runtime answer-dropping gate, cap, filter, timeout, or partial-answer behavior is introduced.
- At concurrency 2 and 4, the four fixed replay questions are run in fresh conversations against Steering revision 1 with unchanged model/deployment and timeout. Capture UI and server latency, map/reduce work, estimated/provider tokens, per-call durations, concurrency, failures, application/value coverage, and citation resolution.
- Both broad questions finish in under 20 seconds with a grounded answer and resolved citations. Any failure, timeout, 429, cancellation, missing map-input candidate, or unresolved citation is recorded as a miss. A final-answer coverage or quality miss is reported for evaluation; it does not block or discard the runtime answer. If the measured workload still cannot meet the target, report the exact remaining bottleneck without relaxing evidence coverage.

## Expected Code Areas

- `Lattice.AI.Runtime/Prompts/PromptAssembler.cs` or a focused neighboring serializer: compact, versioned map encoding and compact-reference decoding.
- `Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`: expose only the metadata needed to construct a reversible compact pack; retain current lossless partitioning.
- `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`: preserve the current map/reduce ordering while recording compact-size metrics and per-run concurrency.
- `Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`, `Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs`, and `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`: round-trip fidelity, alias translation, exact-duplicate/conflict handling, and concurrency behavior.
- `docs/superpowers/specs/2026-12-01-broad-copilot-answer-latency-design.md`: record candidate replay results and final matched measurements.

This design is a draft. Implementation requires explicit user approval.
