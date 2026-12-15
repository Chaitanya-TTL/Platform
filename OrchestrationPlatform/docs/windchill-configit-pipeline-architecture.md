# Windchill–Configit Copilot Pipeline

## Purpose and audience

This is the implementation guide for the Windchill (WC)–Configit
question-answering path in Lattice Copilot. It records the current pair
contract, request path, implementation seams, guardrails, measured validation,
and lessons to reuse when building Codebeamer (CB)→Configit.

Use it together with:

- the established integration pattern in the
  [WC–Codebeamer pipeline guide](./windchill-codebeamer-pipeline-architecture.md);
- the approved implementation decisions in
  [the WC–Configit design](./superpowers/specs/2026-12-10-windchill-configit-pipeline-design.md);
- the exact questions and scoring rules in the
  [WC–Configit question set](./windchill-configit-copilot-question-set.md); and
- the run results, request/trace IDs, and historical failures in the
  [WC–Configit replay log](./windchill-configit-copilot-test-log.md).

The replay log is the source of truth for measured results. This guide
describes the architecture and contract; one successful campaign is not a
general service-level guarantee.

## Executive summary

WC–Configit is a **pair-specific field-wiring pipeline**. An authoritative
Windchill Part selects the scope for a question, and the approved catalog
allows requested Configit fields to be read from eligible Configit candidates
in the accepted investigation snapshot. It does **not** prove that an
individual Configit entity is assigned to that Part.

The catalog contains 3 Windchill source fields and 44 Configit target fields
(132 field-wiring associations):

- Windchill: `windchill.part.identity`, `windchill.part.native-id`, and
  `windchill.part.number`.
- Configit: registered work-item, product-model, product-context, family,
  feature, rule, product-detail, localization, and configuration-rule fields.

The exact field associations live in
`frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-catalog.json`;
canonical names, aliases, entity kinds, and fact roles come from the shared
factual field registry. The approved field wiring is described in detail in
the [design](./superpowers/specs/2026-12-10-windchill-configit-pipeline-design.md).

The pipeline reuses the Lattice factual-answer runtime, accepted-snapshot
projection, authorization, context compilation, answer-pack, citation, and
telemetry systems. Pair-specific planning, catalog/resolution, context, and
answer handling preserve the WC–Configit meaning.

## Terminology and relationship semantics

| Term | Meaning in this pipeline |
| --- | --- |
| **Selected Part** | An authoritative Windchill Part selected using planned Windchill entity IDs or exact values from the three mapped Windchill fields. |
| **Configit candidate** | A source-authoritative Configit entity in the accepted snapshot whose canonical kind is covered by the requested mapped fields. |
| **Candidate scope** | The Configit candidates the user asked the pipeline to inspect; candidate facts are not proof of an individual Part assignment. |
| **Field wiring** | An approved association between a Windchill source field and a Configit target field. It authorizes field-scoped retrieval, not a row-level relationship. |
| **`assumed` resolution** | A selected Part scopes all eligible Configit candidates under the approved field-wiring rule. It does not assert an entity-to-entity edge. |
| **Mapping evidence** | Evidence for a particular Windchill-to-Configit entity mapping. The current field-wired path emits no mapping rows; `matches` remains empty. |
| **`unresolved` resolution** | No authoritative Part was selected or no eligible Configit candidates were supplied. Missing URIs alone do not make the scope unresolved. |
| **`not-applicable` resolution** | The planned question did not select the WC–Configit workload. |

Never compare the Windchill selector with Configit IDs or values. Do not infer
a Part-to-Configit assignment from candidate presence, matching numbers,
source passages, field wiring, or application participation.

## End-to-end request path

1. `FactFieldNeedResolver` recognizes explicit Windchill/Configit questions
   and supported attribute-led requests. It plans the selected Part identity,
   requested Configit fields, and only the Configit identity fields needed
   for the requested fields' canonical entity kinds.
2. The frontend evidence service resolves exact selectors only against
   Windchill entity/native IDs and Windchill facts for the three mapped source
   fields. It retains all exact Windchill matches. It does not compare the
   selector to Configit IDs or values.
3. `windchill-configit-relationship-resolver.ts` scopes every
   source-authoritative Configit candidate in the accepted snapshot whose
   canonical kind is represented by the approved catalog. Candidate IDs do
   not need to equal or resemble Windchill IDs. The resolver returns
   `assumed`, `unresolved`, or `not-applicable`, and emits no relationship
   matches.
