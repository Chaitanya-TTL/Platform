# WC→SAP Narration Grounding Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Keep WC→SAP narration limited to supplied business evidence and mark answers partial when explicitly requested activity sections lack evidence.

**Architecture:** Add a narration-specific prompt assembly path that projects selected facts into business fields while leaving deterministic facts and citations untouched. Compare explicitly requested activity domains with the deterministic sections already composed. Keep model narration enabled for partial answers and ground it in the supplied evidence and known linkage caveats.

**Tech Stack:** .NET 9, C#, System.Text.Json, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-10-wc-sap-narration-grounding-design.md`

## Global Constraints

- Scope only Windchill change facts to the selected part's accepted relationship path; do not change SAP relationship resolution, deterministic business fact values or citations, routing, classification, or map/reduce.
- Apply the compact projection only to the WC→SAP narration model request.
- Use the already composed sections and explicitly named requested activities to determine partial completeness; do not add a new model-based classifier.
- Do not add a model-output validator, claim checker, or secondary model call.

## Review Focus

- Fallback/source metadata must not be presented to the model as business activity; test that `Data source`, `Fallback active`, and provider/provenance details are absent from narration input.
- Business values and qualifiers must survive projection unchanged; test exact fact values, plant dimensions, units, currency, and observation dates.
- When a request explicitly asks for change, inventory, and accounting but only inventory is composed, test that the result is partial and names the missing requested activities.
- Unrelated Windchill notices or tasks must not enter the selected part's change section; test that only facts reached through the represented-by/affected-by/implements path are returned.
- A general impact question must not be marked partial solely because it does not request a specific activity section; test that unrequested sections are ignored.
- Relationship details must remain available only in the existing resolved relationship context; test that the model input retains the resolved SAP Material identity without internal evidence IDs.
- Partial answers must still use the existing narration path; test the narration request is made while the deterministic summary and known relationship caveats remain present.

---

### Task 1: Project narration-only business evidence

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/IPromptAssembler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/impact-task.md`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: `ImpactAnswerRequest`, the existing `ContextPackage` containing only selected facts and resolved relationship context, and the WC→SAP narration `PromptBundle`.
- Produces: `IPromptAssembler.AssembleNarration(ImpactAnswerRequest request, ContextPackage context, PromptBundle prompt, ModelConfiguration configuration) -> ModelRequest`.

- [ ] **Step 1: Add a failing `PromptAssemblerTests` case** that assembles narration with business facts plus stock metadata facts using field IDs `sap.stock.data-source`, `sap.stock.fallback-active`, `sap.stock.snapshot-captured-at`, and `sap.stock.record-kind`. Assert the serialized user message preserves business values, unit, currency, plant, and captured date while excluding those metadata facts, evidence/citation IDs, authorization data, transformation traces, and provider/provenance metadata.
- [ ] **Step 2: Run `AssembleNarration_ProjectsBusinessFactsWithoutInternalMetadata`** with `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~AssembleNarration_ProjectsBusinessFactsWithoutInternalMetadata"`; expect the narration-specific assembly method to be missing.
- [ ] **Step 3: Add `AssembleNarration(ImpactAnswerRequest, ContextPackage, PromptBundle, ModelConfiguration)` to `IPromptAssembler` and `PromptAssembler`**. Serialize the question, output schema version, and a `facts` array containing source application, canonical entity kind, native entity ID, field ID, display label, fact role, exact value/type, unit, currency, dimensions as label/value/unit only, and observed/captured date. Exclude the stock metadata fields `sap.stock.data-source`, `sap.stock.fallback-active`, `sap.stock.snapshot-captured-at`, and `sap.stock.record-kind`; exclude evidence/citation IDs, authorization fields, transformation traces, derivation internals, and provenance. Include the existing resolved relationship’s status, basis, source/target business IDs, and whether supporting evidence IDs exist; omit the IDs themselves.
- [ ] **Step 4: Switch only `NarrateBroadWindchillSapImpactAsync` to `AssembleNarration`**; update test assembler implementations to delegate or throw consistently for the new method.
- [ ] **Step 5: Update the narration prompt** to say metadata is not business activity, only discuss activity types represented by supplied facts, and describe unrepresented requested types as absent from the supplied evidence—not absent in reality.
- [ ] **Step 6: Add `AnswerAsync_BroadImpactNarrationExcludesFallbackMetadata`** for the reported inventory-only case. Assert the narration request excludes “Fallback active” and “fallback-snapshot” metadata while the returned deterministic facts and citations retain their original values.
- [ ] **Step 7: Run focused prompt and narration tests**; expect all projection and preservation assertions to pass.

