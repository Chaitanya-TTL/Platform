# Windchill-SAP Relationship Retrieval Guide

The versioned `windchill-sap-v2` catalog is the authority for the bounded
Windchill-to-SAP relationship retrieval path. This guide describes runtime
behavior; it does not replace the catalog.

## Part-to-Material business relationship

For this project, a Windchill Part and its related SAP Material represent the
same product. The business relationship is accepted under the
`approved-project-assumption` basis and is represented as
`REPRESENTS_SAME_PRODUCT`. Windchill Part IDs and SAP Material IDs are distinct
and are never compared for equality. Record resolution locates SAP records; it
does not establish or weaken the business relationship.

Question interpretation recognizes Windchill Part identifiers in the labeled
form `Windchill Part OR:wt.part.WTPart:<id>`, the bare canonical form
`OR:wt.part.WTPart:<id>`, and the shorthand `WTPart:<id>`. The shorthand is
normalized to the canonical Windchill ID before subject resolution.

## Relationship resolution before fact retrieval

The protected `relationship-resolution` route returns a standalone, versioned
relationship result. The answer service resolves the source Part and then
calls this route before requesting SAP facts. A resolved result carries the
target Material IDs as trusted platform context; the answer service passes
those exact IDs to fact retrieval. Relationship-only and broad answers expose
the resolution method, precedence level, selected candidate, ambiguity status,
relationship basis, and available supporting evidence IDs.
Resolution is bounded to accepted relationship evidence, shared subject
representatives, supported exact identity fields, exact shared
`preferredProductId`, and catalog-configured high-confidence fuzzy matching.
Scores do not override a higher-precedence ambiguity, and endpoint co-presence
alone is not evidence.

Relationship-only questions do not require a separate citation lookup. Fact
retrieval remains evidence-backed and restricted to the resolved target IDs
and requested registered SAP fields. If a target resolves but a requested
fact is absent, the answer preserves the Material and reports the fact as
unavailable. For a Windchill Part question that requests a registered SAP
field without naming SAP explicitly, the planner resolves that field as a
target-side SAP request.

The historical destination policy below allowed every fuzzy candidate. The
active resolver instead follows the bounded catalog order described later and
uses the configured confidence and ambiguity rules.

 
**Superseded guidance:** `project-assumption`; see the bounded resolver policy below.

Use a shared `preferredProductId` to connect Windchill and SAP product records. Preserve all records with the shared value; do not assume uniqueness where the data shows multiple matches.
 
Broad Part questions use the same relationship result: the resolver runs once,
all registered SAP fields are requested for its selected Materials, and the
existing engineering graph context is retrieved independently. An unavailable
SAP result does not discard the resolved Material or block an answer from
available engineering context.
 

## Relationship-resolution response

The protected route returns relationship status, the source, selected target
references, the matching method, candidate dispositions, and request/snapshot
bindings. Fact retrieval is a separate call and returns evidence-backed facts;
it does not rediscover the relationship or attach a duplicate relationship
envelope.

`REPRESENTS_SAME_PRODUCT` is the canonical relationship ID. The deprecated
`REPRESENTS_SAME_PRODUCT_AS` is accepted only as an input alias and normalized
to the canonical value. The relationship basis is
`approved-project-assumption`; it is not record-match evidence. A Windchill
Part ID and an SAP Material ID remain distinct even when resolution succeeds.

Example (synthetic):

```json
{
  "contractVersion": "1.0",
  "result": {
    "status": "resolved",
    "source": {
      "application": "windchill",
      "canonicalKind": "part",
      "canonicalId": "wc:part:3874",
      "nativeId": "OR:wt.part.WTPart:3874"
    },
    "relationship": {
      "canonicalType": "REPRESENTS_SAME_PRODUCT",
      "direction": "windchill-to-sap",
      "catalogRuleId": "WC_SAP_PART_MATERIAL",
      "catalogVersion": "windchill-sap-v2",
      "basis": "approved-project-assumption"
    },
    "targets": [
      {
        "application": "sap",
        "canonicalKind": "material",
        "canonicalId": "sap:material:421",
        "nativeId": "421"
      }
    ],
    "recordResolution": {
      "status": "resolved",
      "method": "shared-subject-representative",
      "selectedTargetIds": ["sap:material:421"],
      "matchFields": [],
      "score": null,
      "ambiguityStatus": "not-ambiguous",
      "policyVersion": "windchill-sap-v2"
    },
    "binding": {
      "investigationId": "fixture-investigation",
      "snapshotRevision": 42,
      "sourceVersion": "42",
      "ontologyVersion": "fixture-ontology-v1",
      "authorizationDecisionId": "fixture-decision",
      "requestId": "fixture-request",
      "traceId": "fixture-trace"
    }
  }
}
```

