# Cross-System Relationship Validation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Validate inverse lookup and evidence-backed multi-hop relationship behavior while fixing the single confirmed WC-SAP ontology type mismatch.

**Architecture:** Add one explicit governed-type alias for the WC-SAP ontology definition, keeping the ontology's display type unchanged. Add characterization tests for the existing pair-specific resolver directions and graph traversal; do not broaden resolver scopes or infer transitive equality.

**Tech Stack:** TypeScript, Vitest, Markdown relationship ontology.

**Spec:** [2026-12-17-cross-system-relationship-validation-design.md](../specs/2026-12-17-cross-system-relationship-validation-design.md)

## Global Constraints

- Accept `operationally-represented-as` only as a governed-type alias for the `WC_PART_TO_SAP_MATERIAL` ontology definition; keep the ontology's output type `represents-same-product`.
- No broad resolver, retrieval-scope, or transitive-closure changes.
- No generic transitive closure or treating typed relationships as equality.
- No live model/API calls or source-system writes.
- A two-hop path is available only when both relationship instances are independently evidenced.
- A path through Windchill is not reported as a direct relationship or equality between the outer systems unless a separate direct relationship is evidenced.

## Review Focus

- WC-SAP alias leakage into unrelated ontology definitions — test only the `WC_PART_TO_SAP_MATERIAL` definition accepts the governed alias (Task 1).
- WC-SAP evidence provenance lost while resolving the alias — assert the SAP relationship retains `MAP-WC-SAP-001` mapping evidence (Task 1).
- A SAP-native identifier incorrectly selecting Windchill as a source in the SAP resolver — assert it returns no Windchill-rooted target (Task 2).
- Configit/Codebeamer candidate scope being mistaken for a reverse relationship — assert target-rooted plans do not produce Windchill links (Task 2).
- A multi-hop path surviving when one edge is missing, or being reported as a direct outer-system link — assert both edges and two ordered steps are required (Task 3).

---

### Task 1: Reconcile the WC-SAP Ontology Type

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/ontology-evidence-adapter.ts`
- Modify: `OrchestrationPlatform/docs/relationships.md`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/ontology-resolution.test.ts`

**Interfaces:**
- Consumes: `OntologyRelationshipDefinition.forward.type`, governed PLM Brain `relationship.type`, and existing `MAP-WC-SAP-001` evidence.
- Produces: the existing WC-SAP ontology definition resolving the governed mapping while retaining `forwardType: "represents-same-product"` and its canonical relationship/evidence provenance.

- [ ] **Step 1: Tighten the ontology-resolution assertions**

In `ontology-resolution.test.ts`, update `resolves all three validated Windchill cross-system relationships` to expect ontology output types `configured-by`, `represents-same-product`, and `specified-by`. Update `retains reversible handshake provenance on adapted evidence` to find the SAP relationship by its definition or mapping evidence and assert it retains `mappingId: "MAP-WC-SAP-001"` and both source/target evidence paths.

- [ ] **Step 2: Run the focused test and confirm the mismatch**

Run: `npm test -- features/lattice-next/tests/ontology-resolution.test.ts`

Expected before implementation: FAIL because only two relationships resolve and the SAP ontology relationship is absent.

- [ ] **Step 3: Add the narrowly scoped governed-type alias**

In `ontology-evidence-adapter.ts`, accept `operationally-represented-as` only when evaluating definition ID `WC_PART_TO_SAP_MATERIAL`, in addition to the definition's existing forward type. Keep the resolved ontology `forwardType` as `represents-same-product`. Document this explicit crosswalk in the prose of `docs/relationships.md`, outside the machine-readable JSON block.

- [ ] **Step 4: Re-run ontology resolution tests**

Run: `npm test -- features/lattice-next/tests/ontology-resolution.test.ts`

Expected: PASS; all three validated WC-rooted relationships resolve, and SAP handshake evidence remains attached.

### Task 2: Characterize Reverse Lookup Limits

**Files:**
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts`

**Interfaces:**
- Consumes: each existing `resolveWindchill*FactScope(entities, plan)` function and its current result-state contract.
- Produces: characterization tests documenting that these specialized resolvers are Windchill-rooted and do not reverse-resolve a Windchill record from a target-system identifier.

- [ ] **Step 1: Add target-rooted resolver tests**

Add `does not reverse-resolve a Windchill Part from a SAP Material identifier`, `does not reverse-resolve a Windchill Part from a Configit identifier`, and `does not reverse-resolve a Windchill Part from a Codebeamer Requirement identifier`. Use the target entity ID/native ID as the selected identifier, assert no Windchill entity is returned, and expect `not-applicable` from the SAP resolver and `unresolved` from the Configit and Codebeamer resolvers.

- [ ] **Step 2: Run the three focused resolver suites**

Run: `npm test -- features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts`

Expected: PASS; target-system candidates alone do not produce a reverse Windchill relationship.

### Task 3: Verify Evidence-Backed Inverse and Two-Hop Paths

**Files:**
- Test: `OrchestrationPlatform/frontend/features/lattice-next/tests/impact-path-generation.test.ts`
- Uses: `OrchestrationPlatform/frontend/features/lattice-next/tests/sprint-1a5-fixture-support.ts`

**Interfaces:**
- Consumes: `buildSprint1A5GoldenInvestigation()`, `enrichInvestigationWithValidatedRelationships()`, and `enrichInvestigationWithOntology()`.
- Produces: tests distinguishing a traversed relationship chain from a direct relationship or impact claim.

- [ ] **Step 1: Assert an evidence-backed Configit → Windchill → Codebeamer path**

Add `builds a two-edge Configit-to-Codebeamer path through Windchill`. Assert a `relationshipPaths` entry runs from `configit:model` to `cb:req`, has exactly two relationship IDs, and traverses `inverse` then `forward`. Assert there is no one-step path between those outer entities in the fixture.

- [ ] **Step 2: Assert the path disappears when one governed edge is removed**

Add `does not build the two-edge path when its Codebeamer edge is missing`. Rebuild from the exported `investigation`, `mappings`, `now`, and `ontology` fixture values without `MAP-WC-CB-001`, enrich with the ontology, and assert no Configit-to-Codebeamer path remains.

- [ ] **Step 3: Run the complete focused relationship set**

Run:

```powershell
npm test -- features/lattice-next/tests/ontology-resolution.test.ts features/lattice-next/tests/impact-path-generation.test.ts features/lattice-next/copilot/factual-retrieval/windchill-sap-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/windchill-codebeamer-relationship-resolver.test.ts
```

Expected: PASS; the WC-SAP ontology edge resolves through its explicit alias, reverse resolver limits are pinned, and multi-hop paths require both evidence-backed edges.
