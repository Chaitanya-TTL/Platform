# Windchill-SAP Relationship Retrieval Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Resolve authorized Windchill-SAP relationship paths for the five approved rules, retrieve only linked SAP facts, and preserve relationship evidence through synthesis.

**Architecture:** Keep the dedicated human-readable guide and versioned TypeScript catalog as the Windchill-SAP pilot authority. Resolve SAP Materials by exact identity keys and shared `preferredProductId` first, then retain every fuzzy candidate over available product identity fields without thresholds, ranking, or caps. Expand only query-scoped SAP fact retrieval and carry relationship evidence through the existing fact-evidence flow so narrow-first answers retain relationship proof.

**Tech Stack:** TypeScript, Vitest, Next.js API routes, C#/.NET runtime contracts and context compilation.

**Spec:** `OrchestrationPlatform/docs/superpowers/specs/2026-12-02-windchill-sap-relationship-retrieval-design.md`

## Global Constraints

- Pilot scope is Windchill ↔ SAP only; do not add Configit or Codebeamer relationship behavior.
- The new guide and executable catalog are the source of truth for these five rules. Do not use or edit `docs/relationships.md` to define or resolve them; preserve unrelated existing ontology behavior.
- Treat the Windchill Part ID and SAP Material ID as the same enterprise product identity, even when their system-native values differ. Use available identity fields and shared `preferredProductId` values to resolve corresponding SAP records.
- Exact identity/key matches and accepted relationship evidence take precedence; fuzzy matching is an eligible fallback. Preserve every fuzzy candidate and its match method, compared values, score, and provenance. Do not apply score thresholds, rank, or cap candidates.
- Preserve the distinct relationship kinds and source authority through retrieval and synthesis; allow evidence-backed inference of Change Notice-to-movement causality and label it as inferred.
- Treat `preferredProductId` as a join key for related product records. Do not use raw material-type values as a taxonomy mapping.
- Retrieve SAP-owned values only from SAP facts. Preserve all supported Materials, plants, stock dimensions, freshness, exact source values, and citations; do not aggregate or cap them.
- Bind relationship evidence and facts to the same accepted snapshot, ontology/catalog version, authorization decision, request ID, and trace ID. Do not add a relationship cache.
- Keep answer-v2 field shapes and existing narrow single-application behavior unchanged.
- Measure the focused two-application response against the under-20-second target after implementation; do not add a timeout or claim the target is met without measurement.

## Status During Task 5 (2026-12-03)

- Tasks 1–4 are implemented in commits `7f9551d`, `4420a76`, and `783e569`, following the earlier guide/catalog foundation. The user-approved direct Change Notice `number` → SAP `materialDocument` path and no-threshold/all-candidate fuzzy policy are reflected in the catalog and resolver.
- Final answer assembly now rejects model-generated impacts unless each impact resolves to an accepted graph claim or a validated Windchill-SAP mapping with matching evidence and source provenance. The Part-to-Material path also supports source-authoritative `part-occurrence` and `source-representation` endpoint kinds.
- The stock fact service associates separate `stock-metric` entities with resolved Materials only when the metric's source-native-ID prefix exactly matches a source-authoritative SAP Material-number fact. It emits a distinct Part-to-stock-metric mapping so the .NET context compiler's entity-binding guard can admit the stock fact without weakening validation.
- A direct identity question initially had no workload fields and fell back to broad graph retrieval. The workload classifier now recognizes cross-application “matches” language and plans `windchill.part.identity` plus `sap.material.material-number`; the focused .NET `QuestionPlanningTests` pass 37/37.
- A second replay exposed that non-stock identity mappings were labelled `WC_SAP_PART_TO_STOCK`. The factual-evidence service now labels those mappings `WC_SAP_PART_MATERIAL`; its structured-fact projection suite passes 31/31.
- The focused catalog/resolver/retrieval frontend suite passed 55/55 before the latest identity-rule fix; the updated structured-fact suite passes 31/31. Targeted ESLint passes. The frontend build remains pending; avoid building while the development server owns the shared `.next` directory.
- A linked browser replay returned blocked stock `0` for Material `MAT7893`, with SAP Material and stock-metric citations, in 5.3 seconds. Retrieval took 192 ms and the compiled context contained two facts from SAP and Windchill. This verifies the latency target for one linked sample only.
- After the planner and mapping corrections, the direct Part identity question returned Material `MAT7893` with relationship/source citations in 7.3 seconds (7.09 seconds API). Logs show narrow fact retrieval (135 ms), context `Ready`, graph retrieval deferred as `NARROW_WORKLOAD_EVIDENCE_SUFFICIENT`, and one model call at 4.45 seconds. This is a second linked sample under 20 seconds, not a general latency guarantee.
- The failed identity replay after only the planner change took 28.8 seconds: a 13,286-token prompt led to a 21.1-second model call and an unverified relationship claim. The wrong stock-rule label was captured by a failing regression before correction; the successful replay follows the identity-rule fix.
- The separate all-plants question returned stock `0` at plant `1001` in 8.4 seconds. It had 0 source-evidence passages; only plant `1001` is represented in the active snapshot, so this does not verify multiple live plant rows. Service regression coverage verifies preservation of all plant rows and exclusion of unrelated stock records.
- The unknown-Part question correctly returned “No exact entity ID matched in this investigation” in 3.0 seconds before retrieval. Competing-candidate, source-passage, multi-plant live answers, Change Notice movement, and taxonomy cases remain open. The live Part’s resolution used fuzzy fallback; no exact shared identity or `preferredProductId` match was demonstrated.
- Earlier `ImpactAnswerServiceTests` passed 104/104. The runtime and API builds succeeded with existing dependency-source and analyzer warnings; do not treat those earlier runs as validation of later frontend-only edits.
- Preserve unrelated dirty worktree changes. No commit was created for the latest resolver, stock-metric, or documentation updates.

