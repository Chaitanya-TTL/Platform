# Windchill–Configit Field-Wired Retrieval Design

**Status:** Approved by the user. No Windchill–Configit product code has been changed.

## Intent

Add answer-time Windchill–Configit factual retrieval by following the existing
Windchill–Codebeamer pipeline pattern. A selected Windchill Part scopes which
investigation snapshot is being discussed; the approved mapping determines
which Configit fields can be retrieved. The result is a field-wired candidate
scope, not proof that any individual Configit entity is linked to that Part.

The pipeline must report available mapped Configit values instead of
withholding them when an entity-level relationship or URI is absent. The
visible answer must state the requested values, not rely on the structured
facts payload alone.

## Approved scope and relationship semantics

The user explicitly selected the supplied mappings and the WC–CB design as the
implementation reference, and explicitly rejected universal relationship
rules and URI checks for this pipeline.

The Windchill source fields are:

| Canonical Windchill field | Source field names |
| --- | --- |
| `windchill.part.identity` | `requirements.part.id` |
| `windchill.part.native-id` | `requirements.part.id`, `versions.partId` |
| `windchill.part.number` | `requirements.part.number`, `versions.number`, `windchill.sourceMetadata.partNumber`, `partNumber`, `number` |

Preserve the first two as distinct canonical field IDs even though one source
field name is shared.

Select Windchill Part endpoints only from Windchill data: accept planned
linked entity IDs, or exact selector matches against the Windchill entity ID,
native ID, or projected value/native ID for the mapped Windchill identity,
native-ID, and number fields. Retain all exact Windchill matches rather than
choosing one by ranking. Never compare the selector to any Configit value.

Each of these three source fields maps to every one of the following 44
Configit factual fields, producing 132 source-to-field associations:

- Work item: `configit.work-item.identity`, `configit.work-item.native-id`,
  `configit.work-item.name`, `configit.work-item.status`,
  `configit.work-item.arithmetic-rules`, `configit.work-item.brand-code`.
- Product model: `configit.product-model.identity`,
  `configit.product-model.code`, `configit.product-model.description`.
- Product context: `configit.product-context.identity`,
  `configit.product-context.code`.
- Family: `configit.family.identity`, `configit.family.code`,
  `configit.family.description`, `configit.family.type`,
  `configit.family.parent-id`, `configit.family.work-item-id`.
- Feature: `configit.feature.identity`, `configit.feature.code`,
  `configit.feature.description`, `configit.feature.owner-family-id`,
  `configit.feature.work-item-id`.
- Rule: `configit.rule.identity`, `configit.rule.code`,
  `configit.rule.description`, `configit.rule.expression`,
  `configit.rule.enabled`, `configit.rule.locked`,
  `configit.rule.effectivity.start-event-code`,
  `configit.rule.effectivity.end-event-code`.
- Product detail: `configit.product-detail.attribute-key`,
  `configit.product-detail.value`,
  `configit.product-detail.preferred-product-id`,
  `configit.product-detail.source-role`.
- Localization language: `configit.localization.language.identity`,
  `configit.localization.language.code`, `configit.localization.language.name`,
  `configit.localization.language.description`.
- Localization translation: `configit.localization.translation.identity`,
  `configit.localization.declaration-code`,
  `configit.localization.translation.language-code`,
  `configit.localization.text`, `configit.localization.translation-kind`.
- Configuration rule: `configit.configuration-rule.work-item-id`.

The field registry remains the canonical definition of source field names,
aliases, kinds, values, and citation requirements. The pair catalog records
the approved cross-application field wiring; it does not duplicate or replace
the registry.

## Goals

- Detect explicit Windchill/Configit questions and supported attribute-led
  questions that omit application names.
- Select the requested mapped Configit facts for all eligible Configit
  candidates in the accepted investigation snapshot when a Windchill Part is
  selected.
- Preserve every distinct source value, candidate, conflict, provenance,
  evidence, and citation; report field coverage when values are absent.
- Keep candidate scope separate from a verified individual relationship.
- Carry the requested values through context compilation and into visible
  answer prose, with source-grounded identifiers and citations.