**Evidence status:** `mapping-required`.

This mapping-required rule compares Windchill product view/material composition context with SAP material type only through a governed taxonomy mapping. Raw or similar values must not be treated as equal; resolution is unavailable without an approved mapping.

This guide documents policy only and does not supply record-level mappings. It is based on **SAP-Windchill Relationship Mapping — Corrected Review Draft - Version 3**.
This is a contract-and-adapter slice only. It is not a universal resolver,
cross-impact engine, impact-path generator, or implementation of any other
relationship pair.

## SAP Material record resolution

The bounded resolver considers source-authoritative SAP Material entities and
eligible Windchill Part records from the authorized investigation snapshot.
A backend-derived Windchill representation is eligible only when it has
accepted relationship evidence. Its order is:

1. Accepted relationship evidence.
2. A shared representative in the accepted investigation subject.
3. Exact supported identity fields.
4. Exact shared `preferredProductId`.
5. High-confidence fuzzy matching over the catalog's approved product-identity
   fields.
6. Ambiguous or unresolved.

The answer reports these tiers as precedence levels 1 through 5, respectively;
an unresolved result has no selected precedence level.

The shared-subject tier applies only when the subject confidence is `verified`
or `deterministic`, the source Part is listed in its `candidateIds`, and the
SAP target is also listed there. One eligible SAP Material resolves; multiple
eligible Materials return `ambiguous` and stop before identity matching. This
trusted subject mapping does not require a separate pair edge or relationship
citation. Subject `candidateIds` may be canonical IDs or source-native IDs;
resolution binds each candidate to the typed Windchill or SAP entity by its
canonical ID, native ID, or application-specific Part/Material identifier
before returning canonical target IDs. A name-only typed request for a
Windchill Part uses the same accepted subject boundary to resolve its source;
zero or multiple source Parts do not fall back to broad summaries.

The Steering revision-1 snapshot reproduced the failure: its verified subject
listed `OR:wt.part.WTPart:1717121` and `MAT7893`, while the canonical entity IDs
were `subject:steering` and `sap:material:mat7893`. The snapshot had no direct
Part-to-Material relationship edge. The old resolver compared subject members
only with canonical entity IDs, so it discarded both accepted representatives
and returned `not-found`. Subject resolution now bridges those native IDs to
the typed entities; this fixes the ID-format mismatch without relaxing subject
confidence, application, or entity-kind checks.

The configured minimum fuzzy score is `0.92`; candidates within the configured
`0.03` score delta are reported as ambiguous. Both values are in the versioned
catalog, not hidden in retrieval code. A fuzzy score measures record-selection
confidence only. Descriptions, dates, and investigation co-membership are not
resolution evidence.

The relationship-resolution route owns target selection. Fact retrieval uses
the already-resolved target IDs and does not rediscover the relationship.
Ambiguous or unresolved results do not trigger SAP fact retrieval, but do not
block broad engineering-graph retrieval. An ambiguous result retains candidate
IDs, scores, and the resolution method for diagnostics. An unresolved result
does not mean the business relationship is absent.

## Guardrails and final execution path

- The project assumption accepts the Part-to-Material business relationship;
  the resolver selects the Material record and does not re-prove that
  assumption.
- A shared subject only supplies candidates. It cannot resolve a different
  Windchill source, an unlisted SAP Material, or an unaccepted subject.
- Multiple subject Materials remain ambiguous even if identity fields would
  select one. The resolver does not use a lower-precedence tier to break
  ambiguity.
- Ordinary SAP facts still require evidence, freshness, authorization, and
  same-snapshot Material-to-fact links. The approved fallback-stock exception
  below is limited to source-authoritative SAP stock records.
- Relationship-only answers use the deterministic result and do not invoke
  broad synthesis to invent a target.
- Broad WC→SAP impact questions about a resolved Part use deterministic
  composition. Other broad questions continue to use the bounded map/reduce
  answer path; an explicit ID alone does not select WC→SAP composition.

Execution path: interpret the typed request; resolve an explicit Windchill Part
ID or a unique accepted subject Part; resolve SAP Material targets using the
ordered tiers above; preserve resolved target IDs as trusted context; retrieve
requested or broad SAP facts for those IDs alongside existing engineering graph
context; then compose the answer without re-resolving the relationship. A
Part-name request that cannot resolve uniquely asks for clarification instead
of claiming that no relationship exists.

