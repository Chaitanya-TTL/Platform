# Shared Relationship Result Envelope Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a reusable relationship-result envelope and adapt the existing Windchill Part-to-SAP Material resolution, stock traversal, and facts into it without changing retrieval behavior.

**Architecture:** Construct the envelope in the TypeScript factual-evidence service, where the resolver, authorized graph traversal, and selected facts are already available. Carry that typed result through the existing API into .NET contracts and context, keeping the current traversal contract available to existing runtime consumers. Canonicalization belongs at the relationship-type input boundary; the catalog retains only the canonical value.

**Tech Stack:** TypeScript, Vitest, C#/.NET 9, xUnit, existing factual-evidence API and telemetry.

**Spec:** `docs/superpowers/specs/2026-12-04-shared-relationship-result-design.md`

## Global Constraints

- Canonical relationship ID is `REPRESENTS_SAME_PRODUCT`; normalize deprecated `REPRESENTS_SAME_PRODUCT_AS` input to it.
- Relationship basis is `approved-project-assumption` and remains separate from record-resolution evidence.
- Preserve existing Material selection, fact filtering, field-owner routing, authorization, snapshot consistency, citation handling, and narrow single-application flows.
- Do not add a universal resolver, another relationship pair, broader retrieval, cross-impact analysis, arbitrary caps, or silent truncation.
- Exact zero is a returned fact only when source evidence exists; missing fact is represented as `no-fact`.
- Reuse existing fact evidence and provenance by references; do not copy facts into duplicate result payloads.
- Do not infer the under-20-second target from test timings.

## Review Focus

- Exact-resolution tiers must not discard considered non-selected candidates; pin selected/rejected dispositions and match fields in resolver tests.
- Fuzzy ambiguity must keep every considered candidate, score, method, policy version, and no selected target; pin with close and hard-negative fixtures.
- Fact and traversal associations must not cross Materials or plants; pin two-Material/two-plant tests with distinct zero and missing facts.
- Snapshot revision, authorization decision, evidence IDs, and citation IDs must survive the TypeScript-to-.NET boundary; pin round-trip and context-binding tests.
- Absent or partial results must not look complete; pin unresolved, ambiguous, no-fact, partial, and complete counts/status tests.

---

## File map

- Create `frontend/features/lattice-next/contracts/relationship-result-v1.ts`: shared TypeScript envelope and discriminated completeness/candidate types; retrieved facts are references to existing fact IDs.
- Modify `frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.ts`: canonical relationship-name normalization and full candidate disposition evidence.
- Modify `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`: compose one envelope from the existing resolver, structural walk, snapshot binding, and filtered facts.
- Create `Lattice.AI.Runtime.Contracts/Evidence/RelationshipResultEnvelope.cs`: matching C# envelope and small composed entity/resolution/traversal/completeness records.
- Modify `Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`: add envelope results to `FactEvidenceRetrievalResult` while retaining `RelationshipTraversals`.
- Modify `Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`, `Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs`, `Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`, and `Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs`: bind and carry results into the existing relationship context without changing existing filtering or traversal consumers.
- Modify `Lattice.AI.Runtime/Prompts/PromptAssembler.cs`: include the composed envelope in the existing serialized relationship context so the runtime consumes the new representation without changing retrieval behavior.
- Modify `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`: emit envelope-build tags through the existing fact-evidence telemetry stage.
- Add focused Vitest and xUnit coverage in the existing resolver, factual-evidence, context-builder, and runtime-contract test areas.
- Update `docs/windchill-sap-relationship-guide.md` with the first-slice contract and example.

## Task 1: Canonicalize relationship IDs and retain resolution evidence

