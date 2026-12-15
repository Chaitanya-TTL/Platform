# Digital Thread Windchill-to-SAP Relationship Implementation Plan

> **For agentic workers:** Follow this plan task-by-task. Do not replay either UI acceptance question.

**Goal:** Resolve a validated Windchill Part through the configured WC-to-SAP rule and publish the approved relationship into the existing Digital Thread investigation without replacing its source records.

**Architecture:** Keep storage kind separate from canonical business kind: derive catalog kind `part` only from validated Windchill/Part metadata, while preserving the resolved canonical source ID. The fact-evidence resolver accepts `source-representation` only for that validated Windchill/`part` traversal. Add the user-approved assumption and its evidence additively to the current canonical, then publish the same investigation through its revisioned event path; use existing accepted SAP source evidence for stock ownership.

**Tech Stack:** .NET 9, xUnit, Next.js 16, TypeScript/Vitest, existing Lattice investigation event store and canonical publication route.

**Spec:** `docs/superpowers/specs/2026-12-08-digital-thread-wc-sap-publication-design.md`

## Global Constraints

- Keep canonical relationship type `REPRESENTS_SAME_PRODUCT` and basis `approved-project-assumption`.
- Do not compare Windchill and SAP identifiers or add a source-system mapping requirement.
- Do not classify every `source-representation` as a Part.
- Keep business-assumption evidence separate from candidate resolution and its policy version.
- Preserve authorization and snapshot-revision binding; do not weaken fact-evidence validation.
- Do not edit `snapshot.json`, republish the separate pair fixture, or remove or rewrite existing source records.
- Never infer stock ownership from a display label; stop if accepted source ownership evidence is insufficient.
- Do not hard-code investigation-specific identifiers or acceptance-question wording in runtime behavior.
- Do not submit the user's two UI acceptance questions.

## Review Focus

- A Windchill `source-representation` is traversable only when validated metadata says application Windchill and business type Part; pin both positive and negative cases in Task 1.
- A `part-occurrence` with the same validated metadata selects the Part rule and retains its canonical source ID; pin this in Task 1.
- The accepted relationship envelope must identify the exact existing Material without embedding resolver candidates or relying on identifier equality; verify with focused publication and fact-evidence tests in Task 2.
- Blocked stock must be linked to the selected Material by accepted source evidence and retain value, plant, and unit together; verify the existing owned-stock tests and the published envelope in Task 2.
- Unsupported Configit/Codebeamer transitions, stale revisions, and authorization mismatches must remain unresolved/rejected; run the existing context-builder and authorization tests in Task 3.

---

### Task 1: Plan traversal from validated canonical kind

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

**Interfaces:**
- Consumes: `QuestionInterpretation.CandidateApplication`, `QuestionInterpretation.CandidateEntityType`, and the resolved `ResolvedEntity` storage kind and canonical ID.
- Produces: a `FactEvidenceRelationshipTraversalPlan` with rule `WC_SAP_PART_MATERIAL`, source application `windchill`, source business type `part`, preserved source canonical ID, target application `sap`, and target type `material`; the fact-evidence service resolves a `source-representation` storage kind only for this validated traversal.

- [ ] **Step 1: Add focused failing planner tests**

Add a parameterized .NET test for storage kinds `source-representation` and `part-occurrence`, with validated Windchill/Part metadata. Assert the traversal uses the Part rule, target application/type are `sap`/`material`, and the source ID is unchanged. Add negative cases for an unrelated candidate type or application and assert no WC-to-SAP traversal is planned. In the TypeScript integration test, run the same accepted Part-to-Material path with a stored `source-representation`, then assert the envelope source business kind is `part`; add a negative case proving an unrelated source kind remains unresolved.

- [ ] **Step 2: Run the new tests and confirm the mismatch**

Run from `OrchestrationPlatform`:

```powershell
dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~AnswerAsync_ConfiguredTraversalMapsValidatedWindchillPartRepresentationsToCatalogKind|FullyQualifiedName~AnswerAsync_ConfiguredTraversalDoesNotMapUnrelatedRepresentations"
```

Expected: the representation case fails to select the catalog rule before the implementation.

- [ ] **Step 3: Derive the catalog source kind at `AddConfiguredRelationshipTraversal`**

Pass the validated interpretation into the planner helper. Translate only Windchill storage kinds `source-representation` or `part-occurrence` to catalog kind `part` when the validated application is Windchill and candidate business type is Part. Use that canonical kind for rule selection and traversal metadata; preserve `subject.CanonicalId`. Leave already-canonical kinds and unrelated representations unchanged.

