# Question-Aligned Retrieval

## Intent

Reduce unnecessary retrieval and model-context work for narrow Copilot questions while preserving the answer-quality gains from complete evidence and broad fallback behavior.

The current runtime already skips the initial graph retrieval for exact-fact-only questions. However, source-passage and application-inventory questions still retrieve graph evidence and other fallback evidence before the context compiler narrows the context. The selected change is to attempt the evidence requested by a narrow workload first and defer broad retrieval unless that evidence is unavailable or insufficient.

## Goals

- Make retrieval proportional to the planned workload for exact facts, source passages, and application inventories.
- Preserve same-application candidate fields when one natural-language alias maps to multiple fields, so ambiguity does not silently turn a narrow request into cross-application retrieval.
- Avoid broad graph retrieval and unrelated evidence retrieval when the requested narrow evidence is available.
- Preserve existing broad retrieval fallback behavior when narrow evidence is missing, empty, or unavailable.
- Preserve citations, source provenance, all available relevant evidence, and current answer-generation behavior.
- Measure retrieval calls, stages, tokens, latency, failures, and citation/answer quality before and after the change.

## Non-goals and anti-goals

- Do not add top-k selection, evidence/fact/stage/answer caps, ranking cutoffs, or any new answer-dropping gate.
- Do not remove relationships, source records, or evidence from ingestion.
- Do not change authorization behavior, answer schema, prompts, model selection, or citation resolution.
- Do not change broad, exhaustive, relationship/impact, or unsupported/follow-up workload behavior in this step.
- Do not use a pre-ingestion application regex.

## Approaches

### A. Narrow evidence first, broad fallback on demand — selected

For eligible narrow workload plans, retrieve only the category-specific evidence first. If the requested evidence is sufficient for the existing narrow context path, continue without retrieving the graph and unrelated fallback evidence. Otherwise, invoke the existing broader retrieval paths and compile the full available evidence as today.

This reuses the typed workload plan, existing category-specific retrievers, context compiler, and broad fallback behavior. It changes retrieval timing and selection, not evidence eligibility or answer policy.

### B. Keep eager retrieval and only narrow the compiled prompt — not selected

This preserves behavior but does not avoid the graph and fallback retrieval work that occurs before compilation. It therefore misses the main opportunity identified in the current flow.

### C. Add a new query-specific graph endpoint — deferred

A purpose-built graph query API could further narrow relationship workloads, but it is a separate architectural change and is not required to avoid broad graph retrieval for the currently supported narrow evidence categories.

## Design

1. **Eligible narrow plans:** Use the existing workload categories for `ExactStructuredFact`, `SourcePassage`, and `ApplicationInventory`. Plans containing relationship/subject-impact, exhaustive-investigation, or other broad categories remain on the existing broad path.
2. **Same-application alias ambiguity:** When one matched alias resolves to multiple fields and all candidates belong to the same source application, preserve all candidate field IDs in the workload. For the existing `brand code` alias, request both Configit field candidates rather than selecting one arbitrarily or returning no field IDs. Keep the existing behavior for ambiguity spanning multiple applications or for multiple separate field requests without conjunction.
3. **Category-specific first attempt:** Retrieve the evidence required by the narrow plan: typed facts, source passages, application participation, or the combination explicitly requested. Do not fetch unrelated graph evidence or unrelated fallback evidence before this attempt.
4. **Determine whether to broaden:** Use the existing context-compilation semantics to determine whether the requested narrow evidence can produce a ready narrow context. A missing or insufficient narrow result triggers broad retrieval; it must not become a new response rejection condition.
5. **Application-context version binding:** Allow the protected application-context request to omit graph versions for the narrow-first path (including a `null`/`null` pair from .NET JSON serialization). The endpoint resolves and returns versions from its current accepted snapshot, as the exact-fact path does. Preserve authorization and request/trace bindings; when callers provide versions, continue requiring exact matches.
6. **Existing fallback:** When broadening is needed, invoke the existing graph/source/fact/application fallback retrieval paths for that question and compile the complete evidence as before. Reuse any category-specific results already retrieved rather than repeating the same request. Preserve current behavior for retrieval failures and empty results.
7. **Broad workload behavior:** Keep current retrieval for impact, relationship, exhaustive-summary, mixed broad/narrow, and other non-eligible plans.
8. **Observability:** Trace the planned workload, each retrieval actually performed or deferred, evidence counts, whether broad fallback ran and why, context stage count, model calls, estimated/provider token usage, latency, throttling, and answer/citation outcomes. Do not log additional sensitive evidence payloads.

## Constraints

- The existing exact-fact-only path and its graph/source fallback are the behavioral reference.
- The application-context route currently requires graph versions from the caller. Its narrow-first request must resolve versions from the accepted snapshot without weakening authorization or request/trace binding.
- Context compilation currently performs narrow compilation only when requested evidence is present and otherwise compiles the full input. The implementation must preserve that fallback contract.
- Mixed workload categories must not be narrowed in a way that removes evidence needed by another requested category.
- No benchmark result is assumed. The latest workload-alignment code has not yet been measured against a matched live trace.

## Validation

- Tests prove that successful exact-fact, source-passage, and application-inventory narrow paths avoid broad graph retrieval and unrelated fallback retrieval.
- Tests prove that the `brand code` alias retains both same-application Configit candidate fields and creates a Configit-scoped exact-fact workload.
- Tests prove that empty, unavailable, or insufficient narrow evidence invokes the existing broad fallback and can still produce an answer from broader evidence.
- Route tests prove that an unbound application-context request derives its versions from the accepted snapshot, while supplied-version mismatch behavior and authorization/request/trace binding remain intact.
- Tests prove that mixed and broad workload plans retain existing retrieval behavior and evidence coverage.
- Compare fixed representative questions before and after: exact fact, application inventory, source passage, relationship, and broad summary. Report latency, retrieval calls, stage/model-call counts, input tokens, failures, throttling, answer quality, evidence coverage, and citation coverage.
