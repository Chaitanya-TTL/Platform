# Windchill-SAP Relationship Context Block Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add query-selected Windchill-SAP relationship context to direct and map/reduce answers without using Lattice graph relationships or losing factual evidence.

**Architecture:** Keep one versioned JSON catalog as the rule source for the existing TypeScript catalog and the .NET runtime. Build a rule-specific context block from the workload plan, factual records, Part/Material identity fields, shared `preferredProductId`, and accepted relationship evidence; carry it through direct, map, partition, and reduce stages. When no corresponding SAP record can be resolved, mark the relationship unresolved rather than selecting an unrelated record.

**Tech Stack:** .NET 10, C#, System.Text.Json, TypeScript, Vitest, xUnit.

**Spec:** [2026-12-02-windchill-sap-relationship-context-design.md](../specs/2026-12-02-windchill-sap-relationship-context-design.md)

## Global Constraints

- Do not use or modify Lattice graph relationship arrays, graph evaluation, or graph persistence.
- The five catalog rules are project-approved relationship semantics. Treat Part and Material identifiers as identity-equivalent product views and use available identity fields and shared `preferredProductId` values to resolve corresponding records.
- Do not create links from fuzzy matching, co-presence alone, or LLM inference.
- Preserve exact values, dimensions, provenance, citations, conflicts, and all relevant records; add no relationship-specific caps or lossy merges.
- Keep answer-v2 fields and existing narrow single-application behavior unchanged.
- Do not add a timeout or new dependency. Treat under 20 seconds as a measured end-to-end target, not a timeout.

## Review Focus

- A two-application request selects only rules whose source applications and factual fields match; a narrow single-application request gets no relationship block. Test in `WindchillSapRelationshipContextBuilderTests` and `PromptAssemblerTests`.
- An absent corresponding SAP record or an ambiguous/conflicting relationship yields unresolved/ambiguous status and no unsupported SAP fact claim. Test in `WindchillSapRelationshipContextBuilderTests` and `PromptAssemblerTests`.
- One-to-many mappings retain every target and all associated SAP stock/movement rows, dimensions, and citations in source order. Test in `WindchillSapRelationshipContextBuilderTests`, `ApplicationAnswerPackBuilderTests`, and `CompactApplicationAnswerPackSerializerTests`.
- Shared preferred-product joins, inferred Change Notice-to-movement causality, source-authoritative stock, and mapping-required taxonomy rules retain their distinct statuses and restrictions. Test in `WindchillSapRelationshipCatalogTests` and `WindchillSapRelationshipContextBuilderTests`.
- Map partitioning and compact alias restoration preserve the selected rule block and every relevant fact/evidence reference. Test in `ApplicationAnswerPackBuilderTests`, `CompactApplicationAnswerPackSerializerTests`, and `PromptAssemblerTests`.

---

### Task 1: Share the Versioned Relationship Catalog

**Files:**
- Create: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Relationships/WindchillSapRelationshipCatalog.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Relationships/WindchillSapRelationshipCatalogProvider.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Relationships/WindchillSapRelationshipCatalogTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Produces canonical JSON catalog version `windchill-sap-v2` with the five existing stable rule IDs and revised join semantics.
- Produces `WindchillSapRelationshipCatalogProvider.GetRequired() -> WindchillSapRelationshipCatalog` and `Parse(Stream) -> WindchillSapRelationshipCatalog`, loading and validating the same embedded JSON consumed by the TypeScript module.
- Rule 1 uses the Part/Material product identity fields and shared `preferredProductId`; dependent stock/movement paths use the resolved product records. Lattice graph relationships remain outside this pilot.

- [ ] **Step 1: Write failing catalog contract tests**

Add a Vitest assertion for the five stable IDs, rule order-independent uniqueness, and rule-specific statuses. Assert the Part/Material identity and shared `preferredProductId` joins are enabled, Change-to-Movement permits labeled causal inference, and material type remains mapping-required.

Add an xUnit test that `GetRequired()` returns the same five IDs/statuses from the embedded JSON and `Parse(Stream)` rejects missing, duplicate, or unsupported rule entries.

- [ ] **Step 2: Run the tests and verify the missing shared contract fails**

Run from `OrchestrationPlatform\frontend`:

```powershell
npm test -- features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts
```

Run from `OrchestrationPlatform`:

```powershell
dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~WindchillSapRelationshipCatalogTests" --no-restore
```

Expected: the tests fail because the TypeScript catalog is still an independent object and no .NET provider exists.

- [ ] **Step 3: Make the JSON the single catalog source**

Move the current five rule records and provenance into the versioned JSON file. Keep the existing TypeScript exports and types in the `.ts` module, importing the JSON rather than duplicating rule values. Preserve all five rule IDs, field IDs, evidence statuses, cardinalities, permitted uses, limitations, and PDF provenance. Encode the Part/Material identity fields, shared `preferredProductId` join, and evidence-backed Change Notice-to-movement causal inference.