## Review Focus

- Part and Material identity fields and shared `preferredProductId` values resolve the related SAP record(s), including when native identifier values differ — test exact identity-field and shared-key cases in Tasks 3 and 4.
- Fuzzy candidates are eligible only after exact keys and accepted relationship evidence fail to resolve the target; retain low-scoring and competing candidates without thresholds or ranking — test this behavior in Tasks 2, 3, and 4.
- One Part mapped to multiple Materials and multiple plant stock rows must retain every supported result — test one-to-many and plant preservation in Task 4.
- Equal `preferredProductId` values are an approved product-record join — test catalog strategy in Task 2 and all matching records in Task 4.
- A Change Notice's affected-parts path may support an inferred causal relationship to SAP movements — test that the answer labels and cites the inference in Task 4.
- Similar product-view/material-type values must not be equated without an approved taxonomy — test the mapping-required guard in Tasks 2 and 4.
- Do not filter, rank, or cap fuzzy candidates by their scores.
- A `preferredProductId` match must bridge to SAP movements through the resolved Material's evidenced material number, not by comparing the shared key directly to a movement's material number.

---

### Task 1: Creating the base guide and executable catalog (completed)

**Status:** Completed in the earlier SDD run; commit range `dbc4661..59329ad`, focused catalog test reported 5/5 passing. This task established the five-rule foundation before high-confidence fuzzy matching was approved.

**Files:**
- Create: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`
- Create: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`

- [x] Add the human-readable guide and versioned five-rule catalog.
- [x] Add catalog contract coverage for stable rules, field IDs, Part/Material identity, shared `preferredProductId`, and taxonomy mapping requirements.
- [x] Run the focused catalog test; prior SDD report records 5/5 passing.

### Task 2: Updating the catalog for all-candidate fuzzy matching

**Files:**
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Relationships/WindchillSapRelationshipCatalogProvider.cs`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Relationships/WindchillSapRelationshipCatalogTests.cs`

**Interfaces:**
- Produces an updated `windchillSapRelationshipCatalog`, retaining the five stable rules and recording exact-first, all-candidate fuzzy matching for the Part/Material identity rule, plus direct Change Notice-number to SAP material-document mapping.
- Rule IDs: `WC_SAP_PART_MATERIAL`, `WC_SAP_PREFERRED_PRODUCT_CONTEXT`, `WC_SAP_PART_TO_STOCK`, `WC_CHANGE_TO_SAP_MOVEMENT`, and `WC_SAP_MATERIAL_TYPE_TAXONOMY`.
- Catalog field IDs must resolve in `factual-field-registry.v1.json`.
- Rule 1 uses `cross-application-product-identity-exact-then-fuzzy-all-candidates`; the .NET catalog provider must accept this value and continue rejecting graph-edge join strategies.
- Rule 1 records the PDF's project-level product-identity assumption and resolves target records using exact identity keys and accepted relationship evidence first, then retains all fuzzy candidates without score thresholds, ranking, or caps. Rule 2 joins on exact shared `preferredProductId`; Rule 3 traverses the product identity to SAP stock; Rule 4 supports direct Change Notice-number to SAP material-document matching and affected-part causal inference; Rule 5 requires a governed taxonomy mapping and is not raw value equality.

- [x] **Step 1: Write the failing catalog contract test**

