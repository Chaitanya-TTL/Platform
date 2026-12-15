# Windchill–Codebeamer Copilot Pipeline

## Purpose and audience

This is the implementation guide for the Windchill (WC)–Codebeamer (CB)
question-answering path in Lattice Copilot. It is intended to:

- explain the full request path from a Copilot message to the cited answer;
- identify the pair-specific and shared implementation files;
- record the relationship semantics and evidence rules the implementation
  depends on; and
- give the next application-pair pipeline a concrete integration checklist.

Use this together with:

- the concise pair behavior and wiring notes in
  [windchill-codebeamer-copilot-wiring-reference.md](./windchill-codebeamer-copilot-wiring-reference.md);
- the exact 15-prompt evaluation rubric in
  [windchill-codebeamer-dual-retrieval-question-set.md](./windchill-codebeamer-dual-retrieval-question-set.md);
- the run-by-run outcomes and fixes in
  [windchill-codebeamer-dual-retrieval-test-log.md](./windchill-codebeamer-dual-retrieval-test-log.md); and
- the earlier integration history in
  [windchill-codebeamer-copilot-test-log.md](./windchill-codebeamer-copilot-test-log.md).

The test logs are the source of truth for replay results. This document
describes the architecture and contract, not a guarantee that every prompt
passes or meets a latency objective.

## Executive summary

WC–CB is a **pair-specific field-wiring pipeline**. The user selects an
authoritative Windchill Part, and the answer path may include all
source-authoritative Codebeamer Requirement candidates already present in the
accepted investigation snapshot. The part is a *scope selector* for including
those candidates; it is not proof that any one candidate is assigned to that
part.

In particular:

- The pipeline does not require URI equality or a verified WC-to-CB link to
  report sourced CB candidate facts.
- It does not join Windchill identifiers to Codebeamer identifiers or infer
  identity from matching numbers.
- It does not rank, cap, filter, merge conflicting values, or drop supplied
  candidate facts as a way to make the answer simpler.
- Each returned fact remains attached to its own application, entity, source
  field, exact value, evidence, citation, snapshot revision, and authorization
  decision.
- An `assumed` scope means the supplied Requirements are included under
  investigation-wide field-wiring scope. It does **not** mean a
  Part-to-Requirement edge was found.

The implementation reuses the Lattice factual-answer runtime, snapshot
projection, authorization, context compilation, answer-pack, prompt, citation,
and telemetry systems. The WC–CB resolver, catalog, planning cues, context
block, and answer caveat are pair-specific.

## Terminology and relationship semantics

These terms are deliberately distinct in code and in answers:

| Term | Meaning in this pipeline |
| --- | --- |
| **Selected Part** | An authoritative Windchill Part selected from the current investigation using the planned linked entity or exact identifier. |
| **Candidate Requirement** | An authoritative Codebeamer entity whose canonical kind is `requirement`, present in the same accepted investigation snapshot. |
| **Candidate scope** | The set of supplied Requirement candidates the user asked the pipeline to consider. For this pair, all eligible candidates are retained when the selected Part and the required pair fields are present. |
| **`assumed` resolution** | Candidate inclusion under the approved field-wiring rule. It is not a resolved entity-to-entity relationship. |
| **Mapping evidence** | Evidence that explicitly supports a particular source-to-target mapping. WC–CB currently emits no such mapping rows for field wiring; `matches` and context `Mappings` are empty. |
| **`unresolved` resolution** | No authoritative Part was selected or no eligible Requirement candidates were supplied. Missing URIs alone do not make candidate scope unresolved. |
| **`not-applicable` resolution** | The question did not select the WC–CB workload. |

The catalog's canonical relationship type is descriptive metadata for the
pair-specific rule. It is not evidence that an individual Part governs an
individual Requirement.

