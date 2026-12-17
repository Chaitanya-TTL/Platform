# Lattice WC→SAP Digital Thread: Relationship Resolution, Depth-2 Traversal, Impact Composition, and AI Interpretation

## Evidence and scope

This handover describes the checked-in implementation and distinguishes it from
recorded local live runs and older plans. It is documentation only: no runtime
code, tests, relationship data, prompts, or configuration were changed for this
deliverable.

Evidence labels used below:

| Label | Meaning |
| --- | --- |
| **Current source** | Verified against the working-tree implementation. |
| **Recorded test** | A test result documented in a checked-in report; it was not rerun for this handover. |
| **Recorded live run** | A prior local frontend/API replay documented in the guide, report, or supplied trace. It is not production evidence. |
| **Unverified** | The available repository and conversation artifacts do not establish the claim. |

The only pre-existing worktree change observed while researching was
`SAP-BOM-Extractor/dev_jco_rfc.trc`; it is unrelated and was left untouched.
The history and validation figures in this document are historical evidence,
not claims that the suites pass today. No tests or builds were run for this
documentation-only task.

## Executive summary

Lattice is an enterprise engineering-intelligence and new-product-development
(NPD) digital-thread platform that brings evidence from PTC Windchill, SAP,
Configit, and Codebeamer into an investigation-scoped experience. The WC→SAP
pilot accepts the project assumption that Windchill Part
`OR:wt.part.WTPart:1717121` and SAP Material `MAT7893` represent the same
product. It deliberately keeps that business assertion separate from selecting
a Material record, retrieving facts for that Material, and interpreting
possible business implications.

The implemented path has four important properties:

1. A versioned catalog and bounded resolver select SAP Material records using
   explicit accepted relationship evidence first, then an accepted shared
   subject representative, exact identity fields, preferred product ID, and
   finally configured fuzzy identity. Resolution is snapshot-bound and returns
   ambiguity rather than silently choosing among multiple eligible records.
2. The selected Material IDs are passed to fact retrieval. Fact retrieval does
   not re-run the relationship resolver. A missing stock or other requested
   fact does not erase a relationship result that has already resolved.
3. Narrow facts and broad WC→SAP impact composition are deterministic. The
   broad composer keeps the selected Windchill change facts, SAP stock facts,
   and any available movement/accounting/history facts with their source
   references and citations.
4. A single focused LLM call may append an **Impact Interpretation** section.
   The LLM does not select SAP Materials, discover relationships, or replace
   deterministic facts or citations. In the latest available live trace, this
   call was attempted with 5,352 estimated prompt tokens and failed with Azure
   OpenAI HTTP 401 before a model response was received. The request was under
   the narration budget; the confirmed failure class is provider
   authentication/endpoint configuration, not retrieval, composition, or
   prompt size.

**Current outcome:** deterministic WC→SAP evidence survives the narration
failure and is returned as a partial answer with
`wc-sap-narration-unavailable` and the safe diagnostic
`narration-provider-failed`. The current runtime therefore does not meet the
requested successful-narration acceptance criteria until the Azure credential
or endpoint configuration is corrected and the live UI replay succeeds.

## 1. Project background and current architecture

### 1.1 Why the digital thread matters

Engineering decisions in Windchill may have product, inventory, manufacturing,
procurement, or financial context represented in other systems. A digital
thread makes those facts inspectable together without treating co-occurrence as
proof that one event caused another. Lattice provides a bounded investigation
context; it does not make every cross-application relationship universally
known.

The current platform includes source-specific and canonical information:

- **Investigation snapshots** retain the selected investigation, revision,
  lifecycle/acceptance state, accepted evidence IDs, and a canonical
  representation used for requests.
- **Canonical entities** represent typed records with stable internal IDs.
  **Native identifiers** retain source identifiers such as the Windchill OR
  identifier or SAP material number. They are distinct namespaces and must
  not be compared across applications as if equal.
- **Subject representatives** express which canonical/native records the
  accepted investigation is about. `subject.candidateIds` can contain native
  or canonical identifiers; the typed resolver maps them to source entities
  before using them.
- **Application participation** describes which systems contributed
  evidence. It is separate from a relationship edge or a business fact.
- **Relationship evidence** records a structural or approved business
  relationship and its evidence/basis. It is not interchangeable with
  investigation co-occurrence.
- **Fact evidence** holds registered fields and exact values, dimensions,
  source provenance, evidence IDs, and citation IDs.
- **Source references and citations** make returned facts inspectable. The
  deterministic answer path carries these through composition; narration
  does not create citations.
- **Question interpretation and workload planning** turn the user text into
  typed entity IDs, requested applications/fields, and exact/broad workload
  categories.
- **Relationship resolution** selects a target record within the accepted
  snapshot. **Fact retrieval** then reads requested registered facts for that
  target.
- **Answer composition** produces exact deterministic sections from selected
  evidence. **LLM narration** is an optional explanatory layer over that
  already-selected evidence.

The relevant contracts are in
[intelligence-v1.ts](../../OrchestrationPlatform/frontend/features/lattice-next/contracts/intelligence-v1.ts),
[factual-evidence-v1.ts](../../OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-evidence-v1.ts),
and
[relationship-result-v1.ts](../../OrchestrationPlatform/frontend/features/lattice-next/contracts/relationship-result-v1.ts).
The investigation snapshot contract is in
[investigation-snapshot.ts](../../OrchestrationPlatform/frontend/features/lattice-next/kernel/contracts/investigation-snapshot.ts).

### 1.2 End-to-end request flow

```mermaid
sequenceDiagram
    participant UI as Lattice Copilot UI
    participant Next as Next.js Copilot route
    participant Turn as executeCopilotTurn
    participant Client as EngineeringImpactRuntimeClient
    participant API as .NET Orchestration API
    participant Resolver as PLM Brain relationship route
    participant Facts as PLM Brain fact-evidence route
    participant Snap as Accepted investigation snapshot
    participant Model as Azure OpenAI via existing gateway

    UI->>Next: question + investigation/thread/snapshot revision
    Next->>Turn: validate and execute Copilot turn
    Turn->>Turn: choose runtime or legacy route
    Turn->>Client: answer(question, investigation, trace context)
    Client->>API: POST /api/engineering/impact-answer
    API->>API: authorize, interpret, plan, resolve source Part
    API->>Resolver: POST internal relationship-resolution
    Resolver->>Snap: bind accepted snapshot and select SAP Material
    Resolver-->>API: resolved target IDs + resolution/binding
    API->>Facts: POST internal fact-evidence with resolved target IDs
    Facts->>Snap: project registered facts; retrieve bounded change/SAP facts
    Facts-->>API: facts, traversals, evidence IDs, citations, snapshot binding
    API->>API: deterministic sections and sources/facts
    API->>Model: focused narration prompt over selected evidence
    Model-->>API: answer-v2 response or provider failure
    API-->>Client: deterministic result plus optional narration/issue
    Client->>Turn: parse and map response/citations
    Turn-->>Next: persist completed turn
    Next-->>UI: answer, status, citations
```

The main UI route is
[route.ts](../../OrchestrationPlatform/frontend/app/api/lattice/investigations/%5BinvestigationId%5D/copilot/route.ts);
the CopilotKit catch-all route
[route.ts](../../OrchestrationPlatform/frontend/app/api/lattice/copilotkit/%5B%5B...path%5D%5D/route.ts)
also converges on `executeCopilotTurn`. Runtime selection and mapping live in
[execute-copilot-turn.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/execute-copilot-turn.ts)
and
[engineering-impact-runtime-routing.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts).
When the unified runtime route is enabled and endpoint/credential providers
report ready, the frontend
[engineering-impact-runtime-client.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-client.ts)
posts to `POST /api/engineering/impact-answer` on the configured API base.
Development defaults the API base to `http://localhost:5212`; otherwise it
uses `ORCHESTRATION_API_URL` or `NEXT_PUBLIC_API_URL`.

The .NET endpoint is
[EngineeringImpactController.cs](../../OrchestrationPlatform/Orchestration.API/AI/Api/EngineeringImpactController.cs).
It creates request/trace context, authorizes the investigation, and invokes
`IImpactAnswerService.AnswerAsync`. The answer service interprets and plans the
question, resolves the subject and relationship, retrieves evidence through
the PLM Brain adapters, composes the answer, and optionally narrates it.

The .NET
[PlmBrainClient.cs](../../OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainClient.cs)
calls the protected Next.js endpoints. The relationship adapter is
[PlmBrainRelationshipResolutionRetriever.cs](../../OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainRelationshipResolutionRetriever.cs);
the factual adapter is
[PlmBrainFactEvidenceRetrievers.cs](../../OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs).
The Next.js internal endpoints are
[relationship-resolution/route.ts](../../OrchestrationPlatform/frontend/app/api/internal/v1/investigations/%5BinvestigationId%5D/relationship-resolution/route.ts)
and
[fact-evidence/route.ts](../../OrchestrationPlatform/frontend/app/api/internal/v1/investigations/%5BinvestigationId%5D/fact-evidence/route.ts).
Both authorize the internal request, load the accepted investigation, and bind
the operation to the graph/snapshot revision.

