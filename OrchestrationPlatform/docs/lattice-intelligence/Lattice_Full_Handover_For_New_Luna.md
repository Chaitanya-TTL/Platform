# Lattice Copilot Full Handover for New Luna Session

# Read First

This handover is intended for an engineer and a fresh Luna session that have the full codebase but essentially zero project context.

The goal is to transfer the complete reasoning, architectural decisions, investigation results, roadmap, and current status.

---

# Project Overview

Lattice is an Engineering Intelligence platform.

The long-term vision is not a generic chatbot.

The vision is:

PLM Brain -> Engineering Knowledge Graph -> Copilot Intelligence Layer -> Engineering Decision Support.

The Copilot should answer using governed engineering intelligence rather than raw retrieval.

Primary Systems:

- Windchill
- SAP
- Configit
- Codebeamer
- Teamcenter (future expansion)

---

# Critical Architectural Principle

PLM Brain is the authoritative knowledge graph.

Do NOT replace PLM Brain with:

- Neo4j
- GraphRAG
- LangGraph
- LangChain-centric architecture

A graph visualization layer may be added.

The source of truth remains PLM Brain.

---

# Why Sprint 1 Existed

The original concern:

Can cross-system engineering intelligence survive from graph construction to an LLM answer?

This was unknown.

Sprint 1 was a multi-stage architectural validation effort.

We intentionally traced every layer.

---

# Sprint 1 Discovery Timeline

## Sprint 1A.2

Relationship auditing.

Questions:

- Do relationships exist?
- Are applications connected?
- Are relationships being materialized?

Deliverables included:

- relationship audit
- benchmark alignment
- coverage analysis

Outcome:

Relationship foundation investigated.

---

## Sprint 1A.3

Relationship materialization.

Validated:

Governed Mapping
-> Canonical Relationship

Created proof chain showing relationships can exist within PLM Brain.

---

## Sprint 1A.4

Ontology validation.

Validated:

Canonical Relationship
-> Ontology Resolution

Result:

3 canonical relationships
3 ontology-resolved relationships

A major architectural uncertainty was removed.

---

## Sprint 1A.5

Impact generation validation.

Validated:

Resolved Relationship
-> Impact Path
-> Impact Chain

Measured:

3 impact paths
3 impact chains

Result:

Impact analysis works.

---

## Sprint 1A.5B

Reasoning package trace.

Original assumption:

Selector bug.

Actual finding:

Not selector failure.

The reasoning package was populated successfully before trimming.

---

## Sprint 1A.5C

Budget preservation.

Critical bug discovered.

Before:

Relationship Narratives > 0
Impact Narratives > 0
Impact Chains > 0

After budgeting:

Relationship Narratives = 0
Impact Narratives = 0
Impact Chains = 0

Root cause:

Context budget trimming deleted valid engineering intelligence.

Fix implemented:

Protected minimums.

Now preserved:

- 1 relationship narrative
- 1 impact narrative
- 1 impact chain

through:

Reasoning Package
Engineering Brief
Prompt Payload

---

## Sprint 1A.6

Provider-backed validation.

Goal:

Validate M1 and M2 with actual provider answers.

Blocked by Azure authentication/server issue.

Not blocked by architecture.

---

# What Has Been Proven

Governed Mappings ✅

Canonical Relationships ✅

Ontology Resolution ✅

Impact Paths ✅

Impact Chains ✅

Reasoning Package ✅

Engineering Brief ✅

Prompt Preservation ✅

---

# Measured Golden Fixture Results

Governed Mappings: 3

Canonical Relationships: 3

Resolved Relationships: 3

Impact Paths: 3

Impact Chains: 3

Reasoning Package After Preservation:

- 1 relationship narrative
- 1 impact narrative
- 1 impact chain

Prompt:

- 1 relationship
- 2 evidence records

---

# Key Relationships Used In Validation

1.

operationally-represented-as

Windchill Part
-> SAP Material

2.

configured-by

Windchill Part
-> Configit Model

3.

specified-by

Windchill Part
-> Codebeamer Requirement

These relationships are central to Sprint 1 validation.

---

# Important Findings

Finding #1

The architecture itself is largely correct.

Most failures were boundary failures.

Examples:

- ontology alignment
- reasoning preservation
- context budgeting
- prompt preservation

---

Finding #2

The model is not the source of engineering intelligence.

PLM Brain is.

Copilot consumes intelligence.

---

Finding #3

More retrieval was never the primary problem.

The primary problem was ensuring relationship intelligence survives to the prompt.

---

# Current Blocker

Azure OpenAI.

Observed:

HTTP 401

Azure response:

Invalid subscription key or wrong endpoint.

Additional issue found:

usage-ledger CSV locked by Excel.

That issue was investigated and isolated.

Current blocker remains Azure/provider availability and validation.

---

# What To Do Immediately

1.

Verify provider works.