When a question asks whether a specific Requirement belongs to a Part, the
answer must distinguish the available candidate facts from actual assignment
evidence. If no mapping evidence exists, say so while still reporting the
supplied candidates and other facts the user requested. Do not let an
assignment caveat suppress unrelated sourced values.

## End-to-end request path

The high-level path is:

1. **Copilot receives a message.** The CopilotKit route or investigation
   endpoint calls the shared `executeCopilotTurn` orchestration.
2. **The frontend selects the answer route.** If the Engineering Impact
   runtime is enabled and has an endpoint and credential provider, the turn is
   sent to the .NET runtime. If the feature is disabled, the legacy route is
   selected. If enabled but not ready, the turn is blocked rather than silently
   treated as a successful runtime answer.
3. **The .NET API authenticates and binds the request.** The protected
   `POST /api/engineering/impact-answer` endpoint establishes request/trace
   context, snapshot revision, conversation identifiers, and authorization
   scope.
4. **The runtime interprets and plans the question.** It identifies the
   requested source applications and factual field IDs, classifies the
   conversation turn, and creates a workload plan. Attribute-led wording can
   select WC and CB even when the question does not name either application.
5. **The runtime builds a retrieval plan.** It plans exact structured facts
   and any other required evidence. It does not assume the pair relationship
   is a URI join.
6. **The runtime calls the protected PLM Brain evidence service.** Fact
   evidence is requested with the investigation, planned fields, selected
   entities/identifiers, snapshot binding, authorization decision, request ID,
   and trace ID. Source passages or application context use their own
   retrieval plans when the question needs them.
7. **The evidence service loads the accepted snapshot and projects facts.**
   Windchill and Codebeamer source metadata is converted to typed factual
   evidence with provenance and citations. The pair resolver determines the
   candidate scope, then the service returns the requested facts and
   relationship-resolution metadata.
8. **The runtime validates returned bindings.** It rejects evidence that does
   not match the authorized investigation, snapshot/source version,
   ontology, authorization decision, request, and trace.
9. **The context compiler validates and packages evidence.** It binds the
   WC–CB resolution to the request context, selects authoritative requested
   Requirement facts for the candidate IDs, computes field coverage, and
   creates a `ContextPackage`.
10. **Answer packs and prompts are assembled.** The cross-application pack
    carries structured facts, their sources, and related source passages. The
    WC–CB instructions tell the model how to distinguish candidate scope from
    an assignment.
11. **The model proposes a response.** The runtime validates candidate
    references and carries evidence forward. Pair-specific deterministic
    answer post-processing protects sourced Requirement values, requested
    Windchill values, and relationship caveats from an incomplete or
    contradictory model summary.
12. **Citations are resolved and the answer is returned.** The .NET result is
    mapped back into Copilot's answer format, persisted to the conversation,
    and rendered with citations.

Not every question invokes every retrieval lane. The workload and scope plans
control which source-evidence, structured-fact, application-context, entity
resolution, and graph-impact calls are needed. Avoid adding an unconditional
full graph/map retrieval to a narrow attribute question.

## Copilot wiring

### Frontend entry and runtime selection

Copilot turns enter through either the CopilotKit route or the investigation
Copilot route. Both use `executeCopilotTurn`, which validates the message and
snapshot revision, applies idempotency/thread checks, records the user turn,
loads the conversation history, and selects the runtime route.

`routeEngineeringImpactAnswer` reads
`LATTICE_AI_RUNTIME_ENGINEERING_IMPACT_ANSWERS_ENABLED` and the runtime
client's readiness. In development the runtime is enabled by default unless
the flag overrides it. The route has three outcomes: `legacy`, `runtime`, or
`blocked`.

The runtime client:

- acquires a runtime access token;
- posts JSON to `/api/engineering/impact-answer`;
- forwards `X-Copilot-Request-Id`, `X-Copilot-Route-Source`,
  `traceparent`, and `X-Copilot-Snapshot-Revision`;
