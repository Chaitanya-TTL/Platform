# Existing Route Exact-Fact Execution

## Intent

Unblock local validation of narrow structured-fact questions and make their retrieval work proportional to the requested answer. The current SAP questions took about 99 seconds and ended with `no-impact-evidence`. The Development runtime defaults PLM Brain to `localhost:3000`, but the running frontend’s existing internal evidence routes are on `localhost:3001`. A direct read-only request to its fact-evidence route returned the three requested SAP facts, citations, snapshot revision `1`, and ontology version `1.2.0`.

Reuse that existing route rather than create a second .NET snapshot projection. Align the Development runtime with the active Next.js service, and let an exact-fact-only request obtain its current version binding from the fact route so it can skip unrelated graph and source-passage retrieval. The returned SAP values are stale fallback-snapshot data, not proof of fresh live SAP state.

## Current behavior

- The field registry resolves the SAP fields, but `ImpactAnswerService` retrieves base evidence before fact evidence. With no resolved subject, this is investigation-wide.
- For an `InvestigationQuestion`, `ScopePlanner` requests fact evidence and also creates a source-evidence plan, even when the workload is only an exact structured fact.
- `PlmBrainClient` defaults to `http://localhost:3000` in Development. The frontend routes are available from the Next.js server; in the current setup that server is on port `3001`.
- The existing `/api/internal/v1/investigations/{investigationId}/fact-evidence` route reads the accepted snapshot and returns typed facts, citations, source version, and ontology version. It currently requires the caller to send both versions, which the runtime obtains from its base graph retrieval.
- The accepted snapshot has revision metadata and its knowledge graph declares ontology version `1.2.0`. Its SAP facts are marked `fallback-snapshot`, `fallbackActive`, and stale.

## Goals

1. Point Development API calls at the active Next.js PLM evidence routes through explicit configuration; do not rely on a port mismatch.
2. For a workload containing only `ExactStructuredFact` with at least one resolved field ID, retrieve the requested facts without returning investigation-wide graph evidence or requesting source passages. If no field IDs resolve, broaden to the existing retrieval paths rather than narrowing the request.
3. Let the existing fact route resolve and return the current snapshot/ontology versions when the exact-fact request has no prior graph binding. Continue to enforce the existing investigation and authorization bindings.
4. Preserve source field names, exact values, units, provenance, authority, freshness, fallback status, evidence IDs, and citation IDs.
5. If exact-fact retrieval fails, is unavailable, or returns no facts, broaden to the existing graph and source-evidence retrieval paths so an otherwise supported answer is not lost.
6. Leave mixed, relationship/impact, source-passage, application-inventory, and exhaustive-summary workloads on their requested retrieval paths.

## Non-goals and anti-goals

- No change to answer-generation policy, compiler acceptance semantics, prompts, or citation rendering.
- No new authentication, answer-blocking classifier, validation gate, evidence cap, ranking cutoff, or result suppression.
- No duplicate .NET snapshot parser/provider and no separate local answer path.
- No use of semantic passages to create canonical facts or graph relationships.
- Do not describe fallback snapshot values as live SAP observations or silently substitute a missing source field.

## Approaches

### A. Reuse the existing protected fact route — selected

Align the Development API’s PLM Brain base address with the running Next.js server. Extend the existing fact route contract so it can resolve current versions from its loaded snapshot when no graph result was requested. Route only exact-fact-only workloads through this path; preserve graph-version comparison for mixed workloads. This reuses the already-tested projection, provenance, citation, and authorization implementation.

### B. Add a .NET file-backed provider — rejected

Create a second snapshot reader and fact projection in the .NET API. This duplicates the existing frontend evidence service and risks diverging field, citation, and version semantics.

## Design

1. **Development endpoint alignment:** Set `AiRuntime:PlmBrain:BaseAddress` to the actual frontend URL for the local setup (currently `http://localhost:3001`) and keep the API and frontend launch configuration consistent. The address remains configurable; do not hardcode a user-specific port into request code.
2. **Workload routing:** Treat a plan as exact-fact-only only when `ExactStructuredFact` is its sole retrieval category and at least one field ID resolved. Such a plan requests its identified fact fields without graph/impact or source-passage retrieval. If another category is present or no field IDs resolve, preserve or broaden the existing retrieval paths. If exact fact retrieval fails or returns no facts, execute the existing graph and source-evidence retrieval paths as a fallback. This is retrieval routing, not an answer eligibility decision.
3. **Fact-route version binding:** Permit the existing fact route to omit caller-supplied `sourceVersion` and `ontologyVersion` only for an unbound exact-fact request. It loads the accepted investigation snapshot, derives both versions from that snapshot’s knowledge graph, and returns them with the facts. If versions are supplied by a mixed workload, retain the current exact-match binding behavior.
4. **Runtime evidence binding:** Make the fact query’s expected versions optional for the exact-fact-only path. Preserve the existing investigation, authorization-decision, request, trace, and response-version bindings; use the fact response’s versions as the empty graph context’s binding. For mixed workloads, continue comparing facts and other evidence against the graph retrieval’s versions. Do not add any new answer-rejection checks.
5. **Compilation and response:** Feed the typed facts through the existing `ContextCompiler`, prompt assembly, model generation, and response citation mapping. Do not bypass these stages or create a separate answer path. Leave all non-exact-fact workload behavior unchanged.

## Constraints

- The current snapshot is an incomplete investigation (`lifecycle: partial`) and contains fallback SAP values. Manual results must be labeled as snapshot-backed and must not be used as evidence of live SAP latency or freshness.
- Preserve the existing protected route authorization behavior. An omitted version binding does not omit investigation/request authorization; the route itself binds returned facts to the current accepted snapshot.
- Preserve the current source meaning and exact field names. Do not synthesize missing facts, provenance, citation IDs, or ontology metadata.
- A fact retrieval failure or empty fact result must not prevent the existing broader evidence path from being tried.
- Keep Production configuration unchanged; only the question-aware exact-fact retrieval behavior and the shared route contract change.

## Validation

- Planner/runtime tests prove exact-fact-only requests with resolved field IDs skip graph and source-passage retrievers when facts are returned; failed, unavailable, or empty fact retrieval broadens to graph/source retrieval; adding another category or resolving no field IDs preserves or broadens retrieval.
- Frontend route tests prove an unbound exact-fact request derives versions from the accepted snapshot, returns facts and citations, and preserves authorization/request/trace binding. Existing supplied-version mismatch behavior remains covered.
- Fact projection tests cover unrestricted stock with unit and plant, material type, and base unit of measure, preserving fallback status, provenance, freshness, evidence IDs, and citations.
- API adapter tests prove the configured Development URL reaches the existing route and fact versions become the context binding only for exact-fact-only workloads.
- Manually ask the two failed questions after implementation. Record request latency, selected workload, retrieval calls, model calls, citation coverage, and the fallback-snapshot label.