Broad map/reduce answers also carry citation-eligible exact facts from the
accepted context into the final response independently of model summaries.
Only facts with evidence and source references are included; prompt-budget
omissions still mark coverage partial without discarding already-retrieved facts.

## Deterministic Windchill change traversal

Change-notice and change-task questions use the exact existing Windchill
facts and accepted `affected-by` / `implements` relationship evidence. The
bounded route enumerates Change Notice `00042`
(`OR:wt.change2.WTChangeOrder2:1715108`) with status `Implementation`,
description `ECN for Orch Platform`, and connected change task
`OR:wt.change2.WTChangeActivity2:1715126`.

This is a formatting and traversal slice only. It does not discover or
re-resolve relationships, infer additional change tasks or notices, add
confidence/trust metadata, or invoke relationship re-validation.

The change snapshot facts are exposed through the existing Windchill field
registry and structured-fact projection. Notice/task records remain bounded
by the existing `affected-by` and `implements` edges; no synthetic facts or
relationship architecture was introduced.

## Deterministic SAP material-movement traversal

Material movement questions route to the registered
`sap.material-movement.*` fields and format only existing facts whose
`CanonicalEntityKind` is `material-movement`. The bounded answer groups facts
by their source material-document number and reports movement type, posting
date, quantity delta with unit, and inventory-value delta with currency. It
preserves the source evidence and citation IDs and does not invoke answer
synthesis.

The accepted Steering snapshot contains three movement documents:

| Material document | Type | Posting date | Quantity change | Inventory value delta |
| --- | --- | --- | ---: | ---: |
| 4900000311 | 261 | 2016-08-25 | -1 EA | -500 INR |
| 4900000314 | 561 | 2016-08-25 | 10 EA | 5000 INR |
| 5000000200 | 101 | 2016-08-24 | 1 EA | 500 INR |

This is a deterministic route over registered facts already in the snapshot.
It adds no graph search, relationship discovery, or relationship
re-validation.

## Deterministic SAP accounting traversal

Accounting and financial-record questions route to the registered
`sap.accounting-document.*` and `sap.accounting-line.*` facts. The answer keeps
document records and line records in separate bounded sections, includes only
fields present in those records, and preserves each fact's evidence and
citation IDs. Missing optional line fields, such as a production-order
reference, remain absent rather than being inferred. The route is deterministic
and does not invoke answer synthesis.

The existing snapshot contains accounting documents `1000000050`,
`1000000052`, and `5000000017`, with six existing accounting lines. This
formatting route reads only those registered facts; it adds no graph search,
relationship discovery, or relationship re-validation.

## Deterministic SAP history and reconciliation traversal

Historical inventory, reconciliation, and valuation-history questions route to
the registered `sap.history.*` facts whose `CanonicalEntityKind` is
`history-metric`. The answer formats the existing movement and accounting-line
counts, net quantity and inventory-value deltas, source reconstruction strings,
reconciliation states, and historical reconstruction method without deriving
or synthesizing values. It preserves the facts' evidence and citation IDs and
does not invoke answer synthesis.

The existing MAT7893 snapshot reports movement count `3`, accounting-line
count `6`, net quantity delta `10`, net inventory-value delta `5000`, quantity
reconstruction `+1 -1 +10 = 10`, value reconstruction `+500 -500 +5000 = 5000`,
quantity and value reconciliation `Yes`, and method `running reconstruction
from all accessible MATDOC rows`. This bounded route adds no graph search,
relationship discovery, or relationship re-validation.

## Broad WC→SAP impact composition

Broad impact questions about a resolved Windchill Part reuse the existing
bounded Windchill change facts and Part→SAP Material relationship traversal,
then compose available facts into Engineering Change, Inventory Position,
Movement Activity, Accounting Activity, and Historical Impact sections.
Movement and accounting records are summarized rather than expanded into
unbounded graph exploration. Deterministic facts and citation references remain
authoritative; a focused, evidence-grounded narration is appended in a separate
Impact Interpretation section to explain cross-domain significance without
replacing or restating the fact sections. If narration is unavailable, the
deterministic response is retained with an explicit partial-result issue.
Sections with no retrieved facts are omitted; when no supported change or SAP
facts are available, the broad route abstains with an explicit
evidence-unavailable code.

This composition does not add relationships, discovery, validation, ranking,
or a new retrieval path. Narrow relationship, stock, movement, accounting,
history, and change questions continue to use their existing routes.

## Narrow SAP fact retrieval