- includes the investigation ID, question, conversation/turn IDs, and
  available continuation state/history; and
- validates the response shape and investigation ID before mapping the result
  to the Copilot answer type.

### API and runtime composition

The endpoint is protected by the `AiRuntime` authorization policy. The
controller resolves the authorization context before calling
`IImpactAnswerService`. It validates or creates request/trace identifiers and
records ingress, authorization, completion, and response events.

`AddAiRuntime` registers the answer service and its collaborators:
question/conversation interpreters, scope planner, Plm Brain client/retrievers,
context compiler, prompt catalog/assembler, model gateway, candidate parser,
telemetry, and authorization components. `Program.cs` calls this composition
extension and maps controllers.

The .NET service calls Plm Brain's protected internal evidence routes. The
fact-evidence adapter calls
`/api/internal/v1/investigations/{investigationId}/fact-evidence`; the
Next.js route authorizes the service request and executes the
`FactualEvidenceService` against the accepted server-side investigation
snapshot. The application-specific Windchill and Codebeamer extraction
adapters are upstream of this synchronous answer-time path: the answer request
uses the captured investigation snapshot rather than opening a direct
Windchill or Codebeamer connection for each question.

### Answer contract

The runtime returns `ImpactAnswerResult` with a disposition, summary, impacts,
facts, application contexts, source evidence, resolved sources/citations,
issues, and request context. The frontend maps the supported dispositions to
Copilot answer, clarification, abstention, denial, or unavailable states.
The facts/evidence collections are not optional implementation details: they
are the structured basis for what the visible answer says.

## Pair-specific planning and scope selection

### Shared factual field registry

`frontend/features/lattice-next/contracts/factual-field-registry.v1.json`
defines canonical field IDs and metadata used to interpret aliases and
application ownership. The .NET `FactualFieldRegistry` loads the same
registry as an embedded resource. The Windchill and Codebeamer adapter
registries in TypeScript are derived from it rather than maintaining
independent field lists.

The registry carries canonical entity/record kinds, source field names,
display labels, natural-language aliases, value/freshness policies, and
evidence/citation requirements. Examples used by this pair include:

- Windchill Part identity, number, revision, lifecycle state, product view,
  dimensions, weight, preferred product, and source role; and
- Codebeamer Requirement native ID, Requirement ID/external key, title,
  status, description, priority, version, project/tracker fields, categories,
  severities, source execution ID, and stale state.

Use the canonical field ID in plans and evidence. Keep source field names and
display labels for source projection and answer explanation. Exact source
values are not normalized merely to make values from the two systems
comparable.

### Natural-language interpretation

`FactFieldNeedResolver`:

- recognizes registered field aliases and resolves them to canonical field
  IDs;
- infers Windchill and Codebeamer together for supported pair phrasings,
  including attribute-led questions that omit application names;
- adds the necessary candidate identity fields when the question asks for
  candidate/Requirement facts;
- adds Windchill identity fields needed to identify the selected Part; and
- scopes Windchill-specific attributes to the Part mention so a nearby
  Requirement does not cause a CB alias to be mistaken for a Windchill value.

`QuestionInterpreter` and `ConversationTurnInterpreter` classify the question
and conversation state. `QuestionWorkloadPlanner` groups the selected fields
and sources into workload categories used by downstream planning. Explicit
WC–CB comparisons must remain new factual questions when they are not actually
follow-ups to a prior answer.

The resolver is phrase- and registry-driven. When adding a question pattern,
test the exact words and the negative/ambiguous forms; do not make the
relationship classifier so broad that any two-application question triggers
extra Requirement retrieval.

## Pair catalog and frontend resolver

The TypeScript catalog is
`frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-catalog.json`.
The .NET project embeds this same JSON resource; it is parsed and validated by
`WindchillCodebeamerRelationshipCatalogProvider`. The provider checks the
expected version, rule ID, direction, canonical type, field sets, and
relationship basis. The TypeScript catalog loader validates its corresponding
shape.