- [ ] **Step 4: Add the typed .NET catalog provider**

Implement `WindchillSapRelationshipCatalogProvider.GetRequired()` to open the JSON resource embedded from the canonical frontend catalog path and pass it to `Parse(Stream)`. Validate the version, five unique supported rule IDs, non-empty required metadata, and the absence of graph-edge join strategies. Throw `InvalidDataException` for invalid catalog data; do not silently substitute defaults.

- [ ] **Step 5: Run both catalog test targets**

Run the Vitest and xUnit commands from Step 2. Expected: both pass and return the same rule IDs and semantics.

- [ ] **Step 6: Align the guide with runtime behavior**

Update the guide to say that runtime requests receive only selected catalog entries; the full human-readable guide is not loaded into prompts. Keep the PDF provenance and the limitation that it contains no instance-level mappings.

- [ ] **Step 7: Commit the catalog contract**

```bash
git add OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.json OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/catalog/windchill-sap-relationship-catalog.ts OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Relationships/WindchillSapRelationshipCatalog.cs OrchestrationPlatform/Lattice.AI.Runtime/Relationships/WindchillSapRelationshipCatalogProvider.cs OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj OrchestrationPlatform/Lattice.AI.Runtime.Tests/Relationships/WindchillSapRelationshipCatalogTests.cs OrchestrationPlatform/docs/windchill-sap-relationship-guide.md
git commit -m "feat: share Windchill SAP relationship catalog"
```

