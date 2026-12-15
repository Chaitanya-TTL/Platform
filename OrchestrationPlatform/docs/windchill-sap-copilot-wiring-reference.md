# Windchill-SAP Copilot Wiring Reference

## Purpose

This document records how the Windchill-to-SAP relationship was wired into
Lattice/Copilot, what was learned, which results are measured, and how to use
the work as a reference when a relationship handoff for another application
pair arrives.

This is a **pair-specific implementation reference**, not a proposal to put all
application relationships into one universal resolver. The factual field
registry is shared vocabulary and field metadata; each pair still needs its
own relationship contract and matching/retrieval behavior.

The accompanying handoff explains the division of work between relationship
formulation and Lattice integration. The replay history remains in
[`windchill-sap-copilot-test-log.md`](./windchill-sap-copilot-test-log.md).

## Executive status

The WC-SAP work is a useful reference for the end-to-end wiring pattern:

1. Identify the applications and requested facts in the question.
2. Resolve a source entity to related target entities using pair-specific
   relationship evidence.
3. Retrieve only the requested target facts.
4. Carry relationship and source evidence into the answer context.
5. Validate the resulting answer against the available evidence.

It is **not yet a fully certified template**. The latest Part-revision stock
case has a focused regression that passed, but the corresponding live Copilot
replay and remaining targeted validation were still pending at the latest
checkpoint. Treat the results below as measured examples, not as a general
latency guarantee.

## What problem the work addressed

Broad cross-application questions could cause the system to assemble too much
map/context and ask the model to reason over a large payload. A prior broad
replay exceeded two minutes and included timed-out model calls. This was not
addressed by adding a shorter timeout: the intended direction was to reduce
irrelevant context and make retrieval follow the user's requested facts and
the relationship evidence needed to reach them.

The performance objective was end-to-end responses within 20 seconds, achieved
through context and pipeline improvements rather than by truncating the work
with a timeout. Meeting that objective must be measured on complete requests;
the sample results in this document do not prove a universal <20-second bound.

## Relationship semantics approved for WC-SAP

The following are user-approved WC-SAP semantics and should not be silently
replaced with stricter assumptions:

- Windchill Part and SAP Material represent identity-equivalent views of an
  enterprise product. Their native identifiers may differ.
- `preferredProductId` is an eligible shared identity key.
- Exact identity keys should be used where available; fuzzy matching is also
  allowed when needed.
- Do not impose an arbitrary score threshold, candidate ranking, candidate cap,
  or value/provenance merge that discards relevant candidates or evidence.
- Preserve competing candidates and their provenance for downstream handling.
- Change-to-movement causality may be inferred when supported by relationship
  evidence, but the answer must present it as an inference rather than an
  explicit SAP assertion.

These are WC-SAP decisions. A future pair's relationship handoff must define
its own identity semantics, cardinality, fuzzy-match policy, ambiguity behavior,
and inference rules.

## End-to-end wiring

### 1. Field registry and question planning

The factual field registry supplies canonical field metadata, application
ownership, entity kinds, labels, and aliases used to identify requested facts.
For example, SAP field labels include terms such as "Quantity Change",
"Document type", "Fiscal year", "Ledger", and "Related material movement".

The .NET question-planning path uses registry-backed field needs to determine
which application facts the question requires. Relationship questions also
need identity fields even when the user asks for an outcome such as stock and
does not name the identity attribute. The current planner contains WC-SAP
specific relationship handling for this.

**Important:** registering fields is necessary, but it does not by itself
define a relationship or implement its resolver. Pair-specific intent
recognition and identity-field selection still need to be wired.

### 2. Source entity and relationship resolution

The frontend factual-retrieval path resolves the selected Windchill entity
against the accepted investigation snapshot. It uses the WC-SAP relationship
rules to identify SAP Material candidates and retains relationship evidence.
The resolver also handles source endpoint eligibility so that a source record
is interpreted according to its authoritative record shape.

The current example includes a source identifier represented as
`kind=change-task`, `recordKind=part-revision`, with cited part number
`0000003874`, resolving to SAP Material `MAT7893`. This demonstrates why
relationship resolution must inspect the accepted record shape and evidence,
not assume that a native identifier alone is enough.

### 3. Query-scoped target fact retrieval

After resolving target IDs, retrieval is scoped to the target facts requested
by the question, rather than collecting all SAP facts or replaying an
unbounded application map. Some metrics, such as stock, may be represented by
separate entities and must be retrieved through the resolved relationship.

The relationship evidence and retrieved fact evidence remain available to the
answer context. This is the key seam between pair-specific relationship logic
and shared Copilot answer generation.

### 4. Context construction and answer integration

The .NET runtime receives the relationship mapping and evidence, builds the
cross-application context, and integrates it with the answer flow. The answer
must preserve exact source values in factual output and use the accepted
evidence for explanations and citations.