4. `factual-evidence-service.ts` expands only requested Configit fields plus
   the necessary identity fields for those candidates. It carries the
   existing investigation, snapshot, authorization, request, trace, evidence,
   and citation data. The relationship-mapping collection remains empty.
5. `ImpactAnswerService` binds the returned resolution to the current
   investigation, snapshot, source/ontology versions, authorization decision,
   request, and trace. `WindchillConfigitRelationshipContextBuilder` admits
   only requested, candidate-scoped, source-authoritative, citation-eligible
   Configit facts with matching bindings. Missing fields are recorded as
   partial coverage; they do not erase other valid facts.
6. `ApplicationAnswerPackBuilder` carries the Configit context facts and the
   Windchill facts already in the selected context into the cross-application
   pack. Exact source values and evidence references remain available through
   compact pack serialization.
7. Finalization writes the requested exact values and readable candidate
   identities into answer-v2 summary prose, reports missing requested values,
   preserves conflicting values, and states that field wiring does not prove
   an individual Part-to-Configit assignment. Structured fact assertions keep
   their source citations.

No universal relationship engine, URI check, cross-system ID equality,
reference join, fuzzy matching, ranking, candidate cap, or all-or-nothing
completeness rule is used.

## Copilot wiring

### Frontend entry and runtime selection

Copilot turns use the shared `executeCopilotTurn` path and
`routeEngineeringImpactAnswer`. When the Engineering Impact runtime is enabled
and ready, the frontend runtime client sends the investigation, question,
conversation context, snapshot revision, and correlated request/trace
metadata to the .NET API. The existing legacy/blocked outcomes remain
unchanged; the WC–Configit pipeline is not a separate UI or API route.

### API and runtime composition

The protected `POST /api/engineering/impact-answer` endpoint enters through
`EngineeringImpactController` and calls the registered `IImpactAnswerService`.
The .NET service requests authorized factual evidence from the internal
Plm Brain evidence route. That route projects the accepted investigation
snapshot; answer generation does not open a new live Windchill or Configit
connection.

### Answer contract

The runtime preserves the existing answer-v2 contract: summary, impacts,
facts, application contexts, source evidence, citations, warnings/issues, and
disposition. Structured facts and evidence are the source for the visible
summary; they are not a substitute for answering the user's requested
question.

## Pair-specific planning and scope selection

`frontend/features/lattice-next/contracts/factual-field-registry.v1.json` is
the canonical source for field IDs, source names, aliases, display labels,
entity kinds, and fact roles. The .NET runtime loads the same registry. The
pair catalog adds only the approved cross-application associations; it must
not become a second field registry.

`FactFieldNeedResolver` supports explicit Windchill/Configit phrasing and
tested attribute-led questions such as “For Part `0000003874`, what rule
expression is recorded?” It resolves requested aliases to canonical IDs and
adds the selected Part identity plus only the Configit identity fields needed
for the requested entity kinds. The 44 catalog fields are available, not
retrieved by default. Unrelated or ambiguous two-application questions must
not activate the pair.

Keep selector and target scope separate:

- Resolve exact Part selectors only against Windchill entity/native IDs and
  the mapped Windchill source facts.
- Include all eligible Configit candidates whose canonical kinds are
  represented by the requested mapped fields.
- Retrieve only requested Configit values and the identity fields needed to
  explain them.
- Do not filter Configit candidate IDs by equality or similarity to the Part
  selector.

## Main implementation files

### Frontend retrieval

- `frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-catalog.json`
- `frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-catalog.ts`
- `frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.ts`
- `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- `frontend/features/lattice-next/contracts/factual-evidence-v1.ts`
- `frontend/features/lattice-next/contracts/factual-field-registry.v1.json`

### .NET planning, binding, context, and answers

- `Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- `Lattice.AI.Runtime.Contracts/Relationships/WindchillConfigitRelationshipCatalog.cs`
- `Lattice.AI.Runtime/Relationships/WindchillConfigitRelationshipCatalogProvider.cs`
- `Lattice.AI.Runtime.Contracts/Context/WindchillConfigitRelationshipContext.cs`
- `Lattice.AI.Runtime/ContextCompilation/WindchillConfigitRelationshipContextBuilder.cs`
- `Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- `Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- `Lattice.AI.Runtime/Lattice.AI.Runtime.csproj` (embeds the shared catalog)

The request enters the existing Copilot answer flow through
`Orchestration.API/AI/Api/EngineeringImpactController.cs`; no separate
Windchill or Configit connection is opened during answer generation.

## Evidence projection, authorization, and context