`impact-evidence-service.ts` is the broader/general PLM Brain graph-impact
service. It is useful for understanding graph identity resolution and
impact-path evidence, but the bounded WC→SAP fact path described here uses
[factual-evidence-service.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts)
and its separate relationship-resolution/fact-evidence calls. Do not assume
the general graph service dynamically walks the WC→SAP facts described below.

## 2. WC→SAP business relationship and responsibility boundaries

The approved project assumption is:

> Windchill Part `OR:wt.part.WTPart:1717121` and SAP Material `MAT7893`
> represent the same product.

The catalog rule is `WC_SAP_PART_MATERIAL`, canonical relationship type
`REPRESENTS_SAME_PRODUCT`, basis `approved-project-assumption`, direction
`windchill-to-sap`, and catalog version `windchill-sap-v2`. The identifiers
remain distinct. The relationship is not an assertion that the Windchill ID
equals the SAP ID.

These are separate responsibilities:

| Responsibility | What it does | What it does not establish |
| --- | --- | --- |
| Accept the business relationship | Applies the approved project assumption. | It does not choose a specific SAP record by comparing unlike IDs. |
| Select the SAP Material record | Resolves an eligible SAP Material in the accepted snapshot using the resolver precedence below. | It does not prove that downstream movement/accounting activity was caused by the engineering change. |
| Retrieve Material facts | Reads requested registered SAP facts scoped to the resolved target ID and snapshot. | It does not re-resolve the relationship or manufacture missing facts. |
| Reason about possible business impact | Narrates supported engineering, inventory, movement, accounting, or history evidence. | It does not create new relationships, facts, outcomes, or causality. |

Earlier implementations conflated relationship presence with fact presence:
when a requested stock field was absent, the combined path could lose the
already-resolved Material. The current contract returns relationship
resolution separately; missing fact evidence can make the fact result
`no-fact`/`partial`, but must not erase the selected Material. The relationship
guide documents this boundary and the fallback-stock exception:
[windchill-sap-relationship-guide.md](../../OrchestrationPlatform/docs/windchill-sap-relationship-guide.md).

## 3. Relationship resolver and contract

### 3.1 Resolver precedence

The catalog and
[windchill-sap-material-resolver.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.ts)
implement this precedence:

1. **Explicit accepted Part→Material relationship evidence.** Evidence must
   match the supported rule/type/basis and target candidate. Accepted
   canonical pair evidence is bounded by the snapshot's `acceptedEvidenceIds`.
2. **Shared accepted subject representative.** The subject must have
   `verified` or `deterministic` confidence; both the source Part and SAP
   Material must be represented in `subject.candidateIds`. A unique eligible
   Material resolves. Multiple eligible Materials are ambiguous; lower tiers
   do not break that ambiguity.
3. **Exact supported identity fields.** Current catalog pairs include
   `esiMaterialNumber`→`materialNumber` and
   `enterpriseIdentity`→`enterpriseIdentity`.
4. **Exact shared `preferredProductId`.** This is a record-selection key, not
   a new business relationship.
5. **Approved fuzzy product identity.** The current catalog uses
   `partNumber`→`materialNumber`, minimum score `0.92`, and ambiguity window
   `0.03`.
6. **Ambiguous or unresolved.** An ambiguity is retained as ambiguity; an
   unresolved result does not prove the project-level relationship is false.

Only source-authoritative SAP targets are eligible. A backend-derived
Windchill source is eligible only when it has accepted relationship evidence
or is an accepted shared-subject representative. The resolver does not compare
Windchill and SAP native IDs across applications.

The shared-subject helper
[accepted-subject-representative.ts](../../OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/accepted-subject-representative.ts)
normalizes candidate strings (trim, NFKC, case-insensitive) and checks the
entity's canonical ID, provenance native ID, and the relevant typed Part or
Material property. Thus `subject.candidateIds` may contain canonical IDs or
native identifiers without being treated as an untyped relationship edge.

### 3.2 Steering example and history of the ID mismatch

In the recorded Steering case, the Windchill Part is
`OR:wt.part.WTPart:1717121` and the Material is `MAT7893`; their internal
canonical IDs differ. An earlier resolver compared the subject members only
with canonical entity IDs. It therefore missed a valid shared subject when
`candidateIds` contained the source-native Part and Material IDs. The fix
bridges each typed candidate to the entity's canonical/native/application
identity before returning canonical target IDs. Tests cover native subject
members and multiple-Material ambiguity.

There are two different snapshot artifacts in the repository evidence and they
must not be conflated:

- The dated downloaded export
  [steering-lattice-2026-10-23T04-55-26-968Z.json](../../OrchestrationPlatform/frontend/features/lattice-next/plm-brain/lattice-downloaded-jsons/steering-lattice-2026-10-23T04-55-26-968Z.json)
  contains Windchill change edges and SAP records, but its own relationship
  diagnostics report `confirmedCount: 0` and an unresolved
  `WC_PART_TO_SAP_MATERIAL` relationship. It is not proof of the later
  accepted Part→Material pair.
- The guide records a later local accepted-pair snapshot,
  `lattice-approved-pair-2c40db9d-b7d0-4da4-8d88-313c7e94bcb6`, in which
  `MAT7893` was selected. It also records an older snapshot,
  `lattice-01e91f4c-e411-463a-b320-7f9d65662961`, which had no accepted pair
  edge or supported identity key and remained unresolved.

This is a data precondition, not a license to infer a pair from names or
co-occurrence. Always replay against the active accepted investigation and
revision.

### 3.3 Standalone relationship result

`relationship-result-v1.ts` defines a versioned standalone resolution result:

- `contractVersion`, top-level `status`, and typed `source`.
- `relationship`: `canonicalType`, direction, catalog rule/version, and basis.
- `targets`: canonical target references with native IDs when available.
- `recordResolution`: status, method, selected canonical target IDs,
  matched fields, score (if applicable), candidate dispositions and supporting
  evidence IDs, ambiguity status, and policy version.
- `binding`: investigation ID, snapshot revision, source and ontology versions,
  authorization decision ID, request ID, and trace ID.

The fact-evidence envelope is a separate contract. It can include traversal
path, structural-edge references, stock-child IDs, per-target fact ownership,
counts, and completeness. The .NET
[WindchillSapRelationshipContextBuilder.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs)
checks that relationship results match the current investigation, subject,
catalog, target kinds, authorization, request, trace, and snapshot before
including them in context.

The answer's readable resolution explanation maps the method to precedence
levels 1–5 and exposes selected candidate IDs, ambiguity, relationship basis,
and supporting evidence IDs. It is explanation of the resolver's result, not a
second resolver.

## 4. Identifier recognition and question routing

### 4.1 Identifier forms

[QuestionInterpreter.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs)
recognizes these Windchill Part forms:

| Input form | Normalized candidate |
| --- | --- |
| `Windchill Part OR:wt.part.WTPart:1717121` | `OR:wt.part.WTPart:1717121` |
| `OR:wt.part.WTPart:1717121` | `OR:wt.part.WTPart:1717121` |
| `WTPart:1717121` | `OR:wt.part.WTPart:1717121` |

Typed/labelled IDs are parsed separately from the question's intent. A Part is
resolved against eligible Windchill Part/Part Occurrence/source-representation
entities in the authorized accepted investigation, matching canonical ID,
native ID, or registered Part properties. The type and application scope
prevent a SAP Material with a similar string from being selected as the Part.
Trailing question punctuation does not become part of the normalized ID.

The earlier bare-ID bug caused a question such as
`What supply-chain impacts exist for WTPart:1717121?` to lose the subject and
be treated as a broad generic application-summary question. The current bare
Windchill regex and `NormalizeBareWindchillPartIdentifier` normalize the
shorthand before scope planning; the focused interpreter tests cover both the
full OR form and `WTPart:` shorthand.

### 4.2 Workload categories and route choice

[QuestionWorkloadPlanner.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs)
uses registered field intent and question language to plan categories such as
`ExactStructuredFact`, `SubjectImpact`, `ExhaustiveInvestigation`,
`RelationshipExplanation`, `ApplicationInventory`, `SourcePassage`, and
`FollowUpOrClarification`. [FactFieldNeedResolver.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs)
maps explicit intents to registered field IDs and source applications.

In `ImpactAnswerService`, narrow structured requests retain their direct
deterministic formatters. Relationship-only questions do not need fact
retrieval. Broad impact/combined-domain questions about a supported Windchill
Part are routed to WC→SAP composition when the configured Part→Material
traversal applies. The change-only early return is bypassed for the combined
route so it cannot consume a question that also requests SAP evidence.

Examples:

| Question | Intended behavior |
| --- | --- |
| `What SAP Material is connected to Windchill Part OR:wt.part.WTPart:1717121?` | Resolve and explain the relationship; no broad synthesis needed. |
| `What is the blocked stock for Windchill Part OR:wt.part.WTPart:1717121?` | Resolve Material, retrieve the requested registered stock fact, answer deterministically. |
| `What change notices are connected to Windchill Part OR:wt.part.WTPart:1717121?` | Traverse existing Windchill change facts/edges and answer deterministically. |
| `What material movements are associated with SAP Material MAT7893?` | Enumerate returned registered movement facts; answer deterministically. |
| `What accounting records are associated with SAP Material MAT7893?` | Group document and line facts separately; answer deterministically. |
| `What supply-chain impacts exist for OR:wt.part.WTPart:1717121?` | Compose available WC→SAP evidence deterministically, then attempt focused narration. |
| `What change activity, inventory activity, and accounting activity are associated with WTPart:1717121?` | Avoid the change-only early return; include available sections and report missing requested evidence. |

Generic exhaustive or cross-application questions outside the focused WC→SAP
route can still use the existing bounded map/reduce/general synthesis path.
`ShouldUseMapReduce` deliberately excludes exact structured fact, source
passage, application inventory, and follow-up workloads. Do not infer that
every broad question retrieves all possible fact categories: fields and
sections depend on intent, subject, accepted snapshot contents, and the
configured traversal.

## 5. Depth-1 relationship envelope: Part → Material → stock

For the approved Steering relationship, the deterministic resolution selects
SAP Material `MAT7893`; Windchill and SAP identifiers remain distinct. The
resolved canonical Material ID becomes the target scope for registered SAP
fact retrieval.

Stock metrics are SAP-owned. Their relevant fields include the stock
measurements, plant, unit, currency, and source/snapshot metadata. The
relationship service can include stock metric children connected by accepted
Material→stock structure. A documented fallback path can also associate an
eligible SAP stock record whose native ID is prefixed by the resolved
Material's native ID plus `:`. The fallback path is limited to stock facts; it
does not imply a graph edge for movements or accounting.

Recorded Steering values include:

| Plant | Metric | Value |
| --- | --- | ---: |
| 1001 | Blocked stock | 0 EA |
| 1001 | Unrestricted stock | 10 EA |
| 1001 | Physical stock | 10 EA |
| 1001 | Inventory value | 5000 INR |
| 1001 | Quality-inspection stock | 0 EA |
| 1001 | Restricted-use stock | 0 EA |
| 1001 | Returns stock | 0 EA |
| 1001 | Stock in transfer | 0 EA |
| 1001 | Valuated quantity | 10 EA |

These examples come from an accepted investigation/fallback-snapshot record,
not a fresh SAP query. The SAP snapshot metadata identifies fallback provenance
and an earlier capture time (`2026-09-02T08:52:12.742Z` in the retained
Steering data). Preserve the distinction between an exact value in the
accepted snapshot and live current SAP state.

If a requested stock value is missing, the resolved Material remains in the
relationship result. The response can report the requested fact as
unavailable/partial without converting a missing fact into an unresolved
relationship.

## 6. Depth-2 data surfaces and historical reconstruction

“Depth-2” here means the answer path can expose more SAP-owned fact categories
than the Material identity and stock metrics. It does **not** mean every
movement or accounting record has a verified structural edge to
`MAT7893`. Stock-child traversal has explicit structural/fallback handling;
the movement/accounting facts below are available from the accepted
investigation snapshot, and their material-specific relationship is not
established by mere co-occurrence.

### 6.1 Material → stock metrics

The registry exposes nine stock metrics: blocked, unrestricted, physical,
inventory value, quality-inspection, restricted-use, returns, in-transfer,
and valuated quantity. Plant is a dimension, not a tenth metric. The source
snapshot also has units, currency, fallback/source, and captured-at metadata.
The deterministic formatter preserves plant and dimensions. Narration later
omits internal fallback/source fields, but the deterministic answer and its
provenance remain intact.

The broad composer groups returned stock facts by source stock entity and emits
only metrics actually present. It does not assume that one plant's values
apply to another plant.

### 6.2 Material → material movements

The registered movement surface includes material document, movement type,
posting date, quantity delta, inventory-value delta, unit, and currency. The
current deterministic formatter groups returned facts by material document.
The retained Steering records are:

| Material document | Movement type | Posting date | Quantity delta | Inventory-value delta |
| --- | ---: | --- | ---: | ---: |
| 4900000311 | 261 | 2016-08-25 | -1 EA | -500 INR |
| 4900000314 | 561 | 2016-08-25 | +10 EA | +5000 INR |
| 5000000200 | 101 | 2016-08-24 | +1 EA | +500 INR |

The composer calculates the displayed movement count and net deltas by
grouping/summing the returned facts. For these three records, that is 3
movements, `+10 EA`, and `+5000 INR`. These are calculations over the snapshot
facts, not a fresh SAP read.

The catalog also contains a non-causal `WC_CHANGE_TO_SAP_MOVEMENT` rule with
an affected-Part/Material path. Its existence does not prove that these three
records are linked to Change Notice 00042 or caused by it. The current
broad-composition path retrieves SAP activity context separately and adds the
issue `wc-sap-activity-link-unverified` when movement/accounting records lack
direct material relationship evidence.

### 6.3 Material → accounting documents

The retained snapshot has these three documents:

| Document | Type | Fiscal year | Ledger | Posting date | Related movement |
| --- | --- | ---: | --- | --- | --- |
| 1000000050 | WA | 2017 | 0L | 2016-08-25 | 4900000311 |
| 1000000052 | WA | 2017 | 0L | 2016-08-25 | 4900000314 |
| 5000000017 | WE | 2017 | 0L | 2016-08-24 | 5000000200 |

The document's `related-material-movement` field is an explicit
source-record association from accounting document to movement. It is not
necessarily a canonical structural edge, and it does not by itself prove a
link from the Windchill change to the posting.

### 6.4 Accounting documents → accounting lines

Accounting documents and accounting lines are separate canonical entity
kinds. The formatter groups each separately and includes registered line
fields when present: line number, G/L account, profit center, business area,
currency, quantity/unit, signed amount/currency, debit/credit indicator, and
optional production-order reference.

| Document | Line | G/L account | Profit center | Business area | D/C | Quantity | Signed amount | Production order |
| --- | --- | --- | --- | --- | --- | ---: | ---: | --- |
| 1000000050 | 000007 | 700105 | 1111010 | P010 | H | -1 EA | -500 INR | — |
| 1000000050 | 000008 | 895500 | 1111010 | P010 | S | +1 EA | +500 INR | 1000060 |
| 1000000052 | 000001 | 700105 | 1111010 | P010 | S | +10 EA | +5000 INR | — |
| 1000000052 | 000002 | 791112 | 1111010 | P010 | H | -10 EA | -5000 INR | — |
| 5000000017 | 000001 | 700105 | — | P010 | S | +1 EA | +500 INR | — |
| 5000000017 | 000002 | 191100 | — | P010 | H | -1 EA | -500 INR | — |

`S` and `H` are retained as source debit/credit indicators; the handover does
not reinterpret them beyond the recorded values. Dashes indicate no recorded
value in the cited snapshot, not an inferred zero.

The runtime calculates document and line counts by grouping returned facts. It
may also calculate a net signed-posting total by summing the line facts. That
runtime sum is distinct from the SAP history metric `net-inventory-value-delta`
and must not be presented as the same measure.

### 6.5 SAP history and reconciliation

The retained history metrics report:

| Metric | Recorded value |
| --- | --- |
| Movement count | 3 |
| Accounting-line count | 6 |
| Net quantity delta | +10 EA |
| Net inventory-value delta | +5000 INR |
| Quantity reconstruction | `+1 -1 +10 = 10` |
| Value reconstruction | `+500 -500 +5000 = 5000` |
| Quantity reconciliation | Yes |
| Value reconciliation | Yes |
| Historical reconstruction method | `running reconstruction from all accessible MATDOC rows` |

These are existing `sap.history.*` facts formatted by the history route; that
formatter does not create reconciliation values. The retained snapshot marks
the reconstruction strings as derived, while the other listed history fields
are recorded metrics. Separately, the broad composer calculates movement
totals/counts from movement records and accounting counts/totals from
accounting-line records. A matching result between those runtime aggregates
and a stored history metric is a comparison of evidence, not proof of a
Windchill-to-SAP causal chain.

### 6.6 SAP entity inventory

The recorded Steering inventory is:

| Category | Reported count |
| --- | ---: |
| Material | 1 |
| Stock Metrics | 9 |
| History Metrics | 9 |
| Material Movements | 3 |
| Accounting Documents | 3 |
| Accounting Lines | 6 |
| SAP Product Detail Entities | 9 |
| SAP Field Entities | 70 |

**Implementation limitation:** `TryFormatExistingSapEntityInventory` in
[ImpactAnswerService.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs)
returns these fixed strings. It is a bounded response, not dynamically
calculated graph inventory and not a generalized entity-inventory feature.
Do not extrapolate these Steering counts to other investigations.

## 7. Windchill engineering-change traversal

The existing accepted Windchill path is:

```text
Windchill Part representative
  -- represented-by -->
Represented Part Occurrence
  -- affected-by -->
Change Notice 00042
  -- implements -->
Change Task 1715126
```

The checked-in Steering export uses a Windchill `source-representation` for
the Part-native identifier and a `part-occurrence` as the represented target.
The actual edge directions in that export are:

| Edge type | Source → target | Meaning |
| --- | --- | --- |
| `represented-by` | Part source-representation (`OR:wt.part.WTPart:1717121`) → represented Part Occurrence | The Part representative points to its occurrence. |
| `affected-by` | Part Occurrence → Change Notice `OR:wt.change2.WTChangeOrder2:1715108` | The occurrence is affected by the notice. |
| `implements` | Change Notice → Change Task `OR:wt.change2.WTChangeActivity2:1715126` | The notice implements the task. |

The notice is Change Notice `00042`, status `Implementation`; the task number
is `00136`. The older Phase 2 guide and test fixture recorded description
`ECN for Orch Platform`. A later live evidence-sensitivity experiment supplied
an updated Change Notice description; its deterministic answer reportedly
included it. The dated checked-in export and old fixture do not contain that
updated text, so they are not evidence of its current literal wording.

### Regression: strict change filtering and identifier forms

A stricter composer filtered change facts to the selected Part's relationship
path. On the accepted snapshot, the `affected-by` edge source was represented
using the occurrence's native ID, while the composer originally compared only
with a canonical source identifier. The notice existed and its facts were
retrieved, but the path comparison rejected them; broad impact answers then
lost Change Notice 00042 and narration received incomplete engineering
evidence.

The current
[factual-evidence-service.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts)
serializes the root selected Part and each relationship endpoint in the
identifier form available to that endpoint. The .NET
`TryFormatExistingChangeTraversal` then walks `represented-by` targets into
the occurrence set, matches `affected-by` sources against that set, and
matches facts using source entity ID, source-native ID, or provenance-native
ID. The notice and task must each be uniquely connected; unrelated notices or
tasks are not included.

The retained regression evidence includes fixture tests for the three directed
edges and the Phase 2 local live result containing Notice 00042 and Task
1715126. The supplied later trace also contains the Change Notice in
deterministic output before narration failed. A post-fix live replay against
the same accepted snapshot is not separately included as a checked-in trace;
the older recorded live validation should therefore be described as recorded
local evidence, not a fresh verification in this task.

## 8. Deterministic WC→SAP impact composition

### 8.1 Why the focused route exists

Before Phase 3, narrow stock/material questions could work while broad impact
questions entered generic application coverage/map-reduce synthesis. This
allowed a large context to omit exact evidence under the prompt budget, return
generic narratives, or time out. A change-only early return could also answer
a combined change/inventory/accounting question before SAP retrieval.

Phase 3 added a deterministic composer for qualifying broad Windchill Part
impact questions. It reuses existing bounded Windchill change facts and the
existing Part→Material fact traversal. It does not add relationship
resolution, validation, graph expansion, or another retrieval service.

### 8.2 Conditions and sections

The broad route requires a supported resolved Windchill Part/Part Occurrence
or accepted Part source-representation and broad impact/combined-domain
intent. A single change-only question remains on the narrow change route.
The combination of change, supply-chain, financial, or historical intent
prevents the narrow early return from consuming a combined question.

When present, the deterministic summary assembles:

1. **Engineering Change** — notice number, status, description, connected
   task, and its selected accepted traversal.
2. **SAP Material** — resolved Material native ID.
3. **Inventory Position** — available stock metrics by plant with dimensions.
4. **Movement Activity** — count, documents, and runtime-summed quantity/value
   deltas.
5. **Accounting Activity** — document/line counts, selected G/L accounts,
   production-order references, and a runtime-summed signed posting amount
   where available.
6. **Historical Impact** — stored history/reconstruction/reconciliation
   fields.
7. **Relationship Resolution Details** — a structured result property with
   method, precedence, candidates, ambiguity, basis, and supporting evidence.

The composer omits categories for which no facts were returned. If the
question explicitly requests a category that is missing, it adds
`wc-sap-requested-activity-evidence-missing` and marks completeness partial.
If movement/accounting records are included without a direct material
relationship path, it adds `wc-sap-activity-link-unverified` and describes
those records as investigation-snapshot context. An unavailable SAP result
does not discard available Change Notice facts or a resolved Material.

The broad route returns before generic map/reduce. Narrow relationship,
stock, movement, accounting, history, and change questions continue to use
their established deterministic formatters. The exact sections vary with
intent and snapshot facts; the existence of this route is not a guarantee that
every request contains every section.

### 8.3 Evidence and citations

The composer selects `EngineeringFactEvidence` objects used in the visible
summary. It builds source references from the included facts' evidence IDs,
citation IDs, authorization binding, source application, native/source entity
ID, authority, provider, and observed time. It returns citation-eligible fact
assertions separately. The later narration call is not permitted to replace
these fields.

## 9. Phase 4: focused LLM impact interpretation

### 9.1 Responsibilities and flow

The architecture is:

```text
Deterministic facts
  → deterministic evidence sections and citations
  → narration-only projection of selected facts
  → one existing model-gateway call
  → parse answer-v2 summary
  → append "Impact Interpretation"
```

The model may explain engineering/operational significance and connect facts
only when the supplied relationship context supports the connection. It must
distinguish recorded activity from proposed considerations. It is not
responsible for selecting SAP Materials, inventing relationships, or
asserting that Change Notice → movement → accounting is a proven causal chain.

### 9.2 Source-controlled prompt

The prompt ID/version is `wc-sap-impact-narration/v1`, embedded as resources by
[Lattice.AI.Runtime.csproj](../../OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj)
and loaded by
[SourceControlledPromptCatalog.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/SourceControlledPromptCatalog.cs).
Its resources are:

- [manifest.json](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/manifest.json):
  declares `answer-v2` and the three required prompt sections.
- [system-policy.md](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/system-policy.md):
  evidence-only, untrusted-context, no invention, JSON-only policy.
- [domain-guidance.md](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/domain-guidance.md):
  preserve exact values and meanings; labels do not establish relationships;
  deterministic facts/citations remain authoritative.
- [impact-task.md](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/impact-task.md):
  explain supplied activity concisely, do not repeat every raw field, distinguish
  snapshot context from directly linked evidence, and return narrative only in
  the schema's `summary`.

The parser returns an `AnswerCandidate`; the implementation adopts only
`candidate.Summary` and appends it under `Impact Interpretation`. It does not
adopt model-produced fact, impact, citation, or source arrays.

### 9.3 Prompt projection and budget history

An earlier broad narration prompt was recorded at approximately **24,557
estimated tokens**, above the then-configured **20,000-token** limit. That was
a preflight prompt-budget failure, before provider invocation. Broad answer
limits were intentionally left unchanged; narration received its own
`WindchillSapNarrationMaxPromptTokens` setting, default **40,000**, capped at
40,000. The model's separate `MaxInputTokens - MaxOutputTokens` allowance
remains an independent hard limit.

The narration context is now projected from the already selected facts rather
than serializing the larger context package. The model-facing payload includes
question, exact business values, display/field labels, source application,
canonical kind, relevant entity/native ID, role, dimensions, unit/currency,
and observation/capture dates. It excludes claims/sources, application
participation, source passages, omissions, relationship mappings/traversals,
relationship result envelopes, evidence/citation IDs, authorization and
transformation metadata. Stock-only metadata fields such as source, fallback
marker, snapshot-captured time, and record kind are also filtered from the
narration projection. The full deterministic result retains its exact facts,
source references, citations, and fallback provenance.

Relationship context is compact: status, basis, source/target identities, and
whether supporting evidence is available. If only the approved project
assumption supports resolution, the prompt is instructed not to misrepresent
it as source-verified relationship evidence.

### 9.4 Actual Azure OpenAI failure

The supplied live API trace for the updated broad question established:

| Check | Trace evidence |
| --- | --- |
| Was focused narration attempted? | Yes. `prompt.assembled` was `ready`, followed by `model.invocation.started` for `wc-sap-impact-narration`. |
| Provider/deployment | Azure OpenAI; deployment `gpt-4o-mini`. |
| Credential path | Development API-key path (`DevelopmentApiKey`). No key or endpoint value is reproduced here. |
| Prompt budget | Approximately 5,352 estimated input tokens. It passed the dedicated 40,000 narration limit and the model input allowance preflight; otherwise the call would have been marked not-sent. |
| Provider reached? | Yes. The configured Azure endpoint returned HTTP 401 to the provider request. |
| Model response received? | No. The invocation failed before a successful `model.response`; there was no model output to parse. |
| Failure classification | `HttpRequestException` with HTTP 401, traced as `MODEL_PROVIDER_FAILED`; answer issue diagnostic `narration-provider-failed`. |
| User-visible result | The deterministic answer was retained and returned partial with `wc-sap-narration-unavailable`; the API can still return HTTP 200 because the answer disposition is `Answer`. |

The Azure diagnostic supplied with the investigation was “Access denied due
to invalid subscription key or wrong API endpoint.” This establishes the
authentication/endpoint class of failure, but HTTP 401 alone cannot distinguish
an invalid/expired key from an endpoint/key mismatch. The independent
PowerShell/`curl` reproduction was requested, but no raw reproducible output
was found in the repository artifacts or retained session evidence available
for this handover. Treat the independent reproduction as **reported but
unverified**. Do not put an API key in command history, logs, or this document.