The current rule, `WC_CODEBEAMER_PART_REQUIREMENT`, specifies:

- source application: `windchill`;
- target application: `codebeamer`;
- direction: `windchill-to-codebeamer`;
- basis: `approved-field-wiring`;
- source identity fields: `windchill.part.identity`,
  `windchill.part.native-id`, and `windchill.part.number`; and
- target fields: Requirement native ID, title, status, description, and the
  registered Codebeamer Requirement fields represented in the catalog.

The frontend `resolveWindchillCodebeamerFactScope` only operates when the
planned request contains the pair applications and the expected Part and
Requirement identity fields. It accepts a selected Windchill entity only when
that entity is a source-authoritative fact with an eligible Part-like record
kind and the planned linked ID or exact identifier selects it. It then
includes every source-authoritative, non-provisional Codebeamer `requirement`
entity in the accepted snapshot.

The result includes `targetEntityIds`, `candidateEntityIds`, catalog and
resolver versions, and a resolution state. It deliberately returns
`matches: []`: there is no URI/native-ID equality matcher and no per-candidate
mapping proof in this field-wiring behavior. Do not change this to a join on
equal-looking numeric IDs.

The evidence service separately filters facts by the question's planned field
IDs. For a selected WC–CB workload it expands the projected Codebeamer facts
for those requested fields; the .NET context builder then retains only facts
whose entity IDs belong to the resolution's candidate Requirement set. This
expansion is not a mandate to retrieve every Codebeamer field or every
investigation source.

## Evidence projection, authorization, and context

### Projection from accepted snapshot

The internal fact-evidence route validates the request and its snapshot
binding, authorizes `investigation:read-impact-evidence`, then calls
`FactualEvidenceService.retrieveFacts`.

That service:

1. loads the named investigation's server-side snapshot;
2. verifies the snapshot is the current accepted revision and its knowledge
   graph matches the authorized source/ontology binding;
3. projects Windchill and Codebeamer source-field metadata into generic facts;
4. resolves the selected Part and candidate Requirement IDs under the
   pair-specific rule;
5. selects requested field facts and attaches evidence/citation IDs and the
   investigation snapshot revision; and
6. returns resolution state, candidate IDs, catalog/resolver versions, facts,
   and request/snapshot/authorization bindings.

`codebeamer-requirement-adapter.ts` and `windchill-part-fact-adapter.ts`
preserve source values, native identifiers, source-field metadata, source
authority, transformation trace, temporal/freshness metadata, and citations.
When an expected field is absent, the projection records an omission or field
coverage gap; it does not fabricate a value. Distinct source candidates remain
distinct facts, including conflicting values and multiple identifiers for one
entity.

### Binding and trusted context

The API-side `PlmBrainFactEvidenceRetriever` validates that the returned
contract, investigation, source version, ontology version, authorization
decision ID, request ID, and trace ID agree with the request before exposing
the facts to answer generation.

`ContextCompiler` binds the frontend resolution evidence to the current
`ContextPackage`. `WindchillCodebeamerRelationshipContextBuilder` only builds
a block when:

- the planned workload selected both applications and the required pair
  identity fields;
- the resolution's investigation, snapshot, authorization, request, trace,
  catalog, and resolver versions are valid and consistent;
- each target ID is also in the supplied candidate IDs; and
- included Codebeamer facts are source-authoritative, citation-eligible,
  from the same investigation/snapshot/authorization, belong to a candidate
  target ID, and match a requested field.

The builder records the requested Codebeamer fields, facts, and missing-field
coverage (`complete` or `partial`). It does not manufacture WC–CB mapping
evidence. `unresolved` or empty candidates may be reported, but should not
cause unrelated supplied facts to be removed.

### Answer packs and token budget