After resolution, only SAP canonical Material IDs and requested registered SAP
field IDs enter query-scoped fact retrieval. Stock-metric facts are included
when an authorized same-snapshot structural edge connects them to a resolved
Material. A source-authoritative fallback snapshot stock record can also be
bound by its SAP native ID when it begins with the resolved Material's native
ID and a colon. For this fallback-only case, snapshot age, its fallback marker,
missing citation, and missing structural edge do not veto the value; it is
presented as current snapshot data, not as a live SAP read. Other fact types
retain their evidence and freshness checks. The Windchill Part ID is not used
as a SAP fact filter.

The same traversal supports any requested registered SAP field, including
blocked, unrestricted, quality-inspection, restricted-use, returns, in-transfer,
physical and valuated quantities, inventory value, plant, unit and currency.
Plant-specific records remain separate; exact values and dimensions are
preserved. Missing facts remain missing rather than causing an investigation-wide
fallback.

Relationship evidence travels with the retrieved facts into answer synthesis:
source and target IDs, catalog rule and basis, resolution method/score,
candidates and ambiguity, traversal path, snapshot and authorization binding,
requested fields, per-Material fact associations, citations and dimensions.
Fallback stock remains explicitly marked as fallback and is associated with
the resolved Material by its native-ID prefix; no citation is fabricated.

## Implementation and verification status

The standalone resolver, internal route, .NET adapter, answer orchestration,
and fact retriever now use separate relationship and fact stages. Downstream
answer context retains the resolved target IDs; relationship-only summaries
prefer source-native Part and Material IDs over internal canonical IDs.

The frontend runtime client treats an omitted nullable application summary as
`null`, matching API serialization for applications with no evidence. Broad
answers also preserve exact, citation-eligible facts from the accepted context
even when map/reduce summaries omit fact assertions.

The planner also preserves SAP-owned field requests when a question names an
explicit Windchill Part but omits the word “SAP”. That allows the normal
relationship-resolution and target-scoped fact-retrieval path to run for
questions such as unrestricted stock.

Current targeted validation:

- .NET `ImpactAnswerServiceTests`: 115 passed; the added planner and native-ID
  regressions also passed in a focused run.
- .NET `WebApplicationFactory` route tests: 2 passed, including the name-only
  relationship question and the eight-case bounded relationship/fact replay.
- Frontend focused suites: 86 passed across five files.
- `npx tsc --noEmit` still reports seven diagnostics in other files:
  missing `ApplicationInventoryProjection` and `StructuredEvidenceGap` exports
  plus an implicit `group` type in `copilot/application-inventory.ts`;
  unsupported `revision` on `FactDiscoveryConstraintsV1` in
  `direct-factual-request-router.ts`; two missing `fieldLabel` properties on
  `GenericFactV1` in `factual-response-composer.ts`; and missing
  `lifecycleEligible` / `revisionEligible` fields in
  `retrieval/tests/query-and-access-policy.test.ts`. These errors prevent a
  successful production frontend build; no build-error bypass was added.
- Continuation checks: 20 frontend runtime-client tests passed; 14 focused
  broad-answer .NET tests passed; the API rebuilt successfully. Live frontend
  route tests for both broad Part questions returned MAT7893 and 66 citable
  facts. Coverage remains partial because 23 application candidates were
  omitted from synthesis.

### Fixture-based integration verification

The canonical TypeScript snapshot fixture exercises the resolver and structural
Material-to-stock-metric traversal. Separate .NET `WebApplicationFactory`
tests post a name-only relationship question and eight bounded scenarios
through `/api/engineering/impact-answer`. The name-only route returns
`MAT7893` without invoking fact retrieval or model synthesis. The bounded replay
uses separate deterministic relationship and fact retrievers plus a model; it
is a test-host fixture, not a local snapshot or production replay.

The route fixture uses the synthetic Part
`windchill-part-0000003874`, Material `sap-material-421`, and stock metrics
`sap-stock-metric-1000` and `sap-stock-metric-2000`. Their common request
binding is investigation `investigation-1`, revision `42`, source version
`source-v1`, ontology version `ontology-v1`, and authorization decision
`local-development`. Relationship resolution and fact retrieval use the same
revision and version binding. Fixture facts are current and citation-eligible.