Add `windchillSapRelationshipCatalog.test.ts` cases asserting that:
- the catalog has the five named rules exactly once;
- every referenced field ID exists in `factual-field-registry.v1.json`;
- rule 1 treats Windchill Part and SAP Material as identity-equivalent product records; and
- rule 2 uses exact shared `preferredProductId` values as a join key; and
- rule 1 retains every fuzzy candidate without thresholds, ranking, or caps; and
- rule 5 cannot resolve without a governed taxonomy mapping.
Add `WindchillSapRelationshipCatalogTests.cs` coverage asserting that the .NET provider accepts the updated Rule 1 strategy while continuing to reject alternative graph-edge join wording.

- [x] **Step 2: Run the test to verify it fails for the missing catalog**

Run: `cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~WindchillSapRelationshipCatalogTests" --logger "console;verbosity=minimal"`

Expected: FAIL because the existing catalog still declares the earlier calibrated fuzzy policy and does not declare the direct Change Notice-number mapping.

- [x] **Step 3: Implement the catalog and human-readable guide**

Update the typed `windchillSapRelationshipCatalog` and JSON data without replacing the five-rule foundation. Set Rule 1's `joinStrategy` to `cross-application-product-identity-exact-then-fuzzy-all-candidates`. Resolve exact identity keys, accepted relationship evidence, and shared `preferredProductId` first; then retain every fuzzy candidate from available identity fields with no score threshold, ranking, or cap. Update the .NET catalog provider's required strategy for Rule 1 while preserving its graph-join rejection. Set Rule 4's strategy to `change-notice-number-to-material-document-or-affected-part-path` and include both Change Notice number and SAP material-document field IDs. Keep these factual-field IDs:
- Rule 1: `windchill.part.identity`, `windchill.part.native-id`, `windchill.part.number`, `sap.material.material-number`.
- Rule 2: `windchill.part.preferred-product-id`, `sap.material.preferred-product-id`.
- Rule 3: the Rule 1 path plus `sap.stock.blocked`, `sap.stock.inventory-value`, `sap.stock.physical`, `sap.stock.quality-inspection`, `sap.stock.restricted-use`, `sap.stock.returns`, `sap.stock.in-transfer`, `sap.stock.unrestricted`, `sap.stock.valuated-quantity`, `sap.stock.plant`, `sap.stock.value`, `sap.stock.unit`, `sap.stock.currency`, `sap.stock.data-source`, `sap.stock.fallback-active`, `sap.stock.snapshot-captured-at`, and `sap.stock.record-kind`.
- Rule 4: `windchill.change-notice.number`, `windchill.change-notice.affected-parts`, `sap.material-movement.material-document`, `sap.material-movement.movement-type`, `sap.material-movement.posting-date`, `sap.material-movement.quantity-delta`, `sap.material-movement.inventory-value-delta`, `sap.material-movement.unit`, and `sap.material-movement.currency`.
- Rule 5: `windchill.part.product-view`, `windchill.part.material-composition`, and `sap.material.material-type`.

The guide must explain each rule's evidence status and limits, cite the supplied PDF title/revision, and state that it does not supply record-level mappings. Do not put the full PDF or guide into every prompt.

- [x] **Step 4: Run the catalog test to verify it passes**

Run: `cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`

Expected: both commands PASS, including registry coverage, identity-equivalence/shared-key assertions, fuzzy-fallback policy assertions, and .NET catalog validation.

- [x] **Step 5: Commit the guide, catalog, and test**

```bash
git add OrchestrationPlatform/docs/windchill-sap-relationship-guide.md OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts OrchestrationPlatform/Lattice.AI.Runtime/Relationships/WindchillSapRelationshipCatalogProvider.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/Relationships/WindchillSapRelationshipCatalogTests.cs
git commit -m "feat: define Windchill SAP relationship catalog"
```

### Task 3: Resolving Part-to-Material targets in the accepted snapshot