The current context DTOs and builder are specifically named and typed for
Windchill-SAP. That is a reasonable pair-specific design for this stage; a new
pair should follow the same flow with its own relationship contract and
appropriate context mapping. Do not copy WC-SAP matching rules into a different
pair merely because the wiring stages are similar.

## Key implementation locations

Paths are relative to the repository root.

| Concern | Current WC-SAP implementation |
| --- | --- |
| Shared field vocabulary and fact definitions | `OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-field-registry.v1.json` |
| Question and required-field planning | `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs` |
| Pair-specific entity and relationship resolution | `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.ts` |
| Evidence retrieval and relationship evidence construction | `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts` |
| Validated relationship context mapping | `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs` |
| Answer integration and validation | `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs` |
| Focused relationship/fact regression coverage | `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts` |
| Live question and latency history | `OrchestrationPlatform/docs/windchill-sap-copilot-test-log.md` |

## Recorded quality and latency evidence

The test log contains live examples with these reported response times:

| Example | Reported time |
| --- | ---: |
| Blocked stock question | 5.3 seconds |
| Part identity question | 7.3 seconds |
| All available plants question | 8.4 seconds |

These are individual examples, not percentiles, a load test, or a guarantee for
all question shapes. Keep future measurements tied to the exact question,
investigation snapshot, environment, and replay outcome in the test log.

### Latest Part-revision stock case

The focused regression covers the Part-revision-to-SAP Material path and
unrestricted stock of `10 EA` at plant `1001`. The regression passed after the
source record shape was handled. At the latest checkpoint:

- Live Copilot replay for the exact stock question: **pending**.
- Remaining targeted validation and lint: **pending**.
- End-to-end latency for this exact live question: **not yet measured**.

Do not record this case as a successful live Copilot answer until that replay
has actually been submitted and its response and duration captured.

## How to use WC-SAP for another application pair

When a new relationship handoff arrives, reuse the **integration sequence**,
not the WC-SAP domain assumptions:

1. **Read and reconcile the relationship handoff.** Identify source and target
   applications, canonical entity kinds, identity attributes, evidence
   sources, relationship cardinality, and the intended behavior for exact,
   fuzzy, ambiguous, missing, and multiple matches.
2. **Register the relevant fields.** Add or confirm the pair's identity and
   requested-fact fields, application ownership, canonical entity kinds,
   labels, and aliases in the factual field registry.
3. **Wire question planning.** Ensure questions identify the pair and request
   the identity fields needed for resolution, even when those fields are not
   named explicitly in the question.
4. **Implement the pair-specific resolver.** Use the handoff's matching and
   evidence rules; preserve candidate provenance and avoid importing WC-SAP
   matching policy unless the new relationship contract explicitly adopts it.
5. **Scope target retrieval.** Retrieve only the facts requested by the
   question for the resolved target entity or entities.
6. **Carry evidence into answer context.** Make the relationship mapping,
   source evidence, target fact evidence, and citations available to synthesis
   and answer validation.
7. **Add focused tests at the boundaries.** Cover field planning, valid and
   invalid source shapes, linked and unlinked entities, ambiguous or
   multiple-target outcomes, requested fact retrieval, evidence preservation,
   and final answer shape as applicable to the pair's contract.
8. **Run real replays and record them.** Include successful and failing
   questions, quality observations, full response time, and the environment in
   the pair's test log. Measure the complete path; do not use a timeout as a
   substitute for reducing unnecessary work.

## Readiness checklist for calling a pair a reference template

Before describing a pair pipeline as ready for others to replicate, confirm:

- The relationship contract and registry fields agree on entity and field
  identity.
- The planner selects relationship identity fields for natural-language
  questions.
- The resolver returns the contract's intended candidate/cardinality outcome
  without losing required evidence.
- Retrieval is scoped to the requested facts and resolved target entities.
- Context construction and answer validation retain the relationship and fact
  provenance.
- Focused automated tests cover the pair's key positive and negative cases.
- Representative live Copilot questions have been replayed and logged.
- Latency is measured end-to-end for those replays, with any target gaps stated
  explicitly.
- Known limitations and unverified cases are visible in the reference
  documentation.

## Current conclusion

WC-SAP is a strong **reference for how to take a pair-specific relationship
from registry and planning through resolution, narrow retrieval, evidence
context, and Copilot answer validation**. It is not yet a turnkey template:
new pairs require pair-specific planner/resolver/context wiring, and registry
entries alone will not make them work.

The prudent next step is to finish the pending WC-SAP validation, update the
test log with the measured result, and then use this document as the starting
checklist for the next pair. Keep the existing handoff focused on relationship
formulation and ownership boundaries; this document is the separate Lattice
wiring reference.
