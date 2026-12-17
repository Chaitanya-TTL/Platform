# Question-Aware Field Coverage Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Resolve structured facts from a shared, source-grounded field catalog and match retrieval work to the user’s question without suppressing relevant evidence.

**Architecture:** Add one versioned JSON field catalog consumed by TypeScript adapters and embedded by the .NET contracts assembly. Use catalog-driven field resolution and a typed workload plan to carry question intent through scope planning, source-evidence retrieval, and compiler reduction decisions.

**Tech Stack:** TypeScript, Vitest, .NET 10, xUnit, Next.js API route.

**Spec:** `docs/superpowers/specs/2026-11-30-question-aware-field-coverage-design.md`

**Working Directory:** Run commands and git examples from `OrchestrationPlatform/`.

## Global Constraints

- Preserve exact source field names, labels, values, units, currencies, dimensions, temporal metadata, provenance, evidence IDs, and citation IDs.
- Keep current canonical field IDs for supported Codebeamer, Configit, and Windchill fields; add SAP fields with `sap.*` IDs.
- Unknown or ambiguous generic workload planning broadens retrieval; the bounded Windchill-to-SAP relationship path is an explicit exception and does not broaden when its target record is ambiguous or unresolved.
- Do not add top-k retrieval, ranking cutoffs, generic context limits, evidence caps, answer caps, or retrieval limits.
- Do not change authorization, request/snapshot binding, provenance, citation requirements, concurrency, request briefs, prompt packaging, or stage count.
- Source passages cannot create canonical facts, exact values, or graph relationships.
- Apply reduction only for an explicitly narrow answer shape; preserve all matching values across unrequested dimensions.

## Review Focus

- **SAP stock values with multiple plants, units, currencies, or capture times:** exact-field requests retain each matching dimensional value and its source metadata. Test in Tasks 1–2 and 5.
- **Record labels versus fields on SAP material movements:** labels such as `Manufacturing Change 1` remain distinct from `movementType`, `postingDate`, and `quantityDelta`. Test in Task 1.
- **Unknown or multiply matched field aliases:** planning broadens instead of selecting an arbitrary field or clarifying solely because field resolution is uncertain. Test in Task 3.
- **Source-passage questions with multiple concepts and explicit scope:** concept matching uses OR across concepts and AND across supplied application/entity/field/identifier/temporal constraints, with no ranking cutoff. Test in Task 4.
- **Broad, impact, inventory, passage, exhaustive, and follow-up requests:** none receives one-fact-per-application reduction unless the user explicitly requests that cardinality and names the application set. Test in Task 5.

---

### Task 1: Create the Shared Field Catalog

**Files:**
- Create: `frontend/features/lattice-next/contracts/factual-field-registry.v1.json`
- Create: `frontend/features/lattice-next/contracts/factual-field-registry.v1.ts`
- Create: `Lattice.AI.Runtime.Contracts/FactEvidence/FactualFieldRegistry.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Lattice.AI.Runtime.Contracts.csproj`
- Create: `frontend/features/lattice-next/contracts/factual-field-registry-v1.test.ts`
- Create: `Lattice.AI.Runtime.Tests/FactEvidence/FactualFieldRegistryTests.cs`

**Interfaces:**
- Produces a versioned catalog with `fieldId`, `sourceApplication`, `canonicalEntityKinds`, optional `nativeRecordKinds`, exact `sourceFieldNames`, exact `sourceDisplayLabels`, explicit `aliases`, nullable `valueType`, `unitPolicy`, `currencyPolicy`, `temporalFields`, and `evidenceRequired`/`citationRequired`.
- TypeScript exports `FACTUAL_FIELD_REGISTRY_VERSION`, `FACTUAL_FIELD_REGISTRY`, and typed lookup functions `findFieldDefinitionsByAlias(alias: string)` and `getFieldDefinitionsById(fieldId: string)`.
- .NET exposes `FactualFieldRegistry.Load() -> FactualFieldRegistry` and instance `FindByAlias(string alias)` / `FindById(string fieldId)` lookups backed by the same embedded JSON resource.