`ApplicationAnswerPackBuilder` creates a cross-application pack for
relationship facts and their associated sources/passages. It preserves the
relationship context and candidate facts for the cross-application bucket.
`CompactApplicationAnswerPackSerializer` compacts identifiers for model
context, then restores original identifiers in returned fact, citation, and
evidence references.

`ContextCompiler` approves candidates under the configured context budget and
records any omissions. The objective for broad questions is to reduce
irrelevant context and redundant pipeline work, not to truncate the question,
drop relevant evidence, or return early at an arbitrary timeout.

## Synthesis, fact carry-forward, and citations

The standard prompt is the source-controlled `engineering-impact` prompt. When
a WC–CB context block is selected, `ImpactAnswerService` adds pair-specific
instructions: distinguish the selected Part from all investigation-supplied
Requirement candidates, do not infer an individual assignment, retain all
requested candidates and conflicting values, and support every reported
Requirement value with its own evidence/citation.

The model is not the authority for source values. After candidate generation,
the finalization path:

- carries requested exact structured facts forward from the approved context;
- determines whether the question needs an assignment caveat;
- emits the appropriate investigation-wide candidate summary when the
  candidate scope or missing requested Windchill fields makes the model
  summary unsafe/incomplete;
- appends the requested Windchill values or an explicit `not supplied`
  statement, without copying a Codebeamer value into a Windchill field; and
- resolves source IDs/citation IDs against the context's source collection.

This deterministic path was added because successful retrieval alone did not
guarantee that the model's prose included every supplied candidate or exact
value. The finalizer must protect completeness without turning scope
guardrails into a reason to answer “no” when useful sourced candidate facts
are present.

`ImpactAnswerResult.Facts` remains a structured evidence payload; the visible
summary must still state the figures/values the user asked for. Do not treat
the presence of facts in the payload as a substitute for answering in the
summary.

## Logging and diagnosis

### Correlation

Use the Copilot request ID and W3C trace ID to follow one question across the
frontend, .NET runtime, and internal evidence service. The request context
also carries the investigation ID, snapshot revision, conversation/turn IDs,
route source, and authorization decision as appropriate.

### Useful event groups

The structured `CopilotExecutionTrace` events include stages for:

- ingress and authorization (`request.received`,
  `authorization.completed`);
- conversation and question interpretation (`conversation.interpreted`,
  `question.interpreted`);
- source selection and retrieval planning (`routing.decided`,
  `scope-planning`, `retrieval-plan.created`);
- source-evidence, fact, application-context, and PLM retrieval
  (`retrieval.started`, `retrieval.completed`, `retrieval.failed`,
  `retrieval.not-run`);
- context compilation and approval (`context.compiled`,
  `context.approved`);
- answer scope checks (`answer.scope-validation`);
- citation resolution (`citation.resolution.completed`); and
- final completion/response (`request.completed`, `response.returned`).

The trace summaries are intended to show *where* facts disappeared: planned
application/field counts, retrieved fact counts by source/field, context
candidate/omission counts, model input/output token usage and duration,
citation resolution counts, and request outcome. Compare counts at the
question plan, retrieval response, approved context, answer pack, and final
answer boundaries. This separates:

- missing/incorrect planning;
- retrieval or source projection loss;
- binding/authorization rejection;
- context compiler omission;
- model synthesis omission/contradiction; and
- citation resolution failure.

### Payload handling

The default trace detail is summary-only. Full payload tracing requires the
diagnostic request header, enabled configuration, and a non-production
environment. Production rejects full payload tracing. The trace logger also
redacts credential-like values. Do not turn on full payloads as a first step:
use IDs/counts/durations first, and only enable payload capture in an
approved, non-production investigation when content inspection is necessary.

The API's `IAiRuntimeTelemetry` records stage durations and outcomes
independently of detailed execution trace events. Prefer those summaries for
latency analysis before inspecting payloads.

## Tests and operational references

### Focused regression areas