### Task 3: Scope Windchill changes to the selected part

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: `FactEvidencePlanV1.linkedEntityIds`, accepted Windchill graph relationships, and the existing `WindchillSapRelationshipTraversalEvidence` contract.
- Produces: Change notice/task facts limited to the selected part's represented occurrence → affected notice → implemented task path.

- [ ] **Step 1: Add `retrieves change notice and task facts through the selected part representation`** using the part → occurrence → notice → task graph; assert the response contains the linked notice/task facts and all three relationship types.
- [ ] **Step 2: Extend `AnswerAsync_ComposesBroadWindchillSapImpactFromDeterministicFacts`** with an unrelated notice/task path; assert neither unrelated fact IDs nor values enter the answer.
- [ ] **Step 3: Scope `retrieveFacts` change facts and returned change traversals** to the plan's linked part and its represented occurrence; retain existing behavior for non-change facts.
- [ ] **Step 4: Make `TryFormatExistingChangeTraversal` require one resolved notice and task connected to the selected entity through the returned path, and pass only those linked facts to the impact summary.**
- [ ] **Step 5: Run the focused frontend and C# tests**; expect the selected notice/task to be included, unrelated ones excluded, and partial-answer narration to remain enabled.

### Task 2: Mark explicitly requested but unrepresented activities partial

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: The original question and the section headings already produced by `TryFormatBroadWindchillSapImpactSummary`.
- Produces: A private helper that returns explicitly requested activity sections missing from the deterministic summary; no new public contract.

- [ ] **Step 1: Add `AnswerAsync_BroadImpactMarksExplicitlyRequestedMissingActivitiesPartial`** using the exact question “What change activity, inventory activity, and accounting activity are associated with WTPart:1717121?” and inventory-only facts. Assert the answer retains inventory facts, has `Completeness == "partial"`, includes `wc-sap-requested-activity-evidence-missing` naming missing change and accounting evidence, and still makes a narration model call.
- [ ] **Step 2: Add `AnswerAsync_BroadImpactDoesNotMarkUnrequestedSectionsPartial`** for an inventory-only question with the same facts; assert it is not partial solely because change/accounting sections were not requested.
- [ ] **Step 3: Run the two named service tests** with `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~AnswerAsync_BroadImpactMarksExplicitlyRequestedMissingActivitiesPartial|FullyQualifiedName~AnswerAsync_BroadImpactDoesNotMarkUnrequestedSectionsPartial"`; expect the missing-domain assertions to fail.
- [ ] **Step 4: Implement private `GetMissingRequestedImpactSections(string question, string deterministicSummary)`** with explicit aliases: change activity/change activities/engineering change(s) map to `Engineering Change`; inventory activity/inventory activities map to `Inventory Position`; accounting activity/accounting activities map to `Accounting Activity`; material movement(s) map to `Movement Activity`; reconciliation/history map to `Historical Impact`. Add one `wc-sap-requested-activity-evidence-missing` issue naming requested sections absent from the composed summary.
- [ ] **Step 5: Keep the existing model narration route for partial answers**; retain the explicit missing-section issue and existing prompt guidance so missing activity is described as absent from supplied evidence, not absent in reality. Do not parse or inspect model prose.
- [ ] **Step 6: Run the focused service tests and existing map/reduce controls**; expect both new tests and existing broad map/reduce tests to pass.