- [ ] **Step 1: Write failing catalog parity and coverage tests**

Add TypeScript and .NET tests that load the catalog and assert:
- The same version is present in both consumers.
- Every source name/label supplied in the design’s SAP, Configit, Codebeamer, and Windchill inventories is represented with its exact spelling.
- Existing canonical IDs for Configit, Codebeamer, and Windchill remain unchanged.
- SAP stock fields have `sap.*` IDs, and SAP material-movement record labels are not treated as movement attributes.
- Unknown `valueType`, unit, currency, and temporal semantics remain unspecified rather than inferred.
- Alias lookup returns all matching definitions; unknown aliases return no definition.

- [ ] **Step 2: Run the focused tests and verify they fail**

Run:
`npm --prefix frontend test -- features/lattice-next/contracts/factual-field-registry-v1.test.ts`

Run:
`dotnet test Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~FactualFieldRegistryTests"`

Expected: both fail because the catalog and consumers do not yet exist.

- [ ] **Step 3: Add the manifest and language accessors**

Populate `factual-field-registry.v1.json` from the exact names and labels in the approved design and existing adapter-native paths. Preserve established field IDs; assign new family-prefixed SAP IDs. Add only explicit aliases. Embed the JSON in `Lattice.AI.Runtime.Contracts` and have both accessors parse and expose the same catalog shape.

- [ ] **Step 4: Run the focused tests and verify they pass**

Run the TypeScript and .NET commands from Step 2. Expected: both pass and report the same catalog version and coverage.

- [ ] **Step 5: Commit the catalog and accessors**

```bash
git add frontend/features/lattice-next/contracts/factual-field-registry.v1.json frontend/features/lattice-next/contracts/factual-field-registry.v1.ts frontend/features/lattice-next/contracts/factual-field-registry-v1.test.ts Lattice.AI.Runtime.Contracts/FactEvidence/FactualFieldRegistry.cs Lattice.AI.Runtime.Contracts/Lattice.AI.Runtime.Contracts.csproj Lattice.AI.Runtime.Tests/FactEvidence/FactualFieldRegistryTests.cs
git commit -m "feat: add shared factual field registry"
```

### Task 2: Register SAP Facts and Refactor TypeScript Catalog Consumers

**Files:**
- Create: `frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.ts`
- Create: `frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.test.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/codebeamer-requirement-field-registry.v1.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/configit-field-registry.v1.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/windchill-part-field-registry.v1.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/direct-factual-request-router.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

**Interfaces:**
- Consumes the catalog accessors from Task 1.
- Produces a SAP `GenericFactSourceAdapterV1` implementation registered alongside the three existing application adapters.
- Existing per-application registry modules remain as compatibility exports backed by the shared catalog; they must not contain duplicate field definitions.

- [ ] **Step 1: Write failing SAP adapter and router tests**

Test that:
- SAP unrestricted stock resolves to the registered SAP field ID and preserves exact source value, plant, unit, currency, fallback/capture metadata, provenance, evidence IDs, and citation IDs.
- Material movements, accounting documents/lines, material/product fields, and history/reconciliation fields project using their catalog mappings.
- All matching SAP values are returned; an absent field stays on the existing metadata-backed fallback path without receiving an invented canonical SAP ID.
- The direct-factual router recognizes SAP while continuing to resolve the existing three applications.
- The three legacy registry exports return catalog-backed definitions and preserve their existing field IDs.

- [ ] **Step 2: Run focused TypeScript tests and verify they fail**

Run:
`npm --prefix frontend test -- features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

Expected: SAP-specific assertions fail because SAP has no registered adapter/catalog-backed routing yet.

- [ ] **Step 3: Implement catalog-backed adapters and SAP projection**