| Behavior | Primary tests |
| --- | --- |
| Pair resolver includes every authoritative Requirement and does not URI-match or join equal native IDs | `frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts` |
| Windchill/Codebeamer fact projection, source provenance, missing fields, and evidence retention | `frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts` |
| Relationship catalog version and rule integrity | `Lattice.AI.Runtime.Tests/Relationships/WindchillCodebeamerRelationshipCatalogTests.cs` |
| Pair-specific context coverage and binding | `Lattice.AI.Runtime.Tests/ContextCompilation/WindchillCodebeamerRelationshipContextBuilderTests.cs` and `ContextCompilerTests.cs` |
| Cross-application answer-pack carry-forward | `Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs` |
| Natural-language field/application planning and phrasing regressions | `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs` and `ConversationTurnInterpreterTests.cs` |
| Final summary, caveat, source-value preservation, and citation behavior | `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs` |
| Protected Plm Brain request binding | `Lattice.AI.Runtime.Tests/FactEvidence/PlmBrainFactEvidenceRetrieverTests.cs` and `Orchestration.API.Tests` |

The focused commands recorded in the concise wiring reference are:

```powershell
npm --prefix OrchestrationPlatform\frontend test -- features\lattice-next\copilot\factual-retrieval\windchill-codebeamer-relationship-resolver.test.ts features\lattice-next\copilot\factual-retrieval\structured-fact-projection.test.ts

dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~WindchillCodebeamerRelationshipCatalogTests|FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"
```

Run a relevant focused regression after each behavioral change. Do not rerun
large suites after every question replay when no code changed. For a new live
question, record the exact prompt, investigation/snapshot, request ID,
browser submit-to-render time, source selection, per-field fact counts,
context omissions, model input tokens/duration, citation coverage, answer
quality, and the diagnosed failure stage.

### Current measured campaign

The current dual-retrieval log covers seven explicit-name prompts and eight
attribute-led prompts. The latest recorded tally is:

- explicit-name prompts satisfactory: **6/7**;
- attribute-led prompts satisfactory: **6/8**; and
- attribute-led prompts under 20 seconds: **7/8**.

The exact campaign records and remaining gaps are in the test log. In
particular, A5 is a known latency miss (27.862 seconds in its recorded replay)
and E4's recorded answer includes the second Windchill Part values in the
source-values section but does not align both Parts in the main comparison.
These results show that representative runs can be under 20 seconds; they do
not establish a universal 20-second service-level guarantee.

## Failure patterns and lessons already encoded

These are useful regression patterns for later pipelines:

1. **Do not gate useful candidate facts on unverified relationship proof.**
   The earlier URI-oriented guardrail caused answers to suppress supplied
   Codebeamer facts even when the requested facts and citations were available.
   The current rule explicitly distinguishes candidate scope from proven
   assignment.
2. **Never compare identifiers across systems just because their text is
   similar.** A Windchill Part number is a selector for the Windchill Part; it
   is not a Codebeamer Requirement ID.
3. **Separate planning from retrieval.** If a question requests an attribute
   but the trace's planned field list omits it, the issue is planning, not
   retrieval. Add a narrow alias/entity-scope test at the planner boundary.
4. **Separate retrieved facts from answer prose.** Complete retrieval can
   still lead to omitted or contradictory prose. Check context counts and then
   fix synthesis/carry-forward, rather than broadening retrieval unnecessarily.
5. **Represent missing values explicitly without losing the candidate
   answer.** A missing Windchill field must not cause Codebeamer candidates to
   disappear, and a Codebeamer field must not be used as a fallback value for
   Windchill.
6. **Keep field families source-scoped.** For example, Windchill
   version/latest and Codebeamer version/stale are separate attributes even
   if the user asks for a comparison.
7. **Measure end-to-end latency and its components.** Large model input and
   model-call time have dominated some slow answers. Do not claim a latency
   fix from retrieval-only timings, and do not add a timeout as a substitute
   for reducing unnecessary work.

