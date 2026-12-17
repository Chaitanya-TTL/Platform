# Budgeted Broad Copilot Answer Design

## Intent

Make broad investigation questions useful and bounded in the real Copilot
runtime. A timeout in one application's map request must not discard evidence
already summarized from other applications, and a final synthesis timeout
must still return a deterministic, structured partial answer.

## Goals

- Answer
  “Summarize everything captured in this investigation and explain the
  cross-application engineering impacts and impact chains.”
  through the existing `UnifiedRuntime` route.
- Build a deterministic manifest from present, authorized evidence and reuse
  only existing relationship envelopes and accepted traversal edges.
- Make at most one bounded summary model call per included application and at
  most one bounded final synthesis call.
- Keep each broad-answer prompt within a configurable 20,000 estimated-input-
  token ceiling by default. This is a per-prompt ceiling, not a shared
  run-wide allowance; report the effective ceiling, per-call estimates, and
  total estimated input tokens.
- Preserve successful application summaries and supported chains when another
  application's summary fails. Mark the failed application unavailable; never
  infer that it has no impacts.
- If final synthesis fails, return a deterministic structured partial answer
  from the manifest, successful summaries, supported chains, and unresolved
  gaps.
- Keep application-summary coverage distinct from relationship-chain coverage.
- Target approximately 20 seconds for cached or pre-contextualized
  investigations without raising the provider timeout. This is a latency
  target, not a new hard request deadline; retain the configured concurrency
  limit and report observed stage and total latency.
- Report sanitized route, intent, prompt bundle, retrieval/cache metrics,
  candidate counts, per-call tokens and latency, stage durations, disposition,
  completeness, supported chains, and unresolved gaps.

## Non-goals and anti-goals

- Do not add a relationship pair, resolver, traversal edge, or causal
  interpretation.
- Do not change the existing Windchill–SAP relationship envelope; it is
  read-only evidence for this work.
- Do not infer `MAT7893` from a citation label or shared investigation
  membership; verify it against the selected structured relationship target.
- Do not treat SAP movement association as proof that a Windchill Change
  Notice caused the movement.
- Do not promote unsupported cross-application transitions to verified chains.
- Do not increase the configured provider timeout as the primary remedy.
- Do not repeat unchanged source metadata or provenance in every prompt, or
  emit raw evidence passages in sanitized trace logs.
- Do not return an empty success-shaped answer if no usable partial result
  exists.

## Approaches

1. **One bounded model summary per application, then one final synthesis
   (selected).** Create a stable evidence manifest, prepare compact
   application-specific inputs, summarize each included application once, and
   synthesize once from those summaries plus locally derived chains and gaps.
   This preserves semantic summaries while respecting the call budget; a
   deterministic partial response remains available if either model stage
   fails.
2. **Deterministic local application summaries, then one final synthesis.**
   This minimizes provider calls and latency, but loses the requested
   model-authored application summaries and reduces narrative coverage.
3. **Smaller partitioned map calls.** This is rejected: the observed run
   already expanded four application packs into ten map calls, and reducing
   partition size would increase calls further rather than meet the
   one-summary-call-per-application requirement.

The selected public partial-answer behavior keeps the existing `Answer`
disposition and HTTP 200 response when useful content exists, while exposing
partial completeness and explicit issues. This avoids adding a new public
disposition. If there is no usable structured content, the runtime must retain
an explicit non-success outcome.

## Evidence and answer structure

The manifest is deterministic: applications, candidates, and evidence
references use stable ordering; only evidence authorized into the compiled
context may enter a summary. Each application summary is built from compact
structured evidence and references, not repeated raw passages or duplicated
provenance. A stable selection/truncation rule must keep its complete prompt
within the configured budget and record omitted counts. Include an application
for model summarization only when its approved context contains at least one
authorized candidate. If retrieval explicitly reports a requested source as
partial, failed, or unavailable, represent that status without making a model
call. A completed retrieval with no candidates is recorded as “no evidence
returned,” not as “no impacts”; authorization-filtered candidates never enter
the manifest.

Relationship chains are derived locally from the existing relationship
envelope and accepted traversal edges, not generated from co-occurring records.
Every emitted edge carries its basis/status and evidence references. Unsupported
transitions are represented as unresolved gaps. The current supported partial
chain remains Windchill Part → SAP Material → SAP plant-level stock; this does
not establish a causal link from a Windchill Change Notice to SAP movements.
Configit and Codebeamer may be summarized independently without implying a
verified relationship to either Windchill or SAP. Codebeamer coverage remains
partial when `CODEBEAMER_BASE_URL` is unavailable.