Relevant safe configuration names are `AZURE_OPENAI_ENDPOINT`,
`AZURE_OPENAI_DEPLOYMENT`, and `AZURE_OPENAI_API_KEY`, with model options also
under `AiRuntime:Endpoint`, `AiRuntime:DeploymentName`, token allowances, and
timeout. In Development, the API can read the supported Azure settings from
`frontend/.env` when not already supplied by configuration; outside
Development, the gateway uses `DefaultAzureCredential` rather than the
development API-key path. The current source is in
[DevelopmentAzureSettingsConfiguration.cs](../../OrchestrationPlatform/Orchestration.API/AI/Configuration/DevelopmentAzureSettingsConfiguration.cs),
[AiRuntimeOptions.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AiRuntimeOptions.cs),
[AiRuntimeServiceCollectionExtensions.cs](../../OrchestrationPlatform/Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs),
and
[AzureOpenAiModelGateway.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AzureOpenAiModelGateway.cs).

**Actual cause and status:** the narration implementation and gateway were
invoked, and prompt size was within budget. The configured Development Azure
credential/endpoint combination was rejected with HTTP 401. No repository
code change can make an invalid credential valid. The available evidence does
not identify which Azure setting is wrong, and no corrected credential or
endpoint was verified in this documentation task. A credential value exposed
in earlier diagnostics should be revoked/rotated; never reproduce it.

### 9.5 Fallback and diagnostic meanings

`NarrateBroadWindchillSapImpactAsync` keeps the deterministic answer when
narration is unavailable, adds `wc-sap-narration-unavailable`, sets
completeness to `partial`, and emits correlated trace events. It does not
retry via map/reduce or perform extra retrieval. Caller cancellation is
handled separately and propagates.

| Diagnostic | Meaning |
| --- | --- |
| `narration-context-unavailable` | No usable compiled context or deterministic summary. |
| `narration-prompt-assembly-failed` | Prompt resource/assembly failed before invocation. |
| `narration-prompt-exceeds-configured-budget` | Preflight exceeded narration or model input allowance; provider not called. |
| `narration-provider-timeout` | Provider call timed out. |
| `narration-provider-failed` | Provider/gateway exception; current observed case is HTTP 401. |
| `narration-response-correlation-mismatch` | Returned model response did not match request context. |
| `narration-output-invalid` | Model response could not be parsed as the expected answer schema. |

The safe user-facing issue retains the generic issue code and diagnostic
category. Server traces may include exception type and HTTP status, but not raw
provider messages, prompts, model output, or credential values.

## 10. Conditional impact reasoning and causality

The evidence model must keep these categories distinct:

1. Explicit structural relationships in the accepted graph.
2. Approved project-level business relationships, such as Part→Material.
3. Source-record associations, such as an accounting document's recorded
   related movement number.
4. Investigation-level co-occurrence of records.
5. Conditional impact relevance supported by the engineering description or
   other supplied evidence.
6. Verified causality, which requires evidence not established merely by a
   matching date, description, or snapshot membership.

The narration prompt permits explanatory, conditional language only when
supported by selected evidence. For example, an engineering description that
mentions MRP, procurement, inventory disposition, manufacturing movement, or
valuation may make those topics relevant to discuss. That does not establish
that a movement occurred because of the change, that a procurement action was
taken, or that accounting activity is causally downstream.

The current project has no general cross-system causal reasoning engine. The
`WC_CHANGE_TO_SAP_MOVEMENT` catalog rule is marked `non-causal`, and the
current composer explicitly marks movement/accounting material linkage
unverified when there is no direct accepted path. No later posting date or
co-occurrence should be narrated as proof of causation.

## 11. Change Notice description evidence-sensitivity experiment

The original Steering description, as quoted in the Phase 2 guide and fixture,
was `ECN for Orch Platform`; the initial engineering context described a
lower-cost steering alternative and review of engineering compliance,
material/configuration compatibility, manufacturing, and inventory.

The later controlled update reportedly added explicit references to:

- Windchill Part `OR:wt.part.WTPart:1717121`, SAP Material `MAT7893`, and
  Plant `1001`.
- Material planning, procurement, and MRP.
- Inventory disposition and manufacturing movements.
- Accounting, valuation, and supply-chain continuity.

The recorded run says the updated description appeared in deterministic
evidence, the existing relationship still resolved to `MAT7893`, and the
Plant 1001 stock facts remained available. At least one such run returned
`narration-provider-failed` due to the Azure 401. Therefore the experiment
shows evidence sensitivity at the deterministic retrieval/composition layer;
it does **not** establish that the LLM successfully interpreted the new
description or proved conditional reasoning. Any other narrated answers must
be evaluated against their specific trace, snapshot, and supplied facts.

The checked-in downloaded Steering export and older fixture still contain
older text. They must not be quoted as the updated Change Notice description.
The exact full updated description is not preserved in the inspected
repository artifacts, so this handover records its themes rather than
inventing a verbatim string.

## 12. Chronological debugging and regression history

| Issue | Root cause/evidence | Correction and verification | Current status / limitation |
| --- | --- | --- | --- |
| Part→Material initially unresolved | Resolver expected canonical IDs while accepted subject candidates could be Windchill/SAP native IDs. Older snapshot also lacked an accepted pair edge or supported identity key. | Added typed canonical/native/application-property matching for verified/deterministic subject representatives. Resolver tests cover native IDs, accepted pair precedence, and ambiguity; local accepted-pair replay returned `MAT7893`. | Implemented. Resolution still requires evidence/candidate membership in the active accepted snapshot; the older snapshot remains unresolved. |
| Project assumption confused with record selection | The approved business relationship and the specific SAP Material record were conflated. | Versioned `windchill-sap-v2` rule separates `REPRESENTS_SAME_PRODUCT`/basis from resolver tiers and target-scoped fact retrieval. | Implemented. No cross-application native-ID equality. |
| Shared-subject candidate mismatch | Candidate membership was not reconciled against typed entities and canonical IDs. | `acceptedSubjectIncludesEntity` maps candidates to canonical/native and relevant Part/Material properties. Tests prove unique resolution and multi-Material ambiguity. | Implemented; depends on accepted subject confidence and correct candidates. |
| Relationship disappeared with missing fact | Older combined behavior coupled a resolved relationship to presence of a requested fact. | Standalone resolution result is retained; fact result can be `no-fact`/`partial` independently. Recorded local replay kept `MAT7893` resolved when unrestricted stock was absent. | Implemented. Results vary by snapshot; absence of a fact remains visible. |
| Broad question entered generic synthesis | Broad Part-impact questions previously used map/reduce; prompt-budget omissions, generic narratives, and timeouts could hide exact evidence. | Phase 3 composes existing change and SAP facts deterministically before generic synthesis; recorded broad local answers included `MAT7893`. | Implemented for the focused WC→SAP predicate. Other broad topics remain on generic routes. |
| Combined question returned from change-only path | A change-only early return could consume a question that also asked for SAP activity. | Broad composition bypasses that early return and retains change facts while continuing the SAP traversal. Focused composition tests were recorded. | Implemented; only qualifying supported Part questions use this route. |
| Bare `WTPart:` not recognized | Identifier extraction did not normalize the shorthand, so the subject could be missing and broad intent could route generically. | `QuestionInterpreter` recognizes and normalizes `WTPart:<id>`; test cases cover `OR:` and shorthand forms, including final question punctuation. | Implemented. Separate live shorthand replay was not found; exact OR-form requests were live-tested. |
| Question punctuation parsing | Historical debugging notes report punctuation/identifier parsing regressions. Current regexes define identifier boundaries and normalize before scope planning. | Current focused interpreter tests cover punctuated full and shorthand questions. The exact original failing input/commit was not recovered in this handover. | Current behavior is test-covered; exact historical trigger is **unverified**. |
| Change Notice disappeared after stricter filtering | The accepted path used an occurrence endpoint in a different identifier form from the composer's canonical-only comparison. | Current frontend traversal serializes endpoints; .NET matching considers canonical/source-native/provenance-native IDs. Fixture and recorded Phase 2 live output contain Notice 00042 and Task 1715126. | Fix is present. A same-snapshot post-fix trace was not available as a repository artifact. |
| SAP movement/accounting attribution overstated | Snapshot co-occurrence and document-to-movement references do not provide a direct Material or causal relationship. | Broad composer adds `wc-sap-activity-link-unverified`; prompt calls unlinked activity investigation context. | Records can be enumerated, but direct MAT7893/change association remains incomplete. |
| SAP entity inventory described as graph inventory | Counts are literal fixed strings in the formatter. | Kept a bounded fixed list rather than adding graph crawling. | Fixed Steering counts only; not dynamic/generalized. |
| Narration prompt exceeded earlier cap | Earlier context assembled about 24,557 estimated tokens against a 20,000-token cap, before provider invocation. | Added a narration-specific cap (default 40,000) and narration-only context projection. `ImpactAnswerService` retains the model input allowance check. | Current request estimate was 5,352 and passed preflight. |
| Narration provider returned HTTP 401 | Live trace shows Azure OpenAI `gpt-4o-mini`, Development API-key path, provider HTTP 401, no successful model response. | No code change can repair a rejected Azure credential/endpoint. Correct configuration and a successful live replay are still required. Independent PowerShell/curl reproduction is not independently verified here. | Current live narration remains failing; deterministic evidence is retained as partial. |
| Stale API process/DLL confused local validation | Earlier debugging history reports source changes being tested against a process that had not loaded the rebuilt API binary. The current 401 trace proves the focused narration path ran but does not independently prove the loaded DLL hash. | Rebuild/restart and verify the serving PID, port, process start time, and output DLL timestamp before live replay. | Treat as a separate operational hazard, not the cause of the observed 401. |
| Generic broad route omissions/timeouts | Generic map/reduce had broad application coverage and prompt-budget omissions; one recorded report showed 23 candidates omitted from synthesis. | Focused WC→SAP route bypasses map/reduce and preserves deterministic evidence. | Generic route limitations remain outside this envelope. |
| Earlier source-search timeout | A separate Windchill source-search timeout was reported. It is distinct from the snapshot-backed WC→SAP fact route and Azure narration 401. | Not investigated as part of this documentation-only WC→SAP handover. | Do not treat it as evidence of a relationship, retrieval, or narration defect. |