Map only registered SAP field families to canonical IDs. Preserve source-native names and record labels as separate metadata. Keep the existing generic fallback for unregistered metadata and use its current registered-fact duplicate detection. Replace the three copied app field tables and direct-router support list with catalog-backed exports/lookups.

- [ ] **Step 4: Run focused TypeScript tests and verify they pass**

Run the command from Step 2. Expected: the SAP projection and existing application registry tests pass with exact source and citation metadata intact.

- [ ] **Step 5: Commit the TypeScript catalog consumers and SAP adapter**

```bash
git add frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.ts frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.test.ts frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.ts frontend/features/lattice-next/copilot/factual-retrieval/codebeamer-requirement-field-registry.v1.ts frontend/features/lattice-next/copilot/factual-retrieval/configit-field-registry.v1.ts frontend/features/lattice-next/copilot/factual-retrieval/windchill-part-field-registry.v1.ts frontend/features/lattice-next/copilot/factual-retrieval/direct-factual-request-router.ts frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts
git commit -m "feat: register SAP factual evidence"
```

### Task 3: Add Typed Question Workload Planning

**Files:**
- Create: `Lattice.AI.Runtime.Contracts/Requests/QuestionWorkloadPlan.cs`
- Modify: `Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Create: `Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Modify: `Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs`
- Modify: `Lattice.AI.Runtime/QuestionUnderstanding/ConversationTurnInterpreter.cs`
- Modify: `Lattice.AI.Runtime/ScopePlanning/ScopePlanner.cs`
- Modify: `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`
- Modify: `Lattice.AI.Runtime.Tests/ScopePlanning/ScopePlannerTests.cs`

**Interfaces:**
- `QuestionWorkloadCategory`: `ExactStructuredFact`, `ApplicationInventory`, `SourcePassage`, `SubjectImpact`, `ExhaustiveInvestigation`, and `FollowUpOrClarification`.
- `QuestionWorkloadPlan`: `Categories`, `FieldIds`, `SourceApplications`, `Concepts`, `TemporalFields`, and `ExplicitOnePerApplication`.
- `QuestionInterpretation.WorkloadPlan` carries the plan while existing interpretation properties remain compatible.
- `QuestionWorkloadPlanner.Plan(string question, QuestionInterpretation interpretation, FactualFieldRegistry registry)` returns a `QuestionWorkloadPlan`; unresolved or ambiguous field intent produces the existing broad evidence behavior rather than a rejection.

- [ ] **Step 1: Write failing planner and ScopePlanner tests**

Add tests proving:
- “What is the unrestricted SAP stock for this material?” resolves the catalog’s SAP stock field and application.
- Existing Codebeamer, Configit, and Windchill field requests resolve to their existing IDs.
- “What does the source evidence say about dimensional requirements?” plans `SourcePassage` and keeps the original query concepts.
- “What is impacted if this requirement changes?” includes `SubjectImpact`.
- “Summarize everything in this investigation.” includes `ExhaustiveInvestigation`.
- Application inventory and follow-up questions receive their respective categories.
- Unknown and multiply matched aliases select broad retrieval and do not produce `Clarify` solely because field narrowing failed.
- Scope application mappings are catalog-driven, including SAP, rather than a three-prefix switch.

- [ ] **Step 2: Run focused .NET tests and verify they fail**

Run:
`dotnet test Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~ScopePlannerTests"`

Expected: new workload-plan and SAP-resolution assertions fail.

- [ ] **Step 3: Implement catalog-driven field resolution and workload categories**

Replace hard-coded app field phrases and prefix mapping with catalog lookup. Preserve current subject clarification behavior, but keep workload uncertainty separate from subject clarification. Attach the plan to interpretation and derive the existing fact/application/source scope plans from its categories and resolved fields.

- [ ] **Step 4: Run focused .NET tests and verify they pass**

Run the command from Step 2. Expected: each question category and broad-fallback case passes while existing interpretation behavior remains intact.

- [ ] **Step 5: Commit the typed workload planner**