The response represents application-summary coverage separately from
relationship-chain coverage. An unavailable application summary is explicitly
marked unavailable and contributes to partial completeness, not a claim that
the application has no impacts. Final synthesis receives only compact
summaries, supported chains, and unresolved gaps. If it times out, the
deterministic response retains those structured sections and adds a
final-synthesis-unavailable issue.

Expose this structure additively through the existing runtime response:

- `completeness`: `complete` or `partial`; retain `Answer` disposition and
  HTTP 200 when at least one evidence-backed summary, fact, application
  context, or relationship edge can be returned.
- `applicationSummaries`: one status per manifest application, with available
  summary text and evidence/source references when present; distinguish
  summarized, unavailable, and no-evidence-returned states.
- `impactChains`: supported chains whose edges each include relationship
  basis/status and evidence/source references.
- `unresolvedRelationshipGaps`: explicit unresolved transitions with status
  and reason, without inventing target IDs, relationship types, or negative
  existence claims.

If no evidence-backed summary, fact, application context, or relationship edge
can be returned, keep an explicit non-success outcome rather than returning an
empty `Answer`.

## Failure handling

- A failed or timed-out application summary does not cancel successful
  summaries. Continue with the available summaries and the evidence-derived
  chains/gaps.
- If any usable content remains, return it with `Answer` disposition,
  `completeness: partial`, and an issue identifying each unavailable section.
- If final enrichment fails, return the deterministic structured response
  with partial completeness and an explicit synthesis issue.
- “Usable content” means at least one evidence-backed summary, fact,
  application context, or supported relationship edge. A manifest entry or
  unresolved gap by itself is not a successful answer. If no usable content
  remains, return an explicit failure/abstention rather than an empty answer.
- Never infer absence of impacts from a timeout, unavailable source, omitted
  candidate, or unresolved relationship.

## Observability and replay

Keep telemetry summary-only. The trace must allow the runtime replay report to
identify the selected route and intent, prompt bundle, retrieval operations,
cache hits/misses, candidate counts before and after filtering, every model
call's phase/application/input-token estimate/provider usage/latency, total
estimated input tokens, stage durations, timeout configuration and stage,
partial outputs, and prompt repetition. Provider retries must be reported only
when observable; otherwise the trace/report must label them unknown rather
than claiming there were none.

Replay the exact broad question through the real Copilot runtime. Also replay
these route-isolation controls:

1. `What SAP Material is connected to Windchill Part |  OR:wt.part.WTPart:1717121?`
2. `For Windchill Part OR:wt.part.WTPart:1717121, what SAP Material is
   connected to it, and for each plant what is the exact blocked stock value
   and unit?`

Report route, covered applications, summary and chain coverage, map/final call
counts, per-call and total input tokens, cache hits/misses, stage and total
latency, HTTP status, disposition, completeness, supported-chain counts by
evidence status, and unresolved gaps. The broad runtime is complete only when
it returns a full or explicit partial answer without losing all useful results
to one timeout.

## Constraints

- Preserve unrelated worktree changes.
- Keep the existing Windchill–SAP envelope and its selection rules unchanged.
- Keep the provider timeout unchanged as the primary remediation.
- Retain sanitized tracing; do not log raw prompts, passages, or provenance.
- Validate the structured selected target for `MAT7893`, not the visible
  citation label.

## Builder decisions

- Choose a deterministic evidence-prioritization rule that fits the prompt
  budget without silently presenting omitted evidence as exhaustive.
- Preserve the existing request and authorization boundaries, prompt schemas,
  citation validation, and source identity semantics.
- Keep concurrency within the configured answer-stage limit; the summary-call
  cap is per included application, not an instruction to exceed concurrency.
- Treat the 20,000-token ceiling as applying independently to each application
  summary prompt and the final synthesis prompt; total input tokens are a
  reported aggregate, not a run-wide hard cap.
- Do not call the model for an application with no authorized evidence in the
  compiled context. Represent retrieval-reported partial/unavailable sources
  separately from a completed retrieval that returned no candidates.
- A partial `Answer` requires at least one evidence-backed summary, fact,
  application context, or supported relationship edge. Otherwise use an
  explicit non-success disposition.
- Keep the approximately 20-second latency as a target, retain configured
  concurrency, and do not add a new hard request deadline.