Confirmed failures are separated above from unverified hypotheses. In
particular, the HTTP 401 confirms provider authentication/endpoint rejection;
it does not establish whether the key itself, endpoint, or their pairing is
incorrect.

## 13. Current capability status

“Live verified” below means that a recorded local frontend/API replay exists.
It does not mean production validation or a fresh run for this handover.

| Capability | Status | Tested / recorded live evidence | Key files | Remaining gap |
| --- | --- | --- | --- | --- |
| WC→SAP relationship resolution | **Implemented and live-verified** | Resolver and contract tests; recorded accepted-pair replay returned `MAT7893`. | Resolver, catalog, relationship route, adapter. | Active snapshot must contain accepted relationship/representatives or another permitted identity key. |
| Shared-subject representative pairing | **Implemented and live-verified** | Tests cover native IDs, unique targets, and ambiguous multiple targets; accepted-pair local run. | `accepted-subject-representative.ts`, resolver, factual service. | Name/co-occurrence alone is not enough; accepted subject confidence/candidates matter. |
| Stock retrieval | **Implemented and live-verified** | Recorded blocked/unrestricted and Plant/unit results; active snapshot can differ (one later accepted-pair replay lacked unrestricted stock). | Fact registry, factual service, resolver, `ImpactAnswerService`. | Snapshot/fallback provenance must not be presented as fresh SAP. |
| Movement retrieval | **Implemented and live-verified** | Phase 2 report lists all three records and fields; deterministic formatter/tests. | Interpreter, registry, `ImpactAnswerService`. | Returned snapshot records are not thereby proven directly associated with MAT7893 or the change. |
| Accounting retrieval | **Implemented and live-verified** | Phase 2 report records three documents/six lines; deterministic formatter/tests. | Interpreter, registry, `ImpactAnswerService`. | Doc→movement field association exists, but material/change causality is not established. |
| History/reconciliation | **Implemented and live-verified** | Phase 2 report and retained Steering values; direct history formatter/tests. | `ImpactAnswerService`, field registry, snapshot facts. | Values describe the historical source snapshot, not current live SAP. |
| SAP entity inventory | **Implemented and live-verified** | Recorded fixed Steering result. | `ImpactAnswerService.TryFormatExistingSapEntityInventory`. | Counts are hard-coded; no generalized dynamic inventory. |
| Windchill Change Notice traversal | **Implemented and live-verified** | Recorded Notice 00042/Task 1715126; fixture covers directed edges. | `factual-evidence-service.ts`, projection, composer. | Latest exact accepted-snapshot post-fix trace is not retained as a separate artifact. |
| Identifier recognition | **Implemented and test-verified** | Focused tests cover OR and `WTPart:`; live exact OR questions recorded. | `QuestionInterpreter.cs`, `QuestionInterpreterTests.cs`. | No separate live replay of the shorthand was found. |
| Broad deterministic WC→SAP composition | **Implemented and live-verified** | Phase 2 local broad answer; latest trace retains deterministic evidence before narration failure. | `ImpactAnswerService.cs`. | Missing categories and unlinked movement/accounting evidence remain partial/unverified. |
| LLM narration | **Partially implemented** | Runtime tests cover success/fallback; latest live trace attempts Azure and fails HTTP 401. | `ImpactAnswerService.cs`, prompts, gateway/config. | Fix/rotate Azure credentials or endpoint pairing and obtain a successful live response. |
| Conditional impact interpretation | **Partially implemented** | Prompt supports evidence-grounded explanation; updated description appeared in deterministic evidence. | Narration prompt, `PromptAssembler`, `ImpactAnswerService`. | Latest updated-description run failed before response; successful conditional narration is unverified. |
| Cross-system causal reasoning | **Proposed / not implemented** | No verified causal engine or causal evidence chain. | Catalog contains a non-causal movement rule only. | Do not claim causality from co-occurrence or dates. |
| WC→Codebeamer relationship envelope | **Proposed / not implemented** | Phase 2 report explicitly excludes it. | No approved WC→Codebeamer relationship implementation in this envelope. | Requires an approved relationship/evidence scope before implementation. |
| WC→Configit relationship envelope | **Proposed / not implemented** | Phase 2 report explicitly excludes it. | No approved WC→Configit relationship implementation in this envelope. | Same. |
| API binary freshness for the last trace | **Unverified** | Trace shows the focused narration branch; no binary hash/PID record was supplied. | API runtime/build outputs. | Verify serving process and loaded output after rebuild. |

## 14. Developer file map

### .NET interpretation, orchestration, context, and narration

| File | Responsibility and key methods | Inputs → outputs / dependencies | Caveat |
| --- | --- | --- | --- |
| [QuestionInterpreter.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs) | `Interpret`; `NormalizeBareWindchillPartIdentifier`. | Request question + request context → typed identifier, intent, requested fields/apps, workload plan. Uses `FactFieldNeedResolver` and `QuestionWorkloadPlanner`. | Regex intent detection is bounded; do not assume arbitrary phrasing maps to every category. |
| [QuestionWorkloadPlanner.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs) | `Plan`, `BuildPlan`. | Question/interpretation + field registry → category/field/application workload. | Generic map/reduce remains for eligible broad workloads outside the focused Part route. |
| [FactFieldNeedResolver.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs) | `ResolveApplications`, `ResolveFieldIds`; field registry. | User intent → registered source/field IDs. | Unknown or unregistered fields are not evidence requests. |
| [ImpactAnswerService.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs) | `AnswerAsync`; `TryFormatBroadWindchillSapImpactSummary`; deterministic stock/change/movement/accounting/history/inventory formatters; `NarrateBroadWindchillSapImpactAsync`; `ShouldUseMapReduce`. | Authorized request, interpretation, scope, retrievers, context compiler, catalog, model gateway → deterministic `ImpactAnswerResult` plus optional narrative. | This is the main route/composition implementation. Fixed entity counts and missing activity sections are explicit limitations. |
| [WindchillSapRelationshipContextBuilder.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs) | `Build`; `ValidateRelationshipResolution`; `ValidateRelationshipResult`. | Workload/context relationship contracts → validated relationship context. | Context validation binds catalog, request, auth, subject, and snapshot; it is not a relationship re-resolver. |
| [PlmBrainRelationshipResolutionRetriever.cs](../../OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainRelationshipResolutionRetriever.cs) | `ResolveAsync`. | .NET relationship query → protected PLM Brain result; validates request/snapshot/target scope. | Propagates safe unavailable reasons; does not decide the Material itself. |
| [PlmBrainFactEvidenceRetrievers.cs](../../OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs) | `PlmBrainFactEvidenceRetriever.RetrieveAsync`, `ValidateBinding`; application context retriever. | Fact query → bound facts and source evidence. | Enforces binding equality; no cross-system relationship inference. |
| [PlmBrainClient.cs](../../OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainClient.cs) | `ResolveRelationshipAsync`, `RetrieveFactEvidenceAsync`, `RetrieveApplicationContextAsync`, protected `PostAsync`. | .NET request/authorization/trace → internal Next.js API calls. | Base address/credential configuration must target the running frontend service. |
| [PromptAssembler.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs) | `AssembleNarration`; `IsNarrationMetadataField`. | Request, selected context, source-controlled prompt, model config → `ModelRequest` and token estimate. | Projection is narration-only; deterministic facts and citations are not removed from the answer. |
| [SourceControlledPromptCatalog.cs](../../OrchestrationPlatform/Lattice.AI.Runtime/Prompts/SourceControlledPromptCatalog.cs) | `GetRequired`. | Prompt ID/version → embedded prompt bundle. | Missing or mismatched embedded resources fail prompt assembly. |
| [AiRuntimeOptions.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AiRuntimeOptions.cs) | Configuration validation and token limits. | `AiRuntime` options → validated provider/model configuration. | A valid option shape does not prove Azure credentials work. |
| [AzureOpenAiModelGateway.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AzureOpenAiModelGateway.cs) | Azure chat client creation and `GenerateAsync`. | `ModelRequest` → provider response or exception. | Development uses `AZURE_OPENAI_API_KEY` when present; otherwise the gateway uses `DefaultAzureCredential`. |
| [EngineeringImpactController.cs](../../OrchestrationPlatform/Orchestration.API/AI/Api/EngineeringImpactController.cs) | `POST /api/engineering/impact-answer`. | DTO + bearer-authenticated request → answer result/status. | A deterministic `Answer` with partial completeness can still be HTTP 200. |
| [ImpactAnswerRequestDto.cs](../../OrchestrationPlatform/Orchestration.API/AI/Api/ImpactAnswerRequestDto.cs) | Request contract. | Investigation ID, question, optional conversation/turn state → .NET request. | Investigation and question are bounded by contract length limits. |