## Reusing the pattern for the next pipeline

Reuse the **integration seams**, not WC–CB's domain assumptions. Before
implementing a new pair, complete the following steps.

### 1. Write down the pair's relationship contract

Specify the source and target applications/entity kinds, whether the
relationship is verified or merely a scope convention, keys and evidence
required, cardinality, candidate selection, exact/fuzzy matching policy,
ambiguity behavior, missing-data behavior, and whether causal or assignment
claims are allowed.

Make the language unambiguous: define what `resolved`, `assumed`,
`unresolved`, and `not-applicable` mean for the new pair. Do not reuse the
WC–CB meaning if the next pair has actual relationship links.

### 2. Define fields before adding resolver logic

Add or confirm canonical field IDs, source application ownership, entity
kinds, source field names, aliases/display labels, value preservation rules,
and citation/evidence requirements in the shared field registry. Make sure
source adapters map actual snapshot fields to the same IDs the planner
requests.

### 3. Add a pair catalog and planner selection

Create a pair-specific catalog and validate its version and rule shape.
Ensure the frontend resolver and .NET consumer read the same catalog
resource. Add question-planning tests for:

- explicit application names;
- attribute-led questions with no application names;
- every requested attribute/alias and singular/plural form;
- multiple source entities and conflicting values;
- negated relationship language; and
- unrelated two-application questions that must not trigger the pair path.

### 4. Implement relationship resolution at the correct trust boundary

Resolve from the accepted, authorized snapshot. Validate entity kind,
authority, identity quality, and source provenance. Carry candidate IDs and
rule/version metadata explicitly. Never infer a join from coincidentally
equal IDs; require the relationship proof defined by the new contract.

### 5. Scope retrieval to the requested work

Return the requested fields for every eligible target candidate required by
the contract. Preserve distinct candidates and values. Do not add a candidate
cap, rank, lossy merge, or unrelated full-source retrieval for convenience.
When the correct result is “no value supplied,” preserve that as a coverage
gap rather than making up a default.

### 6. Bind and compile evidence

Carry snapshot/source version, ontology, authorization decision, request ID,
and trace ID across the frontend/API boundary. Validate them in the adapter
and context compiler. Build a pair-specific context block that exposes
resolution state, verified mappings (if any), requested fields, facts,
evidence, citations, and missing-field coverage.

### 7. Preserve answer contract and meaning

Add the new pair's facts to the application answer pack without breaking
answer-v2 shapes or reference restoration. Prompt instructions must describe
the pair's approved semantics, not generic relationship assumptions. Use
deterministic source-derived output where needed to prevent missing or
contradictory model prose; keep all supplied values and provenance explicit.

### 8. Test every boundary and run measured live questions

Add focused tests for resolver selection, evidence projection, authorization
and snapshot binding, context inclusion/omission, answer-pack round-trip,
summary and citation completeness, and negative cases. Then run a small
representative Copilot question set through the real path and log the
end-to-end time plus per-stage evidence. Keep failed prompts in the ledger
with their root cause and replay result.

### 9. Promote only what is proven

Do not call the next pair production-ready because its catalog parses or its
unit tests pass. State separately what is proven by tests, what was verified
in a live Copilot replay, what is untested, and what latency distributions
have actually been measured.

## Key implementation file map

Paths are relative to `OrchestrationPlatform/`.