### Task 2: Build the Rule-Selected Context Block

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillSapRelationshipContextBuilderTests.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`

**Interfaces:**
- Add `ContextPackage.RelationshipMappings`, defaulting to an empty list. Each mapping record contains `MappingId`, `RuleId`, source/target application and entity IDs, `EvidenceIds`, `CitationIds`, and provenance.
- Add `ContextCompilationInput.RelationshipMappings`, defaulting to an empty list, and copy it to `ContextPackage` during compilation. No graph relationship arrays may populate it.
- Add `WindchillSapRelationshipContextBuilder.Build(QuestionWorkloadPlan? workload, ContextPackage context) -> WindchillSapRelationshipContextBlock?`.
- Define `WindchillSapRelationshipMappingEvidence(MappingId, RuleId, SourceApplication, SourceEntityId, TargetApplication, TargetEntityId, EvidenceIds, CitationIds, Provenance)` and `WindchillSapRelationshipRuleContext(Rule, ResolutionStatus, Mappings, Facts)`.
- Define `WindchillSapRelationshipContextBlock(CatalogVersion, Rules)`; `Rules` is a list of the preceding per-rule records, and `Facts` are relevant `EngineeringFactEvidence` in source order.
- Add `ContextPackage.RelationshipContext`, nullable and defaulting to `null`; it is populated only by the context builder.
- `ResolutionStatus` is one of `resolved`, `unresolved`, `ambiguous`, `context-only`, or `mapping-required`.

- [ ] **Step 1: Write focused failing builder tests**

Cover: selection by the Windchill/SAP application pair plus matching catalog field IDs; no selection for narrow or nonmatching workloads; resolution by Part/Material identity fields and shared `preferredProductId`; resolved one-to-many matches with all target IDs; ambiguous conflicting matches; rejection of relationship evidence references whose evidence/citation IDs are absent from the package; and preservation of taxonomy restrictions.

Also add planner regressions for `What is the blocked stock for SAP material MAT7893 at plant 1001?`: resolve `sap.stock.blocked` as the requested fact without treating `sap.stock.plant` in `at plant 1001` as a second output field. A direct plant question must still resolve `sap.stock.plant`, and an explicitly conjoined stock-and-plant question must retain both requested fields.

- [ ] **Step 2: Run the builder tests and verify the missing types fail**

Run the planner regression first from `OrchestrationPlatform`:

```powershell
dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~QuestionPlanningTests" --no-restore
```

Expected: the new stock-plus-plant-filter case fails because the resolver returns no requested field IDs.

Then run the builder tests from `OrchestrationPlatform`:

```powershell
dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~WindchillSapRelationshipContextBuilderTests" --no-restore
```

Expected: compile/test failure because the context block and builder are not implemented.

- [ ] **Step 3: Define the typed mapping and context contracts**

Add the mapping evidence and per-rule context records to `WindchillSapRelationshipContext.cs`; add empty-by-default mapping collections to `ContextCompilationInput` and `ContextPackage`, and copy the proposed records through `ContextCompiler`. Keep these records separate from Lattice graph relationship IDs.

- [ ] **Step 4: Implement `Build` and preserve contextual-dimension field resolution**

Select rules using case-insensitive source-application matching and intersection of `QuestionWorkloadPlan.FieldIds` with catalog `factualFieldIds`. Include every matching fact already in the context. Resolve only mappings with matching rule/application identifiers and evidence/citation references present in the compiled package. Keep all valid one-to-many mappings in source order; mark absent evidence unresolved and conflicting evidence ambiguous. Never access or synthesize graph edges.

Update `FactFieldNeedResolver` so `sap.stock.plant` in an `at plant <value>` filter does not invalidate another requested stock field by triggering its conjunction requirement. A direct plant request still resolves the plant field, while explicit conjunctions continue to resolve all requested output fields.

- [ ] **Step 5: Run the builder tests**

Run the command from Step 2. Expected: all selection, unresolved, ambiguity, evidence-integrity, and source-order assertions pass.

- [ ] **Step 6: Commit the relationship context contract**

```bash
git add OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillSapRelationshipContextBuilderTests.cs
git add OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs
git commit -m "feat: build Windchill SAP relationship context"
```

### Task 3: Carry Relationship Context Through Direct and Map/Reduce Answers

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/CompactApplicationAnswerPackSerializer.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/CompactApplicationAnswerPackSerializerTests.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- `ImpactAnswerService` attaches the block built from `plannedScope.WorkloadPlan` and the compiled context to the direct-answer package, all relevant stages, and map/reduce ledger.
- `ApplicationAnswerPackBuilder` adds one dedicated cross-application relationship pack only when a relationship block is selected; existing per-application packs remain unchanged.
- The dedicated pack uses its relevant `Facts` and existing fact candidate IDs; the `RelationshipContext` carries rule metadata and mapping references separately, without treating rule IDs as factual IDs.
- Compact map payload carries the selected rule metadata and mapping references without replacing or aliasing rule IDs as factual IDs.
- `PromptAssembler` includes the block in direct, compact-map, and reduce user contexts. Its conditional system guidance treats catalog metadata as rule guidance, retrieved attributes as evidence, and missing mappings as unresolved.

- [ ] **Step 1: Write failing pipeline and preservation tests**

Assert direct, map, and reduce messages contain the selected relationship block and no block for narrow requests. Assert a relationship pack contains both applications' matching facts and evidence, partitioning retains every fact, compact encoding/restoration preserves all evidence/citation aliases, and unresolved mapping guidance uses the existing answer-v2 `warnings` field without changing the schema.

- [ ] **Step 2: Run the focused pipeline tests and verify they fail**

Run from `OrchestrationPlatform`:

```powershell
dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~CompactApplicationAnswerPackSerializerTests|FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~ImpactAnswerServiceTests" --no-restore
```

Expected: failures identify the missing relationship block in one or more direct/map/reduce contexts.

- [ ] **Step 3: Attach the selected block to the answer flow**

In `ImpactAnswerService`, build the block once from the planned workload and compiled context, then copy it to the ledger and all approved answer-stage packages. Leave requests with no selected rule unchanged.

- [ ] **Step 4: Add the relationship pack and preserve it in compact serialization**

When a block exists, make a dedicated cross-application pack containing its relevant source/target facts and evidence. Keep existing application packs and candidates. Ensure partitioning repeats the small rule block as needed and partitions factual records without dropping, merging, or reordering them. Encode the block and its explicit mapping references in the compact payload and preserve existing candidate/evidence/citation alias restoration.

- [ ] **Step 5: Add conditional prompt context**

Serialize the relationship block in direct, map, and reduce user contexts. Add concise conditional system guidance for selected rules only: respect their evidence status/limitations; resolve using identity fields and shared `preferredProductId`; label inferred Change Notice-to-movement causality; report unresolved/ambiguous state in `warnings`; and preserve SAP-owned stock/movement dimensions. Include added prompt tokens in existing estimation and partition checks.

- [ ] **Step 6: Run the focused pipeline tests**

Run the command from Step 2. Expected: direct/map/reduce and compact pack tests pass, while narrow-request tests confirm no relationship block is emitted and answer-v2 remains unchanged.

- [ ] **Step 7: Commit the pipeline integration**

```bash
git add OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/CompactApplicationAnswerPackSerializer.cs OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/CompactApplicationAnswerPackSerializerTests.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs
git commit -m "feat: carry Windchill SAP context through answers"
```

### Final Verification

- [ ] Run the focused TypeScript catalog test and the .NET catalog/context/pipeline tests from the task steps; expected: all pass.
- [ ] Build `Lattice.AI.Runtime` with `dotnet build Lattice.AI.Runtime\Lattice.AI.Runtime.csproj --no-restore`; expected: build succeeds.
- [ ] Replay a representative Part-to-stock question using identity fields or shared `preferredProductId`, and record end-to-end elapsed time; expected target: less than 20 seconds without a timeout. If the dataset contains no resolvable product records, record the latency target as not measurable and do not claim it passed.