```bash
git add Lattice.AI.Runtime.Contracts/Requests/QuestionWorkloadPlan.cs Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs Lattice.AI.Runtime/QuestionUnderstanding/ConversationTurnInterpreter.cs Lattice.AI.Runtime/ScopePlanning/ScopePlanner.cs Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs Lattice.AI.Runtime.Tests/ScopePlanning/ScopePlannerTests.cs
git commit -m "feat: plan retrieval by question workload"
```

### Task 4: Carry Question Needs Through Source-Evidence Retrieval

**Files:**
- Modify: `Lattice.AI.Runtime.Contracts/Evidence/SourceEvidenceRecords.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Scope/SourceEvidencePlan.cs`
- Modify: `Orchestration.API/AI/Adapters/PlmBrainClient.cs`
- Modify: `Orchestration.API/AI/Adapters/PlmBrainSourceEvidenceRetriever.cs`
- Modify: `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Create: `Lattice.AI.Runtime.Tests/Adapters/PlmBrainClientTests.cs`
- Modify: `Lattice.AI.Runtime.Tests/SourceEvidence/PlmBrainSourceEvidenceRetrieverTests.cs`
- Modify: `frontend/app/api/internal/v1/investigations/[investigationId]/source-evidence/route.ts`
- Modify: `frontend/app/api/internal/v1/investigations/[investigationId]/source-evidence/route.test.ts`

**Interfaces:**
- Add `OriginalQuestion` and nullable `QuestionWorkloadPlan` to `SourceEvidencePlan` and `SourceEvidenceQuery`; the .NET client sends the same values to the internal route.
- The route accepts the existing application/entity/identifier filters plus optional `originalQuestion` and typed workload needs. Missing or unresolvable new needs broaden within the existing scope; existing requests without the new properties remain compatible.
- Source records match if they contain any requested concept/registered alias in searchable text, source field names, or display labels, while all explicit application/entity/field/identifier/temporal constraints remain conjunctive.

- [ ] **Step 1: Write failing query pass-through and concept-matching tests**

Test that:
- The original question, workload categories, field IDs, concepts, and temporal intent reach the source-evidence request body unchanged.
- A source-passage request for dimensional requirements matches relevant source records by searchable text and field labels.
- Multiple requested concepts use OR semantics, while explicit scope filters use AND semantics.
- No matching/uncertain concept broadens within the supplied investigation and scope; results are not top-k limited.
- An old request body containing only existing filters still returns the prior in-scope records.
- Passage matches remain source passages and do not create facts or relationships.

- [ ] **Step 2: Run focused source-evidence and client tests and verify they fail**

Run:
`npm --prefix frontend test -- 'app/api/internal/v1/investigations/[investigationId]/source-evidence/route.test.ts'`

Run:
`dotnet test Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PlmBrainClientTests|FullyQualifiedName~PlmBrainSourceEvidenceRetrieverTests"`

Expected: pass-through and requested-concept assertions fail.

- [ ] **Step 3: Implement request propagation and scoped matching**

Propagate question and typed needs through the existing plan, query, client DTO, and route. Match only within the accepted investigation snapshot and preserve authorization and existing request/snapshot binding. Keep exact source evidence and passage payloads unchanged; do not infer facts or relationships from matches.

- [ ] **Step 4: Run focused source-evidence and client tests and verify they pass**

Run the commands from Step 2. Expected: new query-aware cases and legacy filter-only behavior pass.

- [ ] **Step 5: Commit source-evidence query integration**

```bash
git add Lattice.AI.Runtime.Contracts/Evidence/SourceEvidenceRecords.cs Lattice.AI.Runtime.Contracts/Scope/SourceEvidencePlan.cs Orchestration.API/AI/Adapters/PlmBrainClient.cs Orchestration.API/AI/Adapters/PlmBrainSourceEvidenceRetriever.cs Lattice.AI.Runtime/Application/ImpactAnswerService.cs Lattice.AI.Runtime.Tests/Adapters/PlmBrainClientTests.cs Lattice.AI.Runtime.Tests/SourceEvidence/PlmBrainSourceEvidenceRetrieverTests.cs frontend/app/api/internal/v1/investigations/[investigationId]/source-evidence/route.ts frontend/app/api/internal/v1/investigations/[investigationId]/source-evidence/route.test.ts
git commit -m "feat: make source evidence question aware"
```