| Pipeline concern | File(s) |
| --- | --- |
| CopilotKit and investigation Copilot entry points | `frontend/app/api/lattice/copilotkit/[[...path]]/route.ts`; `frontend/app/api/lattice/investigations/[investigationId]/copilot/route.ts` |
| Turn persistence, snapshot checks, and runtime selection | `frontend/features/lattice-next/copilot/execute-copilot-turn.ts`; `frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts` |
| HTTP client and response mapping | `frontend/features/lattice-next/copilot/engineering-impact-runtime-client.ts`; `frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts` |
| .NET runtime endpoint and request DTO | `Orchestration.API/AI/Api/EngineeringImpactController.cs`; `Orchestration.API/AI/Api/ImpactAnswerRequestDto.cs` |
| Runtime service registration | `Orchestration.API/Program.cs`; `Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs` |
| Main orchestration, finalization, and pair-specific synthesis | `Lattice.AI.Runtime/Application/ImpactAnswerService.cs` |
| Question fields, source selection, and relationship intent | `Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`; `Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`; `Lattice.AI.Runtime/QuestionUnderstanding/ConversationTurnInterpreter.cs` |
| Shared factual registry and .NET registry loader | `frontend/features/lattice-next/contracts/factual-field-registry.v1.json`; `Lattice.AI.Runtime.Contracts/FactEvidence/FactualFieldRegistry.cs` |
| Typed per-source fact registries/adapters | `frontend/features/lattice-next/copilot/factual-retrieval/codebeamer-requirement-field-registry.v1.ts`; `codebeamer-requirement-adapter.ts`; `windchill-part-field-registry.v1.ts`; `windchill-part-fact-adapter.ts`; `structured-fact-projection.ts` |
| Pair catalog and frontend candidate resolver | `frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-catalog.json`; `windchill-codebeamer-relationship-catalog.ts`; `windchill-codebeamer-relationship-resolver.ts` |
| Protected factual evidence route and service | `frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.ts`; `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`; `frontend/features/lattice-next/plm-brain/universal/impact-evidence-authorization.ts` |
| .NET Plm Brain transport and binding validation | `Orchestration.API/AI/Adapters/PlmBrainClient.cs`; `Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs`; `Lattice.AI.Runtime.Contracts/Scope/FactEvidencePlan.cs` |
| Pair resolution/context contracts and builder | `Lattice.AI.Runtime.Contracts/Context/WindchillCodebeamerRelationshipContext.cs`; `Lattice.AI.Runtime.Contracts/Relationships/WindchillCodebeamerRelationshipCatalog.cs`; `Lattice.AI.Runtime/Relationships/WindchillCodebeamerRelationshipCatalogProvider.cs`; `Lattice.AI.Runtime/ContextCompilation/WindchillCodebeamerRelationshipContextBuilder.cs` |
| Shared context, answer packs, and compact serialization | `Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`; `ApplicationAnswerPackBuilder.cs`; `CompactApplicationAnswerPackSerializer.cs` |
| Answer contracts, prompt, and model generation | `Lattice.AI.Runtime.Contracts/Answers/AnswerContracts.cs`; `Lattice.AI.Runtime/Prompts/PromptAssembler.cs`; `Lattice.AI.Runtime/Prompts/SourceControlledPromptCatalog.cs`; `Lattice.AI.Runtime.Azure/Models/AzureOpenAiModelGateway.cs` |
| Trace schema, logging, and metrics | `Lattice.AI.Runtime/Telemetry/`; `Orchestration.API/AI/Telemetry/CopilotExecutionTraceLogger.cs`; `Orchestration.API/AI/Telemetry/CopilotExecutionTraceOptions.cs` |
| Pair resolver, projection, planning, context, synthesis, and API regressions | `frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts`; `structured-fact-projection.test.ts`; `Lattice.AI.Runtime.Tests/QuestionUnderstanding/`; `Lattice.AI.Runtime.Tests/ContextCompilation/`; `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`; `Lattice.AI.Runtime.Tests/FactEvidence/`; `Orchestration.API.Tests/` |

The upstream source adapters
`Orchestration.API/Engineering/Adapters/Windchill/WindchillEngineeringAdapter.cs`
and
`Orchestration.API/Engineering/Adapters/Codebeamer/CodebeamerEngineeringAdapter.cs`
belong to source discovery/extraction and should not be confused with the
answer-time snapshot projection path.