### Frontend evidence and Copilot routing

| File | Responsibility and key methods | Inputs → outputs / dependencies | Caveat |
| --- | --- | --- | --- |
| [factual-evidence-service.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts) | `createFactualEvidenceService`; `resolveRelationship`; `retrieveFacts`; bounded traversal helpers. | Accepted snapshot + plan + auth/binding → relationship result or exact fact evidence. | Fact retrieval consumes pre-resolved target IDs; change path traverses existing canonical edges. |
| [structured-fact-projection.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.ts) | `projectStructuredFacts`, change-attribute projection. | Accepted snapshot → registered `GenericFactV1` values with source fields/evidence/citations. | Only uniquely registered source-field mappings become structured facts. |
| [windchill-sap-material-resolver.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.ts) | `resolveWindchillSapMaterial`. | Typed Windchill source, SAP candidates, accepted relationship/subject evidence, catalog config → resolution/candidates/ambiguity. | Resolver is bounded to configured kinds/fields and source-authoritative SAP targets. |
| [accepted-subject-representative.ts](../../OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/accepted-subject-representative.ts) | `acceptedSubjectIncludesEntity`. | Subject candidate IDs + typed entity → membership boolean. | Membership is not a general relationship edge. |
| [impact-evidence-service.ts](../../OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/impact-evidence-service.ts) | General graph impact evidence and entity resolution. | Investigation graph + requested scope → impact evidence/paths. | Broader graph service, not the bounded WC→SAP fact retriever described above. |
| [windchill-sap-relationship-catalog.json](../../OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json) | Versioned relationship rules and resolution config. | Rule ID → approved types, kinds, fields, precedence, scoring thresholds. | Catalog rule existence alone does not mean a path is present in a specific snapshot or executed by this answer route. |
| [engineering-impact-runtime-client.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-client.ts) | `EngineeringImpactRuntimeClient.answer`, runtime response parsing/citation mapping. | Frontend question/turn/trace → .NET endpoint call/result. | A 401 from the API is translated to a runtime credential-rejected result; Azure narration 401 is inside a successful API response with partial completeness. |
| [engineering-impact-runtime-routing.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts) | `routeEngineeringImpactAnswer`, `mapEngineeringImpactRuntimeCall`. | Readiness/config + result → legacy/runtime/blocked route and Copilot answer presentation. | Routing credentials are distinct from the Azure model credential used inside the API. |
| [execute-copilot-turn.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/execute-copilot-turn.ts) | `executeCopilotTurn`, `executeCopilotTurnCore`. | UI turn + snapshot/thread state → route, call, and persisted answer. | Validates snapshot/thread revision and persists the answer independently of model-provider success. |
| [impact-evidence-authorization.ts](../../OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/impact-evidence-authorization.ts) | Internal service authorization. | Internal request headers/config → authorized evidence operation. | Internal evidence authorization is separate from user-facing runtime auth. |

### Tests, contracts, snapshots, and recorded reports

| File | What it covers / caveat |
| --- | --- |
| [ImpactAnswerServiceTests.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs) | Narrow routes, broad composition, narration success/failure, budget, cancellation, and deterministic evidence retention. |
| [QuestionInterpreterTests.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionInterpreterTests.cs) | Explicit/bare Windchill identifiers, `WTPart:` normalization, and cross-domain intent. |
| [WindchillSapRelationshipContextBuilderTests.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillSapRelationshipContextBuilderTests.cs) | Relationship result/binding context. |
| [PromptGovernanceTests.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptGovernanceTests.cs) and [PromptAssemblerTests.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs) | Embedded prompt governance and prompt assembly. |
| [ModelConfigurationTests.cs](../../OrchestrationPlatform/Lattice.AI.Runtime.Tests/Generation/ModelConfigurationTests.cs) | Model and narration token-limit mapping/validation. |
| [windchill-sap-material-resolver.test.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts) | Resolver precedence, accepted evidence, shared subject, fuzzy threshold/ambiguity, and distinct IDs. |
| [structured-fact-projection.test.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts) | Structured evidence projection, native subject IDs, Windchill change facts/edges. |
| [approved-windchill-sap-pair-publication.test.ts](../../OrchestrationPlatform/frontend/features/lattice-next/tests/approved-windchill-sap-pair-publication.test.ts) | Approved pair publication fixture. A fixture is not itself a live snapshot. |
| [relationship-result-v1.test.ts](../../OrchestrationPlatform/frontend/features/lattice-next/contracts/relationship-result-v1.test.ts) | Result-envelope contract. |
| [engineering-impact-runtime-routing.test.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts) and [engineering-impact-runtime-client.test.ts](../../OrchestrationPlatform/frontend/features/lattice-next/copilot/tests/engineering-impact-runtime-client.test.ts) | Runtime routing, parsing, and answer mapping. |
| [2026-12-10-wc-sap-envelope-phase-2.md](../../docs/superpowers/reports/2026-12-10-wc-sap-envelope-phase-2.md) | Historical Phase 2 live report and bounded traversal counts. |
| [2026-12-10-wc-sap-impact-summary-design.md](../../docs/superpowers/specs/2026-12-10-wc-sap-impact-summary-design.md) | Phase 3 deterministic composition design. |
| [2026-12-10-wc-sap-impact-analysis-narration-design.md](../../docs/superpowers/specs/2026-12-10-wc-sap-impact-analysis-narration-design.md) | Phase 4 focused narration design. |
| [2026-12-10-wc-sap-narration-budget.md](../../OrchestrationPlatform/docs/superpowers/plans/2026-12-10-wc-sap-narration-budget.md) | Narration-only budget implementation plan; historical plan, not current runtime evidence. |
| [2026-12-10-wc-sap-narration-grounding-design.md](../../OrchestrationPlatform/docs/superpowers/specs/2026-12-10-wc-sap-narration-grounding-design.md) | Narration-only projection and evidence-gap design. |

## 15. Testing and verification guide

The commands below are suggested developer checks, not tests run for this
handover. Run from the indicated directory and use the accepted local
investigation/snapshot revision; fixture-only tests do not verify that active
snapshot.

### .NET build and focused tests

From `OrchestrationPlatform`:

```powershell
dotnet build .\Orchestration.API\Orchestration.API.csproj

dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj `
  --no-restore `
  --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~QuestionInterpreterTests"

dotnet test .\Orchestration.API.Tests\Orchestration.API.Tests.csproj `
  --no-restore `
  --filter "FullyQualifiedName~ImpactAnswer"
```

For a broad build, use `dotnet build .\OrchestrationPlatform.slnx`. Focused
tests are more useful first when checking this path.

### Frontend tests and checks

From `OrchestrationPlatform\frontend`:

```powershell
npm run test -- features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts
npm run test -- features/lattice-next/copilot/tests/engineering-impact-runtime-client.test.ts features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts
npx tsc --noEmit
npm run build
```

`package.json` has no dedicated `typecheck` script; `npx tsc --noEmit` is the
recorded type-check command. Historical `npx tsc --noEmit` output reported
seven diagnostics in unchanged files, and the recorded frontend build was
blocked by them. See Known limitations.

### Local API, snapshot, and live Copilot replay

From `OrchestrationPlatform`:

```powershell
dotnet run --project .\Orchestration.API\Orchestration.API.csproj --launch-profile http
Invoke-RestMethod http://localhost:5212/health/ready
```

The API health endpoint checks authorization-provider availability and model
option validation. It does **not** make a model request and therefore does
not prove that the Azure key/identity, endpoint, or deployment is accepted.
For local frontend replay, from `OrchestrationPlatform\frontend`:

```powershell
npm run dev
```

Use the live Lattice Copilot UI with the active investigation and accepted
snapshot revision. The investigation API route is
`POST /api/lattice/investigations/{investigationId}/copilot`; the backend
answer route is `POST /api/engineering/impact-answer` and requires its runtime
authorization. Prefer replay through the UI rather than copying bearer tokens
or Azure keys into shell history.

Suggested WC→SAP regressions:

1. `What SAP Material is connected to Windchill Part OR:wt.part.WTPart:1717121?`
2. `What is the blocked stock for Windchill Part OR:wt.part.WTPart:1717121?`
3. `What is the unrestricted stock for Windchill Part OR:wt.part.WTPart:1717121?`
4. `What change notices are connected to Windchill Part OR:wt.part.WTPart:1717121?`
5. `What material movements are associated with SAP Material MAT7893?`
6. `What accounting records are associated with SAP Material MAT7893?`
7. `What historical inventory activity exists for MAT7893?`
8. `What supply-chain impacts exist for OR:wt.part.WTPart:1717121?`
9. `What inventory impacts exist for OR:wt.part.WTPart:1717121?`
10. `What engineering and supply-chain impacts exist for OR:wt.part.WTPart:1717121?`
11. `What change activity, inventory activity, and accounting activity are associated with WTPart:1717121?`

For every run record investigation ID, accepted snapshot revision, serving API
PID/start time, route source, request/trace ID, relationship method/target,
requested/retrieved fields, deterministic issue codes, prompt ID/version,
estimated token count, model invocation outcome, and UI result. Do not log
credential values or raw secrets.

### Binary freshness and safe Azure checks

Stale API processes have previously made new source code appear inactive.
After a build, confirm the listener PID on port 5212, its start time, and the
`Orchestration.API.dll` output path/last-write time; ensure the serving process
was started after that build. Do not stop a process by name: identify the
specific listener PID and verify it before terminating/restarting it.

For Azure checks:

- Confirm only whether `AZURE_OPENAI_ENDPOINT`, `AZURE_OPENAI_DEPLOYMENT`,
  and the configured credential source are present; do not print their
  values.
- Confirm the deployment name belongs to the configured endpoint/resource and
  the key/identity is authorized for that resource.
- In Development, verify which credential path the running process selected
  (`DevelopmentApiKey` versus `DefaultAzureCredential`) from the safe log
  message. Do not paste the key or raw environment dump.
- Use a secure secret store or protected environment injection. Avoid passing
  API keys as command-line arguments or including them in shell history.
- Correlate a live request's `prompt.assembled`, `model.invocation.started`,
  `model.invocation.failed`/`model.response`, and final answer events. A
  successful `/health/ready` alone is not an Azure authentication check.

### Interpreting levels of verification

| Evidence type | Establishes | Does not establish |
| --- | --- | --- |
| Synthetic fixture test | Resolver/formatter behavior for the fixture's exact records and bindings. | Active accepted-snapshot contents or live provider configuration. |
| Repository implementation | Current code path and contracts. | That a running process loaded the current DLL or that credentials are accepted. |
| Local API test (`WebApplicationFactory`) | Route/adapters against test doubles and fixture responses. | Real frontend, accepted snapshot, or Azure provider behavior. |
| Accepted-snapshot API replay | Behavior for that investigation/revision and its real snapshot contents. | Fresh live source-system state or production deployment behavior. |
| Live Copilot UI replay | End-to-end routing, persistence, API, snapshot, rendering, and cited response for that run. | General correctness for other snapshots or a causal relationship not in evidence. |

### Recorded historical test/live results

The Phase 2 guide recorded 115 passing `ImpactAnswerServiceTests`, two
WebApplicationFactory route tests, 86 frontend tests across five focused
files, then 20 runtime-client tests and 14 broad-answer tests. It also
recorded successful API rebuild/local frontend checks and live local results
for Material resolution, stock, inventory, and broad impact.

The same guide reported earlier broader runs of 515 passed/5 failed out of
520 .NET tests and 534 passed/27 failed/2 skipped across 111 frontend files.
The seven TypeScript diagnostics were in unrelated files; several pre-existing
full-suite failures were in readiness configuration, evaluation assertions,
and conversation-history/model-call counts. Those runs were not repeated
afterward in the recorded report and were not rerun for this handover. Do not
claim the current full suites pass based on these older focused results.

## 16. Known limitations and technical debt

- **Movement/accounting relationship to MAT7893:** records are available in
  the investigation and deterministically enumerated, but direct structural
  edges to the Material are absent in the reported snapshot. Accounting
  documents identify related movement numbers, not a proven Change
  Notice→movement→posting causal chain.
- **Snapshot vs source-system state:** SAP values may be fallback-snapshot
  records. The accepted snapshot and its capture time govern the answer; it is
  not a fresh SAP query.
- **Fixed inventory counts:** the current SAP entity inventory is hard-coded,
  not dynamically derived.
- **Missing facts/sections:** the composer omits absent sections and marks
  explicitly requested missing activity as partial. Different snapshots can
  return different values; one recorded accepted-pair replay lacked
  unrestricted stock.
- **Narration provider:** current live trace is HTTP 401. Correct credential
  source/key and endpoint/deployment pairing remain necessary. The current
  exact failing setting was not identified.
- **Prompt/generation status:** the updated-description trace passed prompt
  preflight but received no model response. A successful current live
  `Impact Interpretation` is unverified.
- **Narration grounding:** prompts constrain claims, but there is no semantic
  output-claim validator. Review any generated statement about stock
  availability, sufficiency, supply-chain continuity, or operational
  stability against supplied facts.
- **Answer readability:** deterministic responses may retain long source,
  evidence, and citation detail. Any readability work must preserve source
  values and citations.
- **Generic map/reduce:** broader non-focused questions remain susceptible to
  omissions and timeouts; a historical report recorded 23 omitted
  application candidates in one broad answer.
- **Stale API binaries:** a live trace should be tied to the actual process and
  build. The current trace proves narration invocation but does not include
  loaded DLL hash/PID evidence.
- **Plant/storage location modeling:** plant is a stock dimension, not a
  separate entity in this envelope; a generic plant/storage-location graph is
  not implemented.
- **WC→Codebeamer and WC→Configit:** no approved relationship envelope is
  implemented in Phase 2.
- **Conditional semantics:** a narrative may explain relevance when evidence
  supports it; it does not establish causality or a future capability to
  automatically map every change description to procurement/MRP/accounting
  actions.
- **Unrelated project diagnostics:** historical frontend type-check/build and
  broader test failures remain documented in the guide; they were not
  investigated or fixed by this task.

## 17. Recommended continuation

1. **Stabilize narration first (necessary).** Rotate any exposed development
   key, correct the secured Azure endpoint/credential/deployment configuration,
   restart the API from a verified build, then replay the exact broad question
   through the live Copilot UI. Confirm `model.response`, `Impact
   Interpretation`, `completeness`, deterministic facts/citations, and absence
   of `wc-sap-narration-unavailable`.
2. **Resolve genuine activity-association gaps where required (necessary only
   for material-specific claims).** Determine whether the source system or
   accepted snapshot contains authoritative movement/accounting-to-Material
   links. Do not use co-occurrence or timing as a substitute.
3. **Repeat the description sensitivity experiment (optional, after narration
   works).** Hold snapshot and prompt/model configuration constant, change
   only the Change Notice description, and compare the resulting explanation
   against the exact supplied evidence. This evaluates sensitivity; it does
   not prove causation.
4. **Improve readability (optional).** Reduce repetitive evidence presentation
   only if source facts, exact values, partial diagnostics, and citations remain
   intact.
5. **Expand the next approved relationship envelope (optional and approval
   dependent).** WC→Codebeamer or WC→Configit remains future work; do not treat
   this handover as approval or implementation of either relationship.

No additional relationship validation, trust layer, scoring system, graph
framework, or broad refactoring is required to continue the existing
implementation.

## Appendix: quick reference

### Key IDs

| Record | Identifier |
| --- | --- |
| Windchill Part | `OR:wt.part.WTPart:1717121` |
| SAP Material | `MAT7893` |
| Change Notice 00042 | `OR:wt.change2.WTChangeOrder2:1715108` |
| Change Task 00136 | `OR:wt.change2.WTChangeActivity2:1715126` |
| Relationship | `REPRESENTS_SAME_PRODUCT` |
| Relationship basis | `approved-project-assumption` |
| Catalog | `windchill-sap-v2` |
| Narration prompt | `wc-sap-impact-narration/v1` |

### Main API routes

| Route | Purpose |
| --- | --- |
| `POST /api/lattice/investigations/{investigationId}/copilot` | UI turn validation, routing, persistence, and answer presentation. |
| `POST /api/engineering/impact-answer` | Authenticated .NET impact request. |
| `POST /api/internal/v1/investigations/{investigationId}/relationship-resolution` | Protected bounded relationship resolution. |
| `POST /api/internal/v1/investigations/{investigationId}/fact-evidence` | Protected snapshot-bound fact retrieval using resolved target IDs. |
| `GET /health/ready` | Local API readiness/options check; does not authenticate to Azure. |

### Failure summary

```text
Deterministic WC→SAP evidence: retained
Focused prompt estimate: ~5,352 tokens
Narration budget: passed (40,000-token cap plus model-input preflight)
Provider: Azure OpenAI / gpt-4o-mini
Credential path: DevelopmentApiKey
Provider result: HTTP 401, no successful model response
Answer result: partial, wc-sap-narration-unavailable
Diagnostic: narration-provider-failed
```

The confirmed root cause class is provider authentication/endpoint
configuration. The exact invalid setting is not established by the available
trace; correct it operationally and verify through the live UI before claiming
Phase 4 success.
