# Windchill–Codebeamer Copilot Pipeline Implementation Plan

> **Superseded behavior:** The original plan below required exact URI matching.
> The current field-wiring behavior is defined in the updated design spec and
> [wiring reference](../../windchill-codebeamer-copilot-wiring-reference.md).

> **For agentic workers:** REQUIRED SUB-SKILL: Use `subagent-driven-development` (recommended) or `executing-plans` to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build a pair-specific Windchill Part → Codebeamer Requirement pipeline that answers from explicit link evidence and completes each approved end-to-end replay in under 20 seconds.

**Architecture:** Follow the WC→SAP pipeline boundaries—question planning, exact source/target resolution, query-scoped fact retrieval, evidence-preserving .NET context construction, and answer validation—without importing the universal/legacy relationship engine or its catalog. Use authoritative Windchill resource URIs and Codebeamer reference values as the only relationship evidence; keep all matching Requirements and requested facts.

**Tech Stack:** TypeScript/Vitest, Python/pytest, C#/.NET 10/xUnit, existing Windchill and Codebeamer extractors, factual field registry, and Copilot answer-v2 pipeline.

**Spec:** `docs/superpowers/specs/2026-12-08-windchill-codebeamer-pipeline-design.md`

## Global Constraints

- Relationship direction is Windchill Part → Codebeamer Requirement.
- Match only the exact authoritative `properties.windchillResourceUri` against `properties.oslcTraceLinkTargetUris` or `properties.externalReferences`.
- Never synthesize a Windchill URI from a part OID, native ID, or display number.
- Never equate Windchill and Codebeamer native IDs, infer from co-occurrence, or fuzzy-match across applications.
- Return every explicitly linked Requirement; do not rank, cap, or silently omit matches.
- For a generic “which requirements?” question, return `requirement.native-id` and `requirement.title`; retrieve other facts only when requested.
- Keep unresolved relationship results unresolved; do not fall back to broad Codebeamer retrieval.
- Do not modify WC→SAP behavior or use `plm-brain/universal` relationship code as the implementation base.
- The 20-second target is measured across the complete Copilot request, not by adding a timeout or measuring only one phase.
- Validate a fixed suite of 20 relationship questions: 10 easy, 5 medium, and 5 hard. The minimum acceptance bar is 10/10 satisfactory easy answers and at least 4/5 satisfactory medium answers; target 20/20.
- Restart both the API/backend and frontend servers before live replay, keep both server shells under observation, and record each response, quality assessment, and full-request latency.

## Review Focus

- Missing or synthesized Windchill URI: `test_requirements_extractor_preserves_authoritative_resource_uri` must prove the URI is source-provided and absent URI stays absent.
- Missing, malformed, or non-string Codebeamer references: `test_projects_only_valid_reference_uris` must prove invalid values cannot create a link.
- Multiple links and duplicate evidence paths: `test_resolves_all_targets_and_retains_both_evidence_paths` must prove no target is dropped and duplicate target identity does not duplicate the Requirement.
- Source-shape variation and unlike native IDs: `test_selects_windchill_part_without_cross_system_native_id_match` must prove source selection does not turn a Windchill ID into a Codebeamer match.
- Missing requested facts on a selected Requirement: `test_preserves_partial_completeness_and_evidence` must prove the answer cannot imply complete fact coverage.

---

### Task 1: Project authoritative relationship evidence

**Files:**
- Inspect; modify only if the source payload or a documented source query can provide an authoritative URI: `windchill_extractor/requirements_extractor.py`
- Test: `windchill_extractor/test_requirements_extractor.py`
- Modify: `OrchestrationPlatform/frontend/types/windchill-requirements.ts`
- Modify: `OrchestrationPlatform/frontend/app/api/engineering/intelligence/windchill/route.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/source-adapters/windchill-part-identity.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/windchill-resource-uri-projection.test.ts`
- Inspect; modify only if explicit URI fields are dropped: `OrchestrationPlatform/Orchestration.API/Engineering/Adapters/Codebeamer/CodebeamerEngineeringAdapter.cs`
- Inspect; modify only if the source response does not preserve explicit URI fields: `codebeamer_extractor/src/codebeamer_extractor/models.py`
- Test: `codebeamer_extractor/tests/test_enrichment_v2.py`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/engines/project-codebeamer-intelligence.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/codebeamer-relationship-projection.test.ts`

**Interfaces:**
- Consumes: Actual Windchill requirements-extractor output and existing Codebeamer `liveEnrichment` relation payload.
- Produces: Windchill Part entities with source-authoritative `properties.windchillResourceUri`; Codebeamer Requirement entities with reference URI arrays and source-specific evidence/provenance.

- [x] **Step 1: Add an extractor regression test** named `test_requirements_extractor_preserves_authoritative_resource_uri`. Assert a source-provided URI is returned unchanged and a payload without one does not manufacture a URI from `id`, `number`, or another identifier; if Windchill has no documented way to return the URI, preserve the unresolved result instead of fabricating one.
- [x] **Step 2: Run the focused Python test** with `pytest windchill_extractor/test_requirements_extractor.py -k resource_uri -q`. Confirm it fails before implementation.
- [x] **Step 3: Verify the source payloads, then project the evidence.** For Windchill, pass through a resource URI only if the OData payload provides one (for example an actual entity URI field); if it does not, use a documented source property/query or leave the relationship unresolved. For Codebeamer, inspect the raw item and relations payloads; its extractor models already allow additional source fields, so change them only if a real URI field is being dropped. The C# adapter and frontend extraction request already carry `liveEnrichment`; change them only if verification shows they discard required data. Project only actual URI values to the agreed property names and retain their source evidence. Do not convert generic `traced-to` edges or item IDs into relationship URIs.
- [x] **Step 4: Add focused projection tests** proving the Windchill source URI is attached only to the source-authoritative Part entity, Codebeamer reference arrays retain their URI strings, and malformed/non-string values cannot become links.
- [x] **Step 5: Run focused projection checks**:
  - `pytest windchill_extractor/test_requirements_extractor.py -k resource_uri -q`
  - `pytest codebeamer_extractor/tests/test_enrichment_v2.py -k reference_uri -q`
  - `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/tests/windchill-resource-uri-projection.test.ts features/lattice-next/tests/codebeamer-relationship-projection.test.ts`
  Confirm all focused tests pass.

### Task 2: Plan WC→Codebeamer questions and define the pair rule

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-catalog.ts`
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-catalog.json`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Relationships/WindchillCodebeamerRelationshipCatalog.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Relationships/WindchillCodebeamerRelationshipCatalogProvider.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Relationships/WindchillCodebeamerRelationshipCatalogTests.cs`