**Files:**
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.ts`
- Test: `frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts`
- Test: `frontend/features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`

**Interfaces:**
- Produce `normalizeRelationshipType(value: string): "REPRESENTS_SAME_PRODUCT" | string`, translating only `REPRESENTS_SAME_PRODUCT_AS`.
- Extend each `WindchillSapMaterialCandidate` with `disposition: "selected" | "rejected" | "ambiguous"` and optional `rejectionReason`; retain `targetEntityId`, optional score when no match field exists, matched field pair, and evidence IDs. Keep all eligible target records considered at the reached resolution tier, including records missing identity fields.
- Extend `WindchillSapMaterialResolution` with a resolution-policy version sourced from the catalog version; retain the method, score, ambiguity state, target IDs, and all candidates considered by each reached tier.

- [ ] **Step 1: Add failing canonicalization tests** for the canonical ID and deprecated alias; assert other values are not rewritten.
- [ ] **Step 2: Run the focused Vitest files and verify the new normalization assertions fail.**

Run from `OrchestrationPlatform/frontend`: `npm test -- features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts`

Expected: existing tests pass; new normalization tests fail because the normalizer is not implemented.

- [ ] **Step 3: Add resolver tests** proving exact identity and exact `preferredProductId` keep considered rejected candidates, fuzzy matching retains method/score/policy/all candidates, and ambiguous resolution selects no target while marking near-best candidates ambiguous and other candidates rejected.
- [ ] **Step 4: Implement canonicalization and candidate dispositions** without changing tier order, selected targets, score thresholds, or source/target allowlists.
- [ ] **Step 5: Run both focused Vitest files and confirm canonical, exact, fuzzy, ambiguous, unresolved, and hard-negative cases pass.**
- [ ] **Step 6: Commit only the resolver and its test files.**

## Task 2: Compose the TypeScript relationship envelope

**Files:**
- Create: `frontend/features/lattice-next/contracts/relationship-result-v1.ts`
- Modify: `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Test: `frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts`
- Test: `frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.test.ts`

**Interfaces:**
- `RelationshipResultEnvelopeV1` contains `source`, `relationship`, `targets`, `recordResolution`, `traversal`, `retrievedFactIds`, and `completeness`.
- `envelopeConstructionDurationMs` records only the time spent composing this envelope for the existing runtime telemetry stage.
- Entity references carry application, entity kind, canonical ID, and optional native ID.
- Relationship data carries canonical type, direction, catalog rule/version, basis, and optional policy evidence IDs.
- Resolution carries method, selected target IDs, match fields, score, all candidate dispositions, ambiguity state, and policy version.
- Traversal carries path-template ID, traversed edge references, stock-metric child IDs, investigation/revision, and authorization decision ID.
- Completeness uses `complete | partial | ambiguous | unresolved | no-fact`, matched/returned target and fact counts, continuation availability, and an explicit incomplete reason.
- `FactEvidenceServiceResponse.evidence.relationshipResults` carries envelopes; `relationshipTraversals` remains compatible for existing consumers.

- [ ] **Step 1: Add failing adapter tests** for Windchill/SAP ID distinction, approved basis, method/candidate retention, selected versus ambiguous/unresolved status, and catalog/version data.
- [ ] **Step 2: Add failing fact/traversal cases** for stock-metric child edges, evidence/citation IDs, plant and unit, multiple plants/materials, no cross-record fact mixing, zero with evidence, and missing fact with `no-fact`.
- [ ] **Step 3: Run the focused Vitest test file and confirm the envelope tests fail before implementation.**

Run from `OrchestrationPlatform/frontend`: `npm test -- features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts`

Expected: the new tests fail because no envelope adapter exists.

- [ ] **Step 4: Define the shared TypeScript envelope** using references to existing `EngineeringFactEvidenceV1` items (`retrievedFactIds`) rather than copying their exact values, dimensions, or provenance.
- [ ] **Step 5: Build the envelope alongside the current traversal result** after the existing facts are filtered. Capture matched/returned counts without changing resolution, fact-owner routing, authorization, snapshot checks, or citations. Record all structural edge IDs and associate each returned fact with its owning Material/stock child. If no technical limit exists, set continuation to false; if one is discovered, expose the total and continuation state rather than silently truncating.
- [ ] **Step 6: Run the new adapter tests plus existing resolver, structured-fact-projection, and fact-evidence route tests.**

Run from `OrchestrationPlatform/frontend`: `npm test -- features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.test.ts`

Expected: all selected tests pass, including the existing single-application flows.

- [ ] **Step 7: Commit only the envelope, service, and related tests.**

## Task 3: Preserve and bind the envelope in .NET