**Files:**
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`

**Interfaces:**
- Consumes `readonly IntelligenceEntity[]`, `readonly GenericFactV1[]`, and a plan containing `linkedEntityIds`, `exactIdentifiers`, and `fieldIds`.
- Produces `resolveWindchillSapFactScope(entities, projectedFacts, plan)` with `targetEntityIds`, `candidateEntityIds`, `matches`, `fuzzyCandidates`, `catalogVersion`, `resolverVersion`, and `resolutionState` (`resolved`, `unresolved`, or `not-applicable`). Each match contains source/target canonical entity IDs, source/target field paths and original values, `matchMethod` (`identity-exact`, `preferred-product-id`, `accepted-evidence`, or `fuzzy-field-mapping`), an optional descriptive fuzzy score, and evidence/citation IDs. Preserve every fuzzy candidate and its evidence; all candidate targets remain eligible for requested SAP-fact retrieval. Never enumerate every SAP Material unless it actually has a candidate identity field.
- Export `WindchillSapFactScopePlan` with readonly string arrays for `linkedEntityIds`, `exactIdentifiers`, and `fieldIds`, plus optional prevalidated `acceptedRelationshipEvidence`. Import `IntelligenceEntity` from `contracts/intelligence-v1` and `GenericFactV1` from `contracts/factual-evidence-v1`.
- Each prevalidated relationship entry contains source/target entity IDs, the stable catalog `ruleId`, source/target paths and original values, evidence IDs, and citation IDs. The resolver trusts this input only as a prevalidated relation and preserves every supplied target.
- Resolve only within the active accepted snapshot and selected Windchill/SAP endpoints. Use exact identity keys, exact shared `preferredProductId`, and accepted relationship evidence first; apply fuzzy field mapping only when those do not resolve the link.
- Fuzzy evidence records the compared identity field paths, original values, score, and resolver/catalog version. Application co-presence alone is never evidence. Keep all fuzzy candidates and supported one-to-many results; do not threshold, rank, or cap them.

- [x] **Step 1: Write failing resolver tests**

Add cases asserting:
- exact shared identity fields and exact shared `preferredProductId` resolve the expected SAP Material;
- every fuzzy candidate, including low-scoring and competing targets, is retained when exact keys and accepted relationship evidence are unavailable;
- application co-presence without matching evidence does not resolve a Part-to-Material relationship;
- all SAP Material targets supported by accepted one-to-many evidence are retained; and
- each resolution carries the source/target paths, original values, method, and score needed to explain and cite the match.

- [x] **Step 2: Run the resolver tests to verify they fail**

Run: `cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`

Expected: FAIL because a query-scoped Part-to-Material resolver that retains all fuzzy candidates does not exist.

- [x] **Step 3: Implement the query-scoped resolver**

Implement `resolveWindchillSapFactScope(entities: readonly IntelligenceEntity[], projectedFacts: readonly GenericFactV1[], plan: WindchillSapFactScopePlan)` in the resolver module. Restrict candidates to source-authoritative Windchill Part and SAP Material entities in the accepted snapshot. Apply exact identity and `preferredProductId` joins plus accepted relationship evidence first; then retain every fuzzy candidate from available product identity fields without thresholds, ranking, or caps. Return canonical SAP entity IDs and match evidence, including original compared values and descriptive scores. Never synthesize a link from endpoint co-presence.

- [x] **Step 4: Run resolver tests to verify they pass**

Run: `cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`

Expected: PASS for exact, preferred-product, all-candidate fuzzy, no-candidate, and supported one-to-many cases.

- [x] **Step 5: Commit the resolver**

```bash
git add OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.ts OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts
git commit -m "feat: resolve fuzzy Windchill SAP product links"
```

### Task 4: Retrieving linked SAP facts with relationship proof

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.ts`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes the `resolveWindchillSapFactScope` result from Task 3, selects SAP facts only by resolved canonical entity IDs and requested SAP field IDs, and excludes unrelated SAP Materials.
- `FactEvidenceServiceResponse.evidence` carries `relationshipMappings` and a `relationshipResolution` object (`resolutionState`, `candidateEntityIds`, `fuzzyCandidates`, `catalogVersion`, `resolverVersion`) with the same snapshot and authorization bindings as its facts. Each mapping preserves rule, source/target canonical IDs, source/target field paths and exact values, match method/score, evidence IDs, and citation IDs.
- `createFactualEvidenceService` uses the resolver's all-candidate policy without calibration options or threshold configuration.
- `FactEvidenceRetrievalResult` gains optional `RelationshipMappings` and relationship-resolution properties. `WindchillSapRelationshipMappingEvidence` carries resolution method/score, compared field paths/values, and catalog/resolver version. Carry all candidate IDs and their evidence into the query-selected relationship context; never include unrelated SAP endpoints. `ImpactAnswerService.CreateCompilationInput` merges bound relationship evidence into the existing relationship mappings before context compilation, including on the narrow-first path. The current retriever already validates investigation, snapshot/source version, ontology version, authorization decision, request ID, and trace ID; reject mappings if their own binding does not match that result.
- Only use an identity match as a retrieval target when its source and target values carry source-authoritative evidence IDs and citations. Preserve the proof separately from the requested SAP facts so the relationship mapping remains validatable without broadening the fact-field request.

- [x] **Step 1: Write failing factual-retrieval tests**