The internal factual-evidence route validates and authorizes the request
before `FactualEvidenceService` reads the accepted server-side investigation
snapshot. The Configit and Windchill adapters project source metadata into
typed facts while retaining exact values, source/entity/field identity,
authority, transformation details, snapshot revision, and evidence/citation
references.

The frontend response carries the pair resolution, candidate scope, catalog
and resolver versions, and the existing investigation, snapshot,
authorization, request, and trace bindings. The API-side
`PlmBrainFactEvidenceRetriever` validates those bindings before exposing facts
to answer generation.

`WindchillConfigitRelationshipContextBuilder` adds a pair context only for the
planned workload. It requires the expected resolution and binding metadata,
then admits only facts that are:

- from the current investigation and accepted snapshot;
- source-authoritative and citation-eligible;
- attached to a Configit candidate in the resolver result; and
- in the requested Configit field set.

The context records requested fields, selected facts, and field-level
complete/partial coverage. Missing fields are not evidence that no candidate
exists and must not remove other valid facts or independently selected
Windchill facts. No mapping edge is synthesized.

### Answer packs and context budget

`ApplicationAnswerPackBuilder` carries the pair context into the
cross-application pack alongside applicable Windchill facts and source
evidence. The compact serializer can shorten structured references for
context delivery, but returned fact, citation, and evidence references must be
restored to their original values. Context-budget omissions are observable;
do not respond to a broad question by ranking, capping, or silently removing
relevant candidates.

## Synthesis, fact carry-forward, and citations

`ImpactAnswerService` uses the pair context to produce the visible summary:
exact requested values and readable source-backed candidate labels are
carried forward, missing requested fields are stated explicitly, and
conflicting source values remain separate. The assignment caveat is
“The approved field mappings scope these candidates but do not establish an
individual Windchill Part-to-Configit assignment.” The caveat must not replace
the requested answer.

The answer-v2 `facts` and evidence collections retain source/citation
references. The “Open cited evidence” support panel exposes supporting source
facts; the answer prose does not display inline source IDs. This is the
verified UI behavior for the replayed values, not proof that source excerpts
or citation identifiers are visible inline.

## Guardrails and failure behavior

- Authorization and request/snapshot/version bindings remain mandatory.
- Configit facts must be source-authoritative and carry valid evidence and
  citations; only requested fields and the resolved candidate scope are
  eligible for the pair context.
- A rejected Configit resolution does not erase independently selected
  Windchill facts.
- A missing field is reported as “not supplied” while other values remain in
  the answer.
- Conflicting source values are listed separately, not merged or selected by
  rank.
- Candidate identities in prose come from source-backed identity facts, not
  internal entity IDs.
- Answer-v2 schema fields are unchanged.

## Diagnostics

Pair-specific details are added to existing correlated execution-trace events:

- `retrieval-plan.created`: pair selected, requested field IDs and source
  applications.
- `retrieval.completed` (`fact-retrieval`): resolution state, target and
  candidate counts, catalog/resolver versions, and facts by application and
  field.
- `context.compiled`: resolution state, complete/partial coverage, selected
  fact count, requested/missing field counts and IDs, context inclusion and
  omission counts.
- `answer.scope-validation`: pair selection, resolution state, candidate
  count, coverage, and missing-field count.
- Existing answer-finalization diagnostics report fact/citation counts and
  outcome.

Default logs contain counts and registered field identifiers, not source
values, candidate/evidence IDs, or prompt text. Full-payload tracing remains
subject to the existing explicit trace controls.

## Tests and operational references

### Focused regression areas

| Behavior | Primary tests |
| --- | --- |
| Catalog shape and approved 3×44 associations | `frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts`; `Lattice.AI.Runtime.Tests/Relationships/WindchillConfigitRelationshipCatalogTests.cs` |
| Explicit and attribute-led field/application planning | `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs` |
| Candidate scope and source projection | `windchill-configit-relationship-resolver.test.ts`; `structured-fact-projection.test.ts` |
| Snapshot/request/authorization binding and partial field coverage | `Lattice.AI.Runtime.Tests/ContextCompilation/WindchillConfigitRelationshipContextBuilderTests.cs`; `ContextCompilerTests.cs` |
| Cross-application answer-pack carry-forward | `Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs` |
| Exact summary values, missing fields, conflicts, and assignment caveat | `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs` |

### Focused commands

Run the relevant regression after a behavior change; expand to broader suites
only when a focused test requires it.