**Interfaces:**
- Consumes: The registered Windchill Part selectors and Codebeamer Requirement fact fields from `factual-field-registry.v1.json`.
- Produces: A WC→Codebeamer workload plan containing Windchill Part identity needs, the requested Codebeamer fact fields, and a versioned pair-specific rule using canonical type `ENGINEERING_PART_GOVERNED_BY_REQUIREMENT`.

- [x] **Step 1: Add `QuestionPlanningTests` cases** for a generic “which requirements are linked to Windchill Part …?” question and a question explicitly asking for status. Assert the generic plan includes `requirement.native-id` and `requirement.title`, while the status plan additionally includes `requirement.status`; both include Windchill Part identity needs and no unrelated Codebeamer fields.
- [x] **Step 2: Run the focused planner test** with `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests"`. Confirm the new cases fail before implementation.
- [x] **Step 3: Add the pair-specific catalog and planner branch.** Store the two URI mapping paths, canonical relationship type, and catalog version in one pair-specific JSON resource under factual retrieval; import it from TypeScript and embed that same file from the Runtime project. Keep relationship intent detection pair-specific; do not import the universal catalog or add fuzzy-resolution policy.
- [x] **Step 4: Add catalog tests** proving both URI paths and the canonical type/version are present and that the pair rule is not enabled for other application pairs.
- [x] **Step 5: Run the focused planner and catalog tests** with the same project and filter `FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~WindchillCodebeamerRelationshipCatalogTests`. Confirm they pass without changing existing WC→SAP expectations.

### Task 3: Resolve exact links and retrieve scoped Requirement facts

**Files:**
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-evidence-v1.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

**Interfaces:**
- Consumes: The Task 1 projected entities/evidence and Task 2 pair rule and planned field IDs.
- Produces: A resolver result with all exact linked Requirement entity IDs, the matched URI fields/values, both sides’ evidence and citations, resolution state, and catalog/resolver versions; factual retrieval returns only those targets and requested fields.

- [x] **Step 1: Add resolver tests** named `test_resolves_all_targets_and_retains_both_evidence_paths`, `test_selects_windchill_part_without_cross_system_native_id_match`, and `test_unmatched_or_missing_uri_stays_unresolved`. Assert exact URI equality, preservation of every linked target, no Windchill-native-ID-to-Codebeamer-native-ID join, and no broad fallback.
- [x] **Step 2: Run the new resolver test file** with `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts`. Confirm it fails before implementation.
- [x] **Step 3: Implement the pair-specific resolver.** Select source candidates from Windchill entities carrying the registered Part identity fields; include revision, occurrence, or representation entities only when the projected entity identifies that Part. Compare the authoritative URI only against the two agreed Codebeamer reference properties, retain each matching evidence path, and deduplicate only duplicate Requirement entities—not their evidence. Do not import the WC→SAP resolver or universal relationship code.
- [x] **Step 4: Add a WC→Codebeamer branch to `factual-evidence-service.ts`.** Retrieve registered facts only for resolved Requirement IDs and the workload’s requested field IDs; preserve fact/evidence/source provenance and expose the pair-specific mapping result through the factual-evidence contract.
- [x] **Step 5: Run the resolver and structured-fact tests** with `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`. Confirm multiple target facts and their evidence survive retrieval.