### Task 5: Restrict Compiler Reduction to Explicit Narrow Intent

**Files:**
- Modify: `Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs`
- Modify: `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Modify: `Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`
- Modify: `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Replace the ad-hoc `RequestsSingleFactPerApplication` phrase trigger with `QuestionWorkloadPlan.ExplicitOnePerApplication`.
- The one-per-application selection is enabled only when the user explicitly requests that cardinality and an explicit application set is resolved.
- Exact-field plans retain all matching values across entities and unspecified plant/unit/currency/time dimensions. Broad, inventory, passage, impact, exhaustive, and follow-up plans retain all relevant governed facts and participation.

- [ ] **Step 1: Write failing reduction-boundary tests**

Assert that:
- An explicit “one fact per application” request with an explicit app set applies the existing per-app selection.
- Exact SAP field requests retain all matching stock records across plants and capture times.
- Broad application coverage, source passage, impact, exhaustive summary, and follow-up plans preserve all facts and participation records.
- Singular phrasing or a generic “fact” request alone does not trigger reduction.
- Existing omission diagnostics remain present when an explicitly narrow shape omits candidates.

- [ ] **Step 2: Run focused compiler and service tests and verify they fail**

Run:
`dotnet test Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerService"`

Expected: tests exposing phrase-triggered reductions and dimensional loss fail.

- [ ] **Step 3: Use typed intent for request-specific reduction**

Pass the typed plan through context compilation and set the one-per-application option only for explicit cardinality plus explicit application scope. Remove the old literal phrase trigger. Keep stage partitioning and all other broad evidence behavior unchanged.

- [ ] **Step 4: Run focused compiler and service tests and verify they pass**

Run the command from Step 2. Expected: only explicitly requested one-per-app shapes reduce; all other listed categories retain relevant evidence.

- [ ] **Step 5: Commit typed compiler reduction**

```bash
git add Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs Lattice.AI.Runtime/Application/ImpactAnswerService.cs Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs
git commit -m "fix: limit context reduction to explicit answer shapes"
```

### Task 6: Replay the Investigation and Update Runtime Documentation

**Files:**
- Modify: `docs/lattice-intelligence/Lattice_Full_Handover_For_New_Luna.md`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.test.ts`
- Modify: `Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`
- Test: existing Steering investigation fixture/replay path and focused TypeScript/.NET tests

**Interfaces:**
- Consumes the shared catalog, adapters, workload planner, source-evidence query, and compiler policy from Tasks 1–5.
- Produces an offline replay check using the supplied Steering investigation snapshot; no provider model call is required.

- [ ] **Step 1: Add or extend offline Steering replay assertions**

Use `frontend/.lattice-data/lattice_jsons/steering-lattice-2026-11-27T04-47-15-896Z.json` as the fixture and assert that the replay:
- Projects actual SAP field families into `sap.*` facts without changing exact values or source names.
- Retains unit/currency, dimensions, capture/effective time, fallback, provenance, evidence, and citation metadata where present.
- Plans the SAP unrestricted-stock question narrowly, the dimensional source-passage question as passage retrieval, the requirement-change question through governed impact evidence, and the investigation summary exhaustively.
- Keeps all relevant source and fact candidates for broad/impact/exhaustive workloads.

- [ ] **Step 2: Run focused tests and production builds**

Run:
`npm --prefix frontend test -- features/lattice-next/contracts/factual-field-registry-v1.test.ts features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts 'app/api/internal/v1/investigations/[investigationId]/source-evidence/route.test.ts'`

Run:
`dotnet test Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~FactualFieldRegistryTests|FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~ScopePlannerTests|FullyQualifiedName~SourceEvidence|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerService"`