**Files:**
- Create: `Lattice.AI.Runtime.Contracts/Evidence/RelationshipResultEnvelope.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Relationships/WindchillSapRelationshipCatalog.cs`
- Modify: `Lattice.AI.Runtime/Relationships/WindchillSapRelationshipCatalogProvider.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Modify: `Lattice.AI.Runtime.Contracts/Context/WindchillSapRelationshipContext.cs`
- Modify: `Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Modify: `Lattice.AI.Runtime/ContextCompilation/WindchillSapRelationshipContextBuilder.cs`
- Modify: `Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Test: `Lattice.AI.Runtime.Tests/Contracts/RuntimeContractTests.cs`
- Test: `Lattice.AI.Runtime.Tests/ContextCompilation/WindchillSapRelationshipContextBuilderTests.cs`
- Test: `Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`
- Test: `Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`
- Test: `Lattice.AI.Runtime.Tests/FactEvidence/PlmBrainFactEvidenceRetrieverTests.cs`
- Test: `Lattice.AI.Runtime.Tests/Relationships/WindchillSapRelationshipCatalogTests.cs`

**Interfaces:**
- `RelationshipResultEnvelope` and its composed contract records mirror the TypeScript envelope names, values, and optionality.
- `WindchillSapRecordResolutionConfiguration.TargetCanonicalKinds` mirrors the existing TypeScript catalog field and is validated as a non-empty list; this also resolves the current compile mismatch in the pre-existing Windchill-SAP edits.
- `FactEvidenceRetrievalResult.RelationshipResults` and `ContextPackage.RelationshipResults` default to empty read-only lists; the existing `RelationshipTraversals` property remains available.
- `WindchillSapRelationshipContextBlock.RelationshipResults` contains the validated envelopes and is serialized by the existing prompt context path.
- Context binding must reject/omit envelopes whose investigation snapshot or authorization decision differs from the already-validated fact-evidence result.

- [ ] **Step 1: Add failing C# catalog and envelope tests** for target canonical kinds from the embedded TypeScript catalog, the TypeScript-shaped envelope, all five completeness statuses, distinct source/target IDs, fact references, candidate dispositions, and optional values.
- [ ] **Step 2: Add failing context/prompt tests** proving snapshot/authorization binding, target-fact associations, envelope serialization into relationship context, and old traversal behavior remain unchanged.
- [ ] **Step 3: Run only the focused .NET contract, retriever, compiler, and relationship-context tests and confirm the new assertions fail.**

Run from `OrchestrationPlatform`: `dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~RuntimeContractTests|FullyQualifiedName~PlmBrainFactEvidenceRetrieverTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~WindchillSapRelationshipContextBuilderTests|FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~WindchillSapRelationshipCatalogTests"`

Expected: existing tests pass; new envelope assertions fail before implementation.

- [ ] **Step 4: Add C# envelope records and retrieval/context properties** matching the TypeScript JSON contract while preserving the original traversal model for current consumers.
- [ ] **Step 5: Preserve envelopes through `ContextCompiler`** only after fact-evidence request/snapshot/authorization validation; attach validated fact references without re-filtering or changing fact selection.
- [ ] **Step 6: Run the focused .NET tests and confirm old Windchill-SAP, SAP-only, and Windchill-only assertions remain green.**
- [ ] **Step 7: Commit only the C# contract, context, and test files.**

## Task 4: Telemetry, guide, and final focused regression

**Files:**
- Modify: `Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `docs/windchill-sap-relationship-guide.md`
- Test: `Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Test: `Lattice.AI.Runtime.Tests/Api/ImpactAnswerAuthorizationTests.cs`

- [ ] **Step 1: Add a focused telemetry test** asserting only catalog rule ID, canonical relationship type, resolution method, candidate/target/edge/fact counts, completeness status, and envelope-construction duration are emitted; assert raw IDs, descriptions, and values are not metric tags.
- [ ] **Step 2: Add telemetry tags through the existing fact-evidence stage** using envelope values and bounded counts; keep duration sourced from envelope construction, not test wall-clock time.
- [ ] **Step 3: Update the relationship guide** with envelope purpose/example, canonical ID, approved project policy basis versus record-resolution evidence, completeness states, and explicit non-universal/non-cross-impact scope.
- [ ] **Step 4: Run focused .NET tests.**

Run from `OrchestrationPlatform`: `dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~RuntimeContractTests|FullyQualifiedName~PlmBrainFactEvidenceRetrieverTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~WindchillSapRelationshipContextBuilderTests|FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~ImpactAnswerAuthorizationTests|FullyQualifiedName~WindchillSapRelationshipCatalogTests"`

Expected: all selected .NET tests pass.

- [ ] **Step 5: Run focused TypeScript resolver, envelope, projection, and route tests** using the command in Task 2; expected: all selected Vitest tests pass.
- [ ] **Step 6: Run `git diff --check`; expected: no whitespace errors.**
- [ ] **Step 7: Commit only the telemetry, guide, and directly related tests.**

## Completion coverage

The planned tests cover all requested cases: canonical and deprecated alias names; distinct application IDs; approved relationship basis; exact identity and preferred-product resolution; fuzzy score/policy/candidates; ambiguity with no selected target; unresolved completeness; zero versus missing facts; plant/unit; structural child evidence; evidence/citation and snapshot/authorization preservation; separate plants and Materials; no cross-record mixing; existing Windchill-SAP retrieval/traversal; and unchanged SAP-only/Windchill-only flows.

No under-20-second claim will be made from test timing. No additional pair contract, universal resolver, or cross-impact engine is part of this plan.