### Task 4: Carry WC→Codebeamer evidence through .NET context and answer validation

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillCodebeamerRelationshipContext.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillCodebeamerRelationshipContextBuilderTests.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillCodebeamerRelationshipContextBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: Task 3’s pair-specific resolution and mapping evidence, bound to the current investigation snapshot, request/trace, and authorization decision.
- Produces: `WindchillCodebeamerRelationshipMappingEvidence`, `WindchillCodebeamerRelationshipResolutionEvidence`, and `WindchillCodebeamerRelationshipContextBlock`; the latter is built by `WindchillCodebeamerRelationshipContextBuilder.Build(QuestionWorkloadPlan? workload, ContextPackage context)` and preserves relationship evidence separately from Codebeamer facts. Existing WC→SAP context properties remain unchanged.

- [x] **Step 1: Add builder and context tests** proving mappings with missing source/target evidence, citations, authority, investigation binding, or authorization binding are rejected; valid mappings preserve every target and evidence path; missing requested facts remain partial rather than complete.
- [x] **Step 2: Run focused context tests** with `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests"`. Confirm the new expectations fail before implementation.
- [x] **Step 3: Add distinct WC→Codebeamer evidence and context properties** named `WindchillCodebeamerRelationshipMappings`, `WindchillCodebeamerRelationshipResolution`, and `WindchillCodebeamerRelationshipContext`. Do not reuse the SAP-typed `RelationshipMappings` field or rename existing SAP types. Bind and validate new mapping data against the request snapshot and authorization context before compilation.
- [x] **Step 4: Add sibling pair-specific mapping, resolution, and context-block contracts** in `WindchillCodebeamerRelationshipContext.cs`, following the WC→SAP evidence shape but using Codebeamer-specific types and application names.
- [x] **Step 5: Build and serialize the pair-specific context in `ContextCompiler` and `ApplicationAnswerPackBuilder`.** Include selected Codebeamer facts and all supported source passages/evidence, and keep the answer-v2 output shape unchanged.
- [x] **Step 6: Update `ImpactAnswerService` validation/guidance** so unresolved links cannot trigger broad retrieval and the model is instructed to report only the exact selected Requirements and supplied facts.
- [x] **Step 7: Run focused runtime regressions** with `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"`. Confirm the new pair tests and existing WC→SAP tests pass.

### Task 5: Verify integrated answers, latency, and operating guidance

**Files:**
- Create: `OrchestrationPlatform/docs/windchill-codebeamer-copilot-wiring-reference.md`
- Create: `OrchestrationPlatform/docs/windchill-codebeamer-copilot-question-set.md`
- Create: `OrchestrationPlatform/docs/windchill-codebeamer-copilot-test-log.md`
- Test/replay fixtures: Existing WC→Codebeamer Copilot and investigation replay harnesses

**Interfaces:**
- Consumes: The completed pipeline and existing end-to-end replay fixtures.
- Produces: A fixed 20-question suite (10 easy, 5 medium, 5 hard), recorded answer-v2 replays, measured latency, and documented support/limitations for WC→Codebeamer.

- [x] **Step 1: Run focused frontend, backend, and extractor suites**:
  - `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/tests/windchill-resource-uri-projection.test.ts features/lattice-next/tests/codebeamer-relationship-projection.test.ts features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
  - `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~WindchillCodebeamerRelationshipCatalogTests|FullyQualifiedName~WindchillCodebeamerRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"`
  - `pytest windchill_extractor/test_requirements_extractor.py`
  - `pytest codebeamer_extractor/tests/test_enrichment_v2.py`
- [x] **Step 2: Create and review the fixed 20-question suite** with exactly 10 easy, 5 medium, and 5 hard Windchill Part → Codebeamer Requirement prompts, each tied to available source facts and an explicit expected-answer rubric. Include generic ID/title, requested facts, multiple links, unresolved links, missing facts, and broader multi-requirement questions without assuming unsupported source relationships.
- [x] **Step 3: Restart both servers** using the repository’s documented API/backend and frontend commands. Keep both server shells attached and monitor their startup and runtime output; verify each is responsive before replay. Do not kill unrelated processes or hide server errors.
- [x] **Step 4: Replay all 20 questions through Copilot** and append the exact prompt, response, evidence/quality assessment, failure reason, and end-to-end elapsed time to `windchill-codebeamer-copilot-test-log.md`. Check correctness against source evidence, completeness of linked targets, requested-field precision, answer-v2 shape, and whether the full request finished in under 20 seconds.
- [x] **Step 5: Patch failures and rerun affected questions.** Use observed failures to identify whether the fault is source extraction, planning, resolution, scoped retrieval, context projection, or synthesis; make the smallest targeted change, rerun the relevant automated tests, then repeat failed live questions and update the log. Continue until all 10 easy and at least 4 of 5 medium questions are satisfactory; continue toward 20/20 where source evidence supports it. Do not mark an unsupported answer satisfactory.
- [x] **Step 6: Update the wiring reference** with the pair-specific flow, required source URI/reference payloads, default ID/title behavior, unresolved behavior, test commands, and measured end-to-end results. Do not document unsupported URI synthesis or universal relationship components as dependencies.