```powershell
npm --prefix OrchestrationPlatform\frontend test -- features\lattice-next\copilot\factual-retrieval\windchill-configit-relationship-resolver.test.ts features\lattice-next\copilot\factual-retrieval\structured-fact-projection.test.ts
```

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~WindchillConfigitRelationshipCatalogTests|FullyQualifiedName~WindchillConfigitRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"
```

For each live question, record its exact prompt, investigation/revision,
request and trace IDs, submit-to-render time, source selection, planned and
retrieved fields, candidate/fact coverage, omissions, citations, model-call
outcome, and answer quality in the replay log. Keep prompts and source values
out of default telemetry.

## Performance and known limits

The acceptance target is end-to-end submit-to-render below 20 seconds without
adding a timeout. In the current accepted `steering` investigation snapshot,
the live log records 30 completed questions: ten easy WC–Configit questions
and twenty medium explicit-name/attribute-led questions. All returned HTTP
200. Completed browser responses ranged from 723 ms to 3,187 ms; the easy
replay averaged 1,510 ms. These measurements establish the result for this
investigation and replay, not a general latency guarantee.

All 30 correlated runtime traces recorded `model.invocation.skipped` for
these questions. The cold requests spent about 2.1 seconds in fact retrieval;
subsequent requests in each batch were generally under 250 ms. Treat that as
an observed path, not a guarantee that every broad or multi-source question
will skip model synthesis.

The candidate scope is intentionally investigation-wide for eligible
Configit entities. It is not a verified Part-to-Configit assignment and must
not be described as one.

The support panel exposes source facts, but answer prose does not display
inline citation identifiers. E10 also has a minor repeated “Work-item status”
label because that phrase serves as both a source record label and a requested
field label; the exact status and native ID remain separate and are not joined.

## Failure patterns and lessons already encoded

1. **Do not gate mapped facts on relationship proof.** The original E1 replay
   took 19,771 ms: planning selected the pair but supplied no linked IDs or
   exact Windchill identifiers, fact retrieval returned zero facts, and a
   fallback retrieved 165 source passages. The current E1 replay resolved an
   `assumed` scope and returned all four expressions in 2,904 ms. Keep both
   runs in the replay log; the earlier failure did not recur, but it remains a
   regression scenario.
2. **A missing field is not a missing candidate or a relationship failure.**
   E2 correctly marks rule descriptions not supplied, and E4/E8 report that
   no feature-description facts were supplied. Preserve other requested
   values and do not invent missing descriptions.
3. **Do not join unlinked source records.** E10 reports native ID `305` and
   status `InProgress` separately because the evidence does not establish
   they belong to the same item. The same guardrail applies even when an ID or
   label looks plausible.
4. **Inspect where facts disappear.** Compare planned fields, retrieved
   facts, context coverage/omissions, final summary, and evidence support
   before changing retrieval. E4/E8's ten compiler rejections were unrelated
   Windchill digests; they were not Configit fact losses.
5. **Optimize the actual path, not a proxy.** Measure submit through final
   rendered answer and correlate with stage traces. Retrieval-only timings,
   first-token time, and timeouts do not demonstrate the end-to-end objective.
6. **Keep the evidence boundary visible.** Structured facts and the support
   panel contain source-backed values; the summary remains readable but does
   not currently expose inline citation IDs.

## Reusing the pattern for the next pipeline: CB→Configit

Reuse the shared integration seams, not Windchill-specific assumptions. The
Codebeamer→Configit relationship mapping is still being prepared; this
document intentionally does not choose its relationship type, key, matching
rule, cardinality, or resolution states.

### Reuse where semantics match

- The shared factual field registry, accepted-snapshot projections, source
  adapters, authorization and request bindings, and evidence/citation
  contracts.
- The Copilot runtime route, `ImpactAnswerService`, context compiler,
  application answer pack, compact reference restoration, answer-v2 contract,
  and correlated telemetry.
- The tested approach of question-scoped field planning, explicit and
  attribute-led question coverage, focused tests, then fresh-conversation
  browser replays with request/trace correlation.

### Do not copy without confirmation

- The Windchill Part selector and the three Windchill source field IDs.
- WC–Configit's 44 target-field association set.
- The `assumed` field-wiring semantics, investigation-wide Configit candidate
  scope, empty mapping rows, and Part-to-Configit caveat.
- The current candidate identity expansion or the current question aliases.

Those details depend on the mapping and entity kinds you provide.

### Mapping handoff to capture

Before creating the CB→Configit catalog or resolver, record:

| Mapping decision | Needed detail |
| --- | --- |
| Source and target kinds | Which Codebeamer entity kinds map to which Configit entity kinds; do not assume the source is only a Requirement. |
| Canonical fields | Exact Codebeamer source IDs and Configit target IDs, including identity fields needed for candidate display. |
| Relationship basis | Explicit source relationship/evidence, exact field reference, approved field wiring, or another specified basis. |
| Direction and cardinality | Which side selects the other; one-to-one, one-to-many, many-to-many, and how duplicate or orphan records behave. |
| Matching and evidence | Required link/reference/URI/native-ID evidence, exactness rules, source authority, and whether matching values alone are insufficient. |
| Scope and state semantics | Candidate inclusion rule and precise meanings of `resolved`, `assumed`, `unresolved`, and `not-applicable` for this pair. |
| Negative and incomplete cases | No link, missing field, ambiguous selector, multiple candidates, conflicting values, and stale/provisional evidence behavior. |
| Answer claims | Whether the evidence permits a direct mapping/assignment statement or only a scoped candidate summary. |

Once supplied, translate the mapping into pair-specific catalog and tests.
Do not treat the WC–Configit field-wiring rule as a default for CB→Configit.

### Implementation sequence after mapping is available

1. Write the relationship contract and define its state/cardinality semantics.
2. Confirm canonical fields, aliases, entity kinds, source adapters, and
   source authority in the shared registry.
3. Add a versioned pair catalog and planner tests for explicit, attribute-led,
   ambiguous, and unrelated questions.
4. Resolve scope at the accepted-snapshot evidence boundary using only the
   evidence allowed by the mapping; keep exact matches, conflicts, and
   candidate multiplicity intact.
5. Retrieve only requested Configit fields plus necessary identities.
6. Bind the response to investigation, snapshot, authorization, request, and
   trace; compile field coverage without dropping independent valid facts.
7. Carry source values, identity, provenance, and citations through answer
   packs and deterministic summary finalization without changing answer-v2.
8. Add focused boundary tests, then test representative explicit and
   attribute-led prompts in fresh browser conversations.
9. Record end-to-end timings, stage metrics, omissions, evidence support, and
   each failure/replay in a separate CB→Configit question set and test log.
10. State what is proven by tests, what was live-replayed, and the measured
    latency range; do not promote the pipeline based only on catalog validity
    or unit tests.

## Key implementation file map

Paths are relative to `OrchestrationPlatform/`.

| Concern | Current WC–Configit files or next-pipeline reuse |
| --- | --- |
| Copilot turn, route selection, and runtime client | `frontend/features/lattice-next/copilot/execute-copilot-turn.ts`; `engineering-impact-runtime-routing.ts`; `engineering-impact-runtime-client.ts` |
| API request and composition | `Orchestration.API/AI/Api/EngineeringImpactController.cs`; `Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs` |
| Canonical fields and adapters | `frontend/features/lattice-next/contracts/factual-field-registry.v1.json`; `frontend/features/lattice-next/copilot/factual-retrieval/configit-field-registry.v1.ts`; `configit-fact-adapter.ts`; `codebeamer-requirement-field-registry.v1.ts`; `codebeamer-requirement-adapter.ts` |
| WC–Configit catalog and resolver | `frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-catalog.json`; `windchill-configit-relationship-catalog.ts`; `windchill-configit-relationship-resolver.ts` |
| Accepted-snapshot projection and evidence route | `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`; `frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.ts` |
| Runtime planning and pair binding | `Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`; `Lattice.AI.Runtime.Contracts/Relationships/WindchillConfigitRelationshipCatalog.cs`; `Lattice.AI.Runtime/Relationships/WindchillConfigitRelationshipCatalogProvider.cs` |
| Context and answer preservation | `Lattice.AI.Runtime/ContextCompilation/WindchillConfigitRelationshipContextBuilder.cs`; `ContextCompiler.cs`; `ApplicationAnswerPackBuilder.cs`; `CompactApplicationAnswerPackSerializer.cs`; `Lattice.AI.Runtime/Application/ImpactAnswerService.cs` |
| Regression coverage | `frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts`; `structured-fact-projection.test.ts`; `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`; `Lattice.AI.Runtime.Tests/Relationships/WindchillConfigitRelationshipCatalogTests.cs`; `Lattice.AI.Runtime.Tests/ContextCompilation/WindchillConfigitRelationshipContextBuilderTests.cs`; `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs` |
| CB→Configit additions | Reuse the Codebeamer and Configit registry/adapters above; add pair-specific catalog, resolver/context, planner cases, and tests only after the mapping contract is supplied. |

The upstream Windchill and Codebeamer extraction adapters are not the
answer-time projection path. New pair retrieval should use the accepted
investigation snapshot and the existing protected evidence route.