- [ ] **Step 4: Run the focused planner tests**

Run the command from Step 2, then run `npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts -t "integration fixture resolves linked stock from a canonical Part-to-Material snapshot"` from `OrchestrationPlatform/frontend`. Expected: both positive storage-kind paths resolve, and negative validation cases remain unresolved.

### Task 2: Publish the approved relationship additively

**Files:**
- No product source changes unless an existing publication boundary fails the focused regression test.
- Runtime data target: existing investigation `lattice-baf2c41b-851f-44bf-8bfc-3793180d1be4`, changed only through supported investigation commands.

**Interfaces:**
- Consumes: the active snapshot, existing canonical Windchill Part and SAP Material, accepted `approved-project-assumption` evidence, and accepted SAP evidence proving the stock child relationship.
- Produces: a new canonical publication on the same investigation identity and next revision, with one approved Part-to-Material edge, a Material-to-stock ownership edge, and all prior canonical records preserved.

- [ ] **Step 1: Revalidate the live publication preconditions**

Load the active snapshot through the investigation API. Confirm the current revision, canonical Part and Material identities, zero existing matching approved edges, and stock value/dimensions. Confirm the SAP native record identity and accepted SAP evidence prove ownership of the blocked-stock child. If ownership is not established by accepted source evidence, stop without publishing.

- [ ] **Step 2: Assemble the additive canonical update**

Copy the current canonical without dropping or rewriting existing entities, relationships, or evidence. Add a structured evidence item for the explicit user-approved project assumption and one `REPRESENTS_SAME_PRODUCT` edge between the existing canonical Part and Material. Add or retain the `has-stock-record` edge only when supported by the accepted SAP source evidence; cite that evidence. Do not place resolver method, candidates, dispositions, match fields, score, or policy version on the business-assumption evidence.

- [ ] **Step 3: Publish through the revisioned event path**

Dispatch `refresh` with the observed expected revision, then `request-assembly` and `publish-canonical` using the same investigation ID and new active revision. Do not write the snapshot file directly. Confirm the accepted evidence ID is present after publication and that unrelated records are unchanged.

- [ ] **Step 4: Validate the published fact-evidence envelope**

Call the bounded fact-evidence endpoint directly (not the Copilot UI). Confirm the authorized, snapshot-bound relationship result selects the existing Material from structured relationship evidence, returns the stock child owned by that Material, and preserves exact blocked value `0`, plant, and unit. Confirm the current relationship policy version and that unsupported Configit/Codebeamer transitions remain unresolved.

### Task 3: Focused validation and runtime handoff

**Files:**
- No additional source changes unless a focused regression identifies a failure at the changed boundary.

- [ ] **Step 1: Run focused .NET relationship tests**

From `OrchestrationPlatform`, Run `Lattice.AI.Runtime.Tests` filtered to `ImpactAnswerServiceTests`, `ImpactAnswerAuthorizationTests`, `ContextCompilerTests`, `RelationshipAnswerCoverageBuilderTests`, and `WindchillSapRelationshipContextBuilderTests`. Expected: planner, request-relative completeness, ownership, authorization, snapshot-binding, and unsupported-transition cases pass.

- [ ] **Step 2: Run focused TypeScript relationship tests**

From `OrchestrationPlatform/frontend`, run the focused resolver tests without running the publication test that creates a separate fixture investigation:

```powershell
npm test -- features/lattice-next/tests/impact-evidence-service.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/plm-brain/universal/tests/windchill-sap-relationship-catalog.test.ts
```

Expected: accepted assumption evidence, target resolution, catalog policy, and owned-stock tests pass. Do not run `approved-windchill-sap-pair-publication.test.ts`; its integration case creates a separate persisted fixture investigation.

- [ ] **Step 3: Run static checks**

Run `git diff --check`, `npx tsc --noEmit`, and targeted ESLint for any TypeScript files modified by this task. Report existing unrelated TypeScript diagnostics separately; if no TypeScript source is modified, report targeted ESLint as not applicable.

- [ ] **Step 4: Rebuild and restart both runtimes**

Build the API and frontend from current source, restart each using the repository's existing launch configuration, and verify both respond. Confirm the Copilot route is connected to the rebuilt `UnifiedRuntime` and the active investigation revision.

- [ ] **Step 5: Stop for manual acceptance**

Report the investigation ID/revision, accepted edge count, selected-target status, direct fact-evidence relationship and owned-stock availability, focused test/check results, and API/frontend readiness. Do not submit either acceptance question.