- Add pair-specific diagnostics so a failed answer can be localized to
  planning, retrieval/projection, binding, context, synthesis, or citation.
- Keep broad retrieval query-scoped: the mapping makes 44 fields available,
  but each question retrieves only its requested target fields and necessary
  candidate identifiers.

## Non-goals

- Calling the universal relationship engine or requiring its relationship
  evidence.
- URI checks, native-ID equality joins, component-reference joins, fuzzy
  matching, or product-context matching as a prerequisite to return facts.
- Claiming that every candidate Configit object is assigned to the selected
  Windchill Part.
- Opening new live Windchill or Configit connections during answer
  generation, changing source extraction, or adding another fact adapter.
- Retrieving and sending all 44 Configit fields to the model for every
  question.

## Approaches considered

1. **WC–CB-style pair-specific field-wired retrieval (selected).** Add a
   versioned WC–Configit catalog, pair scope resolver, planner cues, evidence
   response metadata, and Configit-specific context/answer handling. Reuse
   the existing Configit factual field registry, adapter, accepted-snapshot
   projection, binding, answer-pack, and telemetry infrastructure. This
   matches the confirmed mapping semantics and avoids a relationship proof
   becoming a fact-retrieval gate.
2. **Universal relationship-engine integration (rejected).** It models
   individual endpoint relationships and has URI/reference or identity
   mechanisms, contrary to the approved field-wiring scope and the explicit
   no-URI instruction. It would risk suppressing the mapped facts.
3. **Unconditional Configit snapshot projection into every answer (rejected).**
   Although projection already exists, adding all Configit fields and
   entities to every answer would increase irrelevant context and latency.
   The pair should expand only the planned, mapped Configit fields.

## Proposed request and retrieval behavior

1. `FactFieldNeedResolver` recognizes the requested Configit field aliases and
   Windchill Part selector. Explicit system names and supported attribute-led
   phrasings select the pair; unrelated cross-application questions do not.
   The plan includes the selected Part identity and the minimum Configit
   identity/display fields needed to identify returned candidates, alongside
   the actual requested fields.
2. A versioned pair catalog contains the three Windchill field IDs and all 44
   Configit target IDs. Its TypeScript and .NET validators enforce catalog
   shape/count/ownership, not URI or value equality.
3. The frontend resolver selects Windchill Part endpoints from planned
   linked IDs or exact Windchill entity/native/fact identifiers and values
   for the mapped identity, native-ID, and number fields. It retains all
   exact Windchill matches. It then includes every eligible,
   source-authoritative Configit fact entity in the accepted snapshot for
   this field-wired scope. Configit IDs/values are never compared with the
   Windchill selector. It returns `assumed` when a selected Part and
   eligible Configit candidates exist, `unresolved` when either side is
   absent, and `not-applicable` when the pair was not selected. Its matches
   and relationship-mapping evidence remain empty.
4. `FactualEvidenceService` expands only requested Configit field IDs over
   the eligible candidate entities. It returns exact facts, per-field
   coverage/omissions, candidate IDs, resolver/catalog versions, and the
   existing investigation/snapshot/authorization/request/trace bindings.
   Missing URI or individual relationship evidence has no role in this
   decision.
5. The .NET context builder verifies the response bindings and that included
   Configit facts are among the resolver candidates, requested, source
   authoritative, and citation-eligible under the existing evidence
   contract. It must not require a relationship edge, URI, or equal IDs.
   Missing fields are represented as partial coverage; they do not erase
   other supplied facts.
6. The answer pack includes the Configit facts, source evidence, and related
   passages needed for the request. Pair-specific synthesis describes these
   as mapped investigation candidates, not proven Part-to-Configit
   assignments. Deterministic finalization carries all requested exact
   values and candidate identities into the visible summary, preserving
   conflicting values and provenance rather than ranking, merging, or
   dropping them.
7. Structured trace summaries record pair selection, planned field IDs,
   eligible candidate counts by entity kind, facts by field, coverage
   omissions, context inclusion/omission, synthesis/citation counts, and
   stage duration. Default telemetry remains summary-only and redacted.