2.

Run M1.

3.

Run M2.

4.

Compare results against Sprint 1 benchmark document.

5.

Determine whether Sprint 1 can be formally closed.

---

# Approved Roadmap (Do Not Change Without Deliberate Decision)

Sprint 2

Relationship Intelligence Expansion

Expand graph intelligence and cross-system relationship coverage.

---

Sprint 2.5

Graph Explorer / Relationship Explorer

Graphify-style visualization layer.

Purpose:

- debugging
- relationship discovery
- impact visualization
- engineering navigation

PLM Brain remains source of truth.

---

Sprint 3

Pre-Context Intelligence Builder

Most important future sprint.

Capabilities:

- question understanding
- scope resolution
- retrieval planning
- relationship selection
- evidence selection
- engineering brief generation

Goal:

Provide the right intelligence before retrieval reaches the LLM.

---

Sprint 4

RAG Enhancement

Built on Sprint 3.

Not generic chunk retrieval.

Desired flow:

Question
-> Understanding
-> Retrieval Plan
-> Graph Intelligence
-> Evidence
-> Engineering Brief
-> LLM

---

Sprint 5

MCP Tools

Examples:

- getRelationships
- getImpactChains
- getEvidence
- getApplicationCoverage

---

Sprint 6

Predictive Copilot

Future intelligence and prediction layer.

---

# Explicit Non-Goals

Do not replace PLM Brain.

Do not redesign around Neo4j.

Do not redesign around GraphRAG.

Do not redesign around LangGraph.

Do not redesign around LangChain.

---

# Current Status Snapshot

Sprint 1:

Architecture Validation = Complete

Provider Validation = Waiting for Azure recovery / validation.

Sprint 2:

Not started.

---

# Question-Aware Field Coverage (2026-11-30)

This workstream adds source-grounded factual field coverage and question-aware retrieval planning. It is separate from the latency-remediation workstream.

## Shared factual field catalog

The versioned catalog is `frontend/features/lattice-next/contracts/factual-field-registry.v1.json` (version `1.0`). TypeScript adapters and the .NET runtime consume this shared catalog. SAP is registered alongside Codebeamer, Configit, and Windchill, using explicit `sap.*` canonical field IDs and preserving source-native names and labels.

The SAP adapter is `frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.ts`. Exact source names and labels are matched against the catalog; ambiguous matches are not assigned an arbitrary field.

## Question workload planning

`QuestionWorkloadPlan` distinguishes:

- exact structured facts
- application inventory
- source passages
- subject impact
- exhaustive investigation summaries
- follow-up or clarification

The plan carries field IDs, source applications, concepts, and temporal intent. Unresolved or ambiguous planning broadens retrieval rather than rejecting a question.
That default does not apply to a bounded cross-application relationship traversal:
an unresolved or ambiguous target-record resolution returns no target facts and
must not fall back to broad investigation retrieval.

## Source-evidence retrieval

The original question and typed workload needs travel with `SourceEvidenceQuery` to the internal source-evidence route. Concept matching is OR across requested concepts; explicit application, entity, field, identifier, and temporal constraints remain conjunctive. If concepts cannot be resolved, retrieval broadens within the existing investigation snapshot and scope. Passage retrieval does not create canonical facts or graph relationships.

Existing authorization and snapshot binding are unchanged.

## Context compilation policy

Per-application reduction is allowed only for an explicitly requested one-per-application answer shape when the application set is explicit. Exact-field requests retain matching values across plant, unit, currency, and time dimensions. Inventory, source-passage, impact, exhaustive-summary, and follow-up workloads retain their relevant facts, passages, and participation evidence. No generic evidence cap, answer gate, retrieval limit, or latency-driven reduction was added.

## Steering snapshot replay

The offline SAP replay uses `frontend/.lattice-data/lattice_jsons/steering-lattice-2026-11-27T04-47-15-896Z.json`. It exercises the real SAP stock, product, movement, accounting, and history values, including source names, dimensions, capture metadata, fallback state, and provenance. The replay also pins the representative SAP fact, dimensional source-passage, requirement-impact, and exhaustive-summary workload shapes.

The snapshot contains `cite:entity:` record references but no source-evidence records. The replay preserves those references as source-adapter metadata and does not treat them as citation-eligible evidence. Citation eligibility still requires a matching source-evidence record.

## Separate latency workstream

This correction does not change concurrency, stage count, request briefs, prompts, or prompt packaging. The performance audit and its separate baseline, concurrency, request-brief ablation, and prompt-efficiency investigations remain independent follow-up work.

## Windchill Part-to-SAP Material retrieval handoff

### Runtime flow