| Scenario | Relationship stage | Fact stage and answer |
| --- | --- | --- |
| Blocked stock | Resolved by the fixture's `approved-project-assumption` result to `sap-material-421` / native ID `MAT-421`. | One evidence-backed `sap.stock.blocked` fact: `12 EA` at plant `1000`. No broad retrieval. |
| Unrestricted stock | Same resolved target and relationship result. | One evidence-backed `sap.stock.unrestricted` fact: `42 EA` at plant `1000`. No broad retrieval. |
| Stock by plant | Same resolved target; relationship resolution is completed before fact retrieval. | Ten registered SAP fields return 20 facts for plants `1000` and `2000`. No broad retrieval. |
| No requested fact | No relationship lookup is attempted. | HTTP `422`; no fact retrieval or model call. |
| Relationship only | Resolved to native Material ID `MAT-421`. | HTTP `200`; the relationship answer is returned without fact retrieval or model synthesis. |
| Ambiguous target | Ambiguous result; no SAP Material is selected. | HTTP `422`; fact retrieval and synthesis are not called. |
| SAP-only stock | No Windchill traversal. | One evidence-backed blocked-stock fact: `12 EA` at plant `1000`. |
| Windchill-only weight | No SAP relationship lookup. | One evidence-backed Windchill weight fact: `5.2 kg`. |

This route fixture verifies that a resolved target reaches target-scoped fact
retrieval and that ambiguity or an unsupported fact request does not trigger
broad synthesis. Its dependencies and timings are synthetic; it does not
establish production performance.

An earlier full .NET runtime test run reported 515 passed and 5 failed out of
520. That full suite was not rerun after the focused route-fixture updates.
Failures in that earlier run were in local-development readiness
configuration, three golden-evaluation assertions/cases, and the
conversation-history API test's model-call count:

- `DevelopmentApiReportsNotReadyWithoutModelConfiguration`: expected 503,
  received 200.
- `RunAsync_FailsWhenModelCitesMissingEvidenceAndCountsUnsupportedClaim`:
  expected one unsupported claim, received zero.
- `RunAsync_PassesAllRequiredOfflineGoldenCasesAndReportsCoverage`: the
  `model-unsupported-reference` case returned `Answer` instead of `Failed`;
  `conversation-C-clarification-response` made 3 model calls instead of 2.
- `RunAsync_RejectsRagOnlyImpactAssertionWithoutAPlmClaim`: expected rejection,
  received acceptance.
- `PostImpactAnswer_WithConversationHistoryRunsTheRuntimePipeline`: expected
  one model call, observed two.

An earlier full frontend suite reported 534 passed, 27 failed, and 2 skipped
across 111 files; it was not rerun for this verification pass.
`npx tsc --noEmit` reports seven diagnostics in unchanged files:
missing `ApplicationInventoryProjection` and `StructuredEvidenceGap` exports
plus an implicit `group` type in `copilot/application-inventory.ts`;
unsupported `revision` on `FactDiscoveryConstraintsV1` in
`direct-factual-request-router.ts`; two missing `fieldLabel` properties on
`GenericFactV1` in `factual-response-composer.ts`; and missing
`lifecycleEligible` / `revisionEligible` fields in
`retrieval/tests/query-and-access-policy.test.ts`. The resolver import
diagnostic found on the first type-check was fixed; none of the remaining
diagnostics is in a file changed for this slice. These broader-suite failures
were not resolved or classified against a clean baseline in this verification
pass; the focused relationship/runtime checks above remain passing.

### Local live API verification

The running local API was exercised through its protected answer route with
development authorization and the published accepted-pair snapshot
`lattice-approved-pair-2c40db9d-b7d0-4da4-8d88-313c7e94bcb6`:

- “What SAP Material is connected to Windchill Part
  `OR:wt.part.WTPart:1717121`?” returned HTTP `200` with `MAT7893`.
- The blocked-stock question returned HTTP `200`, value `0`, with SAP evidence.
- The unrestricted-stock question returned HTTP `200`; `MAT7893` remained
  resolved while the response reported `requested-fact-unavailable`. The
  accepted snapshot contains no unrestricted-stock fact.
- The older local snapshot `lattice-01e91f4c-e411-463a-b320-7f9d65662961`
  returned `bounded_relationship_unresolved`: it has Part and Material records
  but no accepted pair edge or supported identity key. The resolver does not
  infer which Material belongs to the Part from the project-level assumption
  alone.

These are live local development requests against local snapshots, not
production traffic. The accepted-pair replay verifies the current runtime path
when a specific Part-to-Material mapping is present; the older snapshot
demonstrates the remaining data precondition. Do not use the example
`investigation-1` for a live replay unless that investigation snapshot exists
in the local store; an unknown investigation cannot resolve its source entity.
Production behavior and timings remain unmeasured.
 