Add cases asserting:
- a Part resolved by the Task 3 resolver retrieves only SAP stock facts for every related Material, including distinct plants;
- unrelated SAP Materials are excluded;
- the original Windchill exact identifier is not incorrectly applied to linked SAP fact identifiers;
- Rule 2 expands the target set using shared `preferredProductId`;
- all fuzzy-only candidates resolve as query targets and retain their score/method; requested SAP facts from every candidate are preserved without score-based filtering, ranking, or caps;
- direct Change Notice-number to material-document matching retrieves the requested movement facts and retains its relationship evidence;
- Rule 4 follows affected-part and Material-to-movement evidence and can carry a clearly labeled causal inference; and
- Rule 5 does not equate raw product-view/material-composition values with SAP material type without a governed mapping.

- [x] **Step 2: Run the factual-retrieval tests to verify they fail**

Run: `cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

Expected: FAIL because linked SAP entity IDs are not expanded from the Windchill subject and related facts are still filtered by the original exact identifier.

- [x] **Step 3: Integrate the Task 3 resolver result**

Call `resolveWindchillSapFactScope` once for the accepted snapshot and selected Windchill Part. Use its resolved canonical SAP entity IDs to expand only the requested SAP facts, and carry its relationship match evidence unchanged. For movement queries, follow the Rule 4 affected-parts path to related Materials and SAP movements, allowing an evidence-backed causal inference. Do not duplicate the resolver's matching logic or broaden to all SAP facts when no corresponding SAP record is found or the relationship is ambiguous.

- [x] **Step 4: Integrate expanded IDs without changing single-app filtering**

Update `retrieveFacts` so source-side exact identifiers retain their current behavior, while related target facts are selected by validated canonical entity IDs and requested SAP field IDs. Do not apply a Windchill identifier directly to SAP facts. Preserve plant dimensions and every supported fact. Populate `authoritativeEntityIds` from the returned fact source entities and attach only the relationship evidence that justified those targets, including fuzzy match method/score where used.

- [x] **Step 5: Carry relationship evidence through narrow-first compilation**

Add the optional relationship-evidence payload to `FactEvidenceRetrievalResult`. In `ImpactAnswerService.CreateCompilationInput`, merge its relationships, paths, chains, and sources with graph evidence only after validating investigation, snapshot, ontology/catalog version, authorization decision, request ID, and trace ID. Add a C# regression proving a narrow cross-application answer includes both the SAP fact and its relationship proof without requiring a second broad graph retrieval. Ensure an unresolved relation produces an explicit no-link warning and no SAP fact claim.

- [x] **Step 6: Run the focused TypeScript and .NET tests**

Run:
`cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`

Run:
`dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"`

Expected: PASS; unrelated SAP facts remain excluded, narrow single-application fact behavior is unchanged, and relationship/fact bindings are enforced.

- [x] **Step 7: Commit query-scoped retrieval and evidence transport**

```bash
git add OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.ts OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs
git commit -m "feat: retrieve SAP facts through approved relationships"
```

### Task 5: Verifying the five-rule pilot end to end

**Files:**
- Test: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/impact-evidence-service.test.ts`
- Test: focused browser replay using the shared Lattice app and source-authoritative Windchill/SAP entities in the active accepted investigation

**Interfaces:**
- Validates the unchanged answer-v2 schema, all five catalog behaviors, and the end-to-end relation/fact provenance path.
- The performance target is measured from request submission through completed answer; it is not implemented as a timeout.

- [x] **Step 1: Run the focused frontend regression set**

Run:
`cd OrchestrationPlatform\frontend; npm test -- features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts features/lattice-next/tests/impact-evidence-service.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

Expected: PASS.

- [ ] **Step 2: Build the frontend and run the focused .NET regression set**

Run: `cd OrchestrationPlatform\frontend; npm run build`

Run:
`dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"`

Expected: both commands pass.

- [ ] **Step 3: Complete live replays for linked and unresolved two-application questions**

Use the browser against an accepted investigation containing source-authoritative Windchill and SAP product records. The linked blocked-stock replay is complete for one single-plant sample: it returned `0` in 5.3 seconds with SAP citations. Continue by verifying all supported plant dimensions, relation status/provenance, and citations in the answer. Also replay:
- a Part with no corresponding SAP record and verify the answer reports the gap without unrelated SAP facts;
- a fuzzy-only Part/Material pair and verify every candidate resolves with match method/score provenance and every requested fact is retained; and
- multiple competing fuzzy Materials and verify no candidate is ranked, dropped, or silently selected.

Record end-to-end durations and confirm the linked case completes in less than 20 seconds. Do not claim the target is met without a real linked replay.