Run:
`dotnet build OrchestrationPlatform.slnx`

Expected: focused tests pass and the solution builds.

- [ ] **Step 3: Update the handover documentation**

Document the shared manifest location and version, SAP registration, typed workload categories, source-evidence query fields, broad-fallback behavior, and the explicit-only compiler reduction policy in `docs/lattice-intelligence/Lattice_Full_Handover_For_New_Luna.md`. Keep the completed latency audit and its separate follow-up workstream unchanged.

- [ ] **Step 4: Check the final diff**

Run `git diff --check` and inspect the final diff to ensure only this workstream changed, no latency remediation was mixed in, and no catalog entry or retrieval path introduces an evidence cap, answer gate, or unsupported semantic inference.

- [ ] **Step 5: Commit replay and documentation**

```bash
git add docs/lattice-intelligence/Lattice_Full_Handover_For_New_Luna.md frontend/features/lattice-next/copilot/factual-retrieval/sap-fact-adapter.test.ts Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs
git commit -m "test: validate question-aware field coverage"
```

---

## Follow-on: Bounded Windchill Part-to-SAP Material Retrieval

This follow-on implements the Part-to-Material query-time expansion without
changing the generic broad-workload policy above.

**Status:** Runtime and focused automated-test implementation complete. A
canonical TypeScript snapshot fixture and seven-scenario .NET HTTP route
fixture pass; authorized real linked-request replay remains blocked by
available snapshot evidence.

- The relationship is accepted as `REPRESENTS_SAME_PRODUCT` under
  `approved-project-assumption`; Part and Material identifiers remain distinct.
- SAP target resolution follows accepted relationship evidence, exact supported
  identity fields, exact shared `preferredProductId`, then high-confidence
  fuzzy identity fields. The versioned `windchill-sap-v2` catalog configures a
  `0.92` fuzzy threshold and `0.03` ambiguity delta.
- Resolved SAP Material canonical IDs and requested registered field IDs scope
  retrieval. Stock-metric facts require an authorized same-snapshot structural
  edge. Plant, unit, currency, citations and source values are preserved.
- Ambiguous and unresolved target resolution do not retrieve broad graph,
  application-digest or source-passage evidence. Relationship evidence and the
  target facts travel together into synthesis.
- Focused validation: .NET build succeeded; 154 focused .NET tests and 48
  focused TypeScript tests passed.
- The canonical TypeScript snapshot fixture passed 26 tests. The .NET
  `WebApplicationFactory` test passed seven scenarios through
  `/api/engineering/impact-answer`; its resolver, fact retriever and model are
  deterministic fakes. Fixture results are not production replay evidence.
- The fixture's blocked and unrestricted examples returned 12 EA and 42 EA at
  plant 1000. “Show the stock by plant” requested only `sap.stock.plant` and
  returned plant IDs 1000 and 2000, not quantities. The no-requested-fact
  scenario triggered broad retrieval; the ambiguous scenario abstained with
  HTTP 422 and no broad retrieval or synthesis.
- Full-suite validation is not clean: .NET runtime tests reported 515 passed
  and 5 failed; frontend Vitest reported 534 passed, 27 failed, and 2 skipped.
  `npx tsc --noEmit` reports errors in unchanged application-inventory,
  factual-router/response-composer, and retrieval-test files. The focused
  Windchill-SAP tests pass; see
  `docs/windchill-sap-relationship-guide.md` for exact fixture logs and
  failure details.
- No authorized real question replay was completed. No suitable accepted
  snapshot with supported Part-to-Material identity, a structural
  Material-to-stock-metric association, and citation-eligible SAP evidence was
  found. Production stage timings and the under-20-second target are not
  verified.
- The bounded traversal can inform future cross-impact work but is not yet a
  verified cross-impact engine; real linked SAP facts, citations and
  dimensions must be demonstrated first.