The bounded path is: detect a Windchill Part, apply the accepted
`REPRESENTS_SAME_PRODUCT` relationship under the
`approved-project-assumption` basis, resolve SAP Material canonical IDs, add
those IDs to query-scoped SAP fact retrieval, and carry the relationship result
and exact facts into synthesis. Part IDs are never used as SAP fact filters.
The relationship is accepted independently of record-resolution confidence.
This project relationship does not require a separate verified cross-system
mapping; that rule is specific to Windchill Part-to-SAP Material and does not
remove evidence requirements for other relationship types.

The catalog resolution order is accepted relationship evidence, exact
supported identity fields, exact shared `preferredProductId`, high-confidence
fuzzy identity matching, then ambiguous or unresolved. The minimum fuzzy score
is `0.92` and the ambiguity delta is `0.03`, both configured in the versioned
`windchill-sap-v2` catalog. Ambiguous candidates and scores are retained; no
target facts are retrieved for ambiguous or unresolved results.

SAP retrieval is limited to resolved Material IDs and requested registered
field IDs. Stock facts require a same-snapshot structural edge from the
resolved Material to its stock-metric entity. Plant, unit, currency, exact
values and citations remain attached to facts. Missing facts do not trigger
source-passage, application-digest or broad graph fallback on this bounded
path. Existing authorization and investigation-snapshot bindings continue
through retrieval and synthesis.

### Files changed for this slice

- `frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json`
- `frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts`
- `frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.ts`
- `frontend/features/lattice-next/plm-brain/universal/resolvers/verified-property.ts`
- `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- `frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.ts`
- `Lattice.AI.Runtime.Contracts/Scope/FactEvidencePlan.cs`
- `Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- `Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- `Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs`
- `Lattice.AI.Runtime.Contracts/Relationships/WindchillSapRelationshipCatalog.cs`
- `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- `Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs`
- `Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- `Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs`
- `Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- `Lattice.AI.Runtime/Relationships/WindchillSapRelationshipCatalogProvider.cs`
- Tests: `frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts`,
  `frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`,
  `frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`,
  `frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.test.ts`,
  `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`,
  `Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`,
  `Lattice.AI.Runtime.Tests/ContextCompilation/WindchillSapRelationshipContextBuilderTests.cs`,
  `Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`,
  `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionInterpreterTests.cs`,
  `Lattice.AI.Runtime.Tests/Relationships/WindchillSapRelationshipCatalogTests.cs`,
  `Lattice.AI.Runtime.Tests/Api/ImpactAnswerAuthorizationTests.cs`.
- `docs/windchill-sap-relationship-guide.md`
- `docs/relationships.md`
- `docs/superpowers/plans/2026-11-30-question-aware-field-coverage.md`

### Validation and replay status

- Runtime build succeeded.
- Focused .NET relationship, orchestration and question-interpreter tests:
  **154 passed, 0 failed**.
- Focused TypeScript resolver, catalog, fact-projection and route tests:
  **48 passed, 0 failed**.
- The canonical TypeScript snapshot integration fixture passed **26 tests**.
- The .NET `WebApplicationFactory` replay test passed all **7 fixture
  scenarios** through `/api/engineering/impact-answer`. It uses a synthetic
  Part `windchill-part-0000003874`, Material `sap-material-421`, and stock
  metrics `sap-stock-metric-1000` / `sap-stock-metric-2000`, with local
  development test authorization, snapshot revision 42, and fixture
  citations. See `docs/windchill-sap-relationship-guide.md` for exact
  questions, values, citation IDs, paths, and stage timings.
- The fixture's blocked and unrestricted results were `12 EA` and `42 EA` at
  plant `1000`. Its “stock by plant” question requested only
  `sap.stock.plant` and returned plant IDs `1000` and `2000`, not stock
  quantities. The no-requested-fact case triggered broad retrieval; the
  ambiguous case returned HTTP 422 without synthesis or broad retrieval.
- Fixture route responses were 18–512 ms, but Material resolution is injected
  and the resolver, fact retriever and model are deterministic fakes. This is
  not production timing evidence and does **not** establish the under-20-second
  target.
- The full .NET runtime suite reported **515 passed / 5 failed** out of 520.
  Failures were in local-development readiness configuration, golden
  evaluation expectations, and the conversation-history API model-call count.
- The full frontend suite reported **534 passed / 27 failed / 2 skipped** out
  of 563 tests. `npx tsc --noEmit` still reports errors in unchanged
  application-inventory, factual-router/response-composer, and retrieval-test
  files; no compilation diagnostic remains in the Windchill-SAP resolver.
- No suitable real accepted snapshot or authorized production question replay
  was found. The available accepted snapshots lack the supported
  Part-to-Material identity match and structural Material-to-stock-metric
  association with citation-eligible source evidence.

The bounded traversal and evidence contracts are available for later
cross-impact work, but the feature is **not yet verified or ready to be treated
as a cross-impact engine**. A representative real accepted snapshot and
successful authorized live replays with facts, citations and preserved
dimensions are still required.

Read this document completely before making architecture decisions.