## Trust boundaries and anti-guardrails

Retain checks required for correct source use: authorization, accepted
snapshot and revision binding, request/trace binding, source application and
entity provenance, source authority, requested-field scope, and evidence or
citation validity required by the existing contract. These checks protect the
answer's source and scope; they are not relationship checks.

Do not add a URI requirement, ID equality rule, universal-edge requirement,
single-candidate assumption, confidence threshold, candidate cap, ranking, or
all-or-nothing completeness rule. A failure in one field or candidate must
not discard other independently supported facts. Report unavailable
candidate facts as explicit field-level omissions/coverage gaps, not as proof
that no Configit data or relationship exists.

## Likely implementation surfaces

All paths are relative to `OrchestrationPlatform/`.

- Shared field definitions and Configit projection: `frontend/features/lattice-next/contracts/factual-field-registry.v1.json`,
  `frontend/features/lattice-next/copilot/factual-retrieval/configit-field-registry.v1.ts`,
  `configit-fact-adapter.ts`, and
  `structured-fact-projection.ts`.
- Pair catalog and scope selection: new WC–Configit catalog JSON/TypeScript
  loader, resolver, and tests beside
  `windchill-codebeamer-relationship-catalog.*` and
  `windchill-codebeamer-relationship-resolver.*`.
- Question planning: `Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
  and relevant `QuestionPlanningTests`.
- Snapshot fact selection and response: `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
  and its focused tests.
- Runtime binding/context: corresponding WC–Configit evidence/context
  contracts, a context builder modeled on
  `Lattice.AI.Runtime/ContextCompilation/WindchillCodebeamerRelationshipContextBuilder.cs`,
  `ContextCompiler`, and focused builder/compiler tests.
- Answer carry-forward: `Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
  and `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`, with focused
  pack, summary, conflict, provenance, and citation regressions.
- Existing trace stages and metrics: extend the current retrieval/context/
  synthesis summaries with WC–Configit counts and state; do not log source
  values or prompt text by default.

The existing worktree has unrelated/uncommitted changes in these areas.
Implementation must inspect and preserve them; do not revert or commit them.

## Validation and acceptance

- Verify the catalog contains exactly 3 source IDs, 44 target IDs, and 132
  associations, all target IDs present in the shared registry and owned by
  Configit.
- Resolver tests prove that every eligible Configit candidate is included
  under the selected Part scope without URI or cross-application ID equality;
  no selected Part, no eligible Configit candidates, and unrelated questions
  have explicit non-success states without erasing independently selected
  source facts.
- Planner tests cover explicit Windchill/Configit phrasing, attribute-led
  phrasings without system names, requested-field identity expansion,
  ambiguous aliases, negated relationship questions, and unrelated
  cross-application questions.
- Projection/retrieval tests cover exact value preservation, multiple
  candidates, conflicting values, all requested field families, snapshot
  bindings, field-level omissions, and query-scoped retrieval (unrequested
  fields are not added).
- Runtime tests cover binding, candidate inclusion, coverage, answer-pack
  round-trip, exact summary carry-forward, source/citation resolution, and
  the rule that missing relationship evidence cannot suppress mapped facts.
- Run a representative live Copilot replay set, capturing the prompt,
  investigation/snapshot, request ID, stage times, counts at planning,
  retrieval, context, answer pack, and final answer, plus answer/citation
  quality. Do not claim a latency result from unit tests or retrieval-only
  timings. For the existing broad-answer objective, measure the full
  submit-to-render path against the 20-second target; do not use a timeout as
  a substitute for reducing unnecessary work.

## Decisions left to the implementer

- Exact file/type names for the new pair catalog, resolution contract,
  context block, and trace fields, following the existing WC–CB naming and
  formatting patterns.
- The smallest set of candidate identity/display fields needed for all
  mapped Configit entity kinds, provided the additions remain query-scoped
  and do not change the approved candidate semantics.
- The focused question corpus and the non-production investigation used for
  live replay, subject to available test data and service access.
