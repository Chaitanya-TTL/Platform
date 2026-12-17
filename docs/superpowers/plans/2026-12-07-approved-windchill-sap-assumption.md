# Approved Windchill-to-SAP Relationship Test Investigation Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`-[ ]`) syntax.

**Goal:** Publish a fresh accepted local investigation whose canonical evidence contains the pair-specific approved Windchill Part-to-SAP Material relationship and verify the existing relationship/stock path before returning the investigation ID for manual UI testing.

**Architecture:** Reuse the existing create, source-evidence, canonical-assembly, canonical-publication, knowledge-graph, relationship-resolver, and fact-evidence endpoints. Add one pair-specific publication fixture/policy helper that injects explicit canonical evidence and a canonical relationship only during test publication; do not add a general universal resolver or source-field inference. The fact-evidence result envelope remains request-bound to authorization and snapshot revision.

**Tech Stack:** Next.js, Vitest, TypeScript, existing file-backed investigation kernel, existing `/api/lattice/investigations` and `/api/internal/v1/investigations/{id}/fact-evidence` routes.

**Spec:** `docs/superpowers/specs/2026-12-07-approved-windchill-sap-assumption-design.md`

## Global Constraints

- Keep the canonical relationship type exactly `REPRESENTS_SAME_PRODUCT`.
- Keep the business relationship basis exactly `approved-project-assumption`.
- Scope approval evidence to the exact canonical source and target pair; never connect arbitrary endpoints automatically.
- Use the existing SAP Material entity `MAT7893` as the selected structured target.
- Preserve SAP ownership of plant `1001`, blocked stock `0`, and unit `EA`; do not mutate source records.
- Preserve authorization and snapshot binding in `RelationshipResultEnvelopeV1`.
- Do not add a universal resolver, relationship pair, timeout increase, or direct snapshot-file edit.
- Do not submit the broad or two narrow acceptance questions from automation.
- Preserve unrelated worktree changes.

## Review Focus

- Pair isolation: an approved pair must not link another SAP Material or Windchill Part. Test the exact pair and at least one unrelated candidate.
- Canonical source identity: duplicate/projection representations must resolve to the canonical Windchill Part and must not be selected arbitrarily.
- Separate evidence layers: the project-assumption edge must remain distinct from accepted Material record-resolution evidence/candidates.
- Stock ownership: the blocked-stock fact must belong to the selected Material's stock child, and exact `0` must remain a value rather than absence.
- Publication integrity: revision, accepted evidence IDs, lifecycle, source status, snapshot/canonical binding, and envelope authorization must match.
- Fallback safety: exact no-match and missing fact paths must remain unresolved/no-fact rather than inferring a target.

---

### Task 1: Add pair-specific canonical publication fixture

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Add: `OrchestrationPlatform/frontend/features/lattice-next/tests/approved-windchill-sap-pair-publication.test.ts`

**Interfaces:**
- Consumes: existing `EngineeringIntelligenceInvestigationV1`, `UniversalRelationshipEvidence`, investigation snapshots, `InvestigationCommand`.
- Produces: a pair-specific canonical fixture containing the exact Windchill Part and SAP Material canonical IDs, a canonical relationship, approved-basis policy evidence, and owned stock child evidence.

- [ ] **Step 1: Write a failing test for pair-specific evidence publication**

```typescript
it("publishes an approved same-product edge only for the exact canonical pair", () => {
  const result = buildApprovedPairFixture({
    investigationId: "lattice-test-approved-pair",
  });
  expect(result.canonical.entities).toEqual(expect.arrayContaining([
    expect.objectContaining({
      provenance: expect.objectContaining({
        source: "windchill",
        nativeId: "OR:wt.part.WTPart:1717121",
      }),
    }),
    expect.objectContaining({ id: "sap:material:mat7893", provenance: expect.objectContaining({ source: "sap", nativeId: "MAT7893" }) }),
  ]));
  expect(result.canonical.relationships).toEqual(expect.arrayContaining([
    expect.objectContaining({
      kind: "REPRESENTS_SAME_PRODUCT",
      family: "project-assumption",
      sourceEntityId: expect.stringMatching(/^windchill:/),
      targetEntityId: "sap:material:mat7893",
    }),
  ]));
  const pairRelationship = result.canonical.relationships.find(
    (relationship) =>
      relationship.kind === "REPRESENTS_SAME_PRODUCT" &&
      relationship.targetEntityId === "sap:material:mat7893",
  );
  expect(pairRelationship).toMatchObject({
    family: "project-assumption",
    evidenceIds: ["approved-wc-sap-assumption"],
    properties: {
      relationshipBasis: { type: "text", text: "approved-project-assumption" },
      approvedSourceEntityId: { type: "text", text: expect.stringMatching(/^windchill:/) },
    },
  });
  expect(result.canonical.evidence).toEqual(expect.arrayContaining([
    expect.objectContaining({
      id: "approved-wc-sap-assumption",
      kind: "approved-project-assumption",
      summary: expect.stringContaining("REPRESENTS_SAME_PRODUCT"),
    }),
  ]));
});
```

Run: `cd OrchestrationPlatform/frontend && npm exec vitest --run features/lattice-next/tests/approved-windchill-sap-pair-publication.test.ts`
Expected: FAIL because the pair-specific fixture/publisher does not yet exist.

- [ ] **Step 2: Implement the smallest pair-specific canonical fixture/publisher**

The implementation may add a test-only helper beside existing relationship fixtures. It must copy/reuse the selected existing local source canonical entities and stock facts rather than rewriting source values. It must add explicit pair evidence and the canonical edge, and must not derive the target by identifier equality or co-occurrence.

- [ ] **Step 3: Run the focused test**

Run the Vitest command above.
Expected: PASS with exact pair isolation and no generalized target matching.

### Task 2: Exercise the normal create/source/canonical-publish flow

**Files:**
- Modify: `OrchestrationPlatform/frontend/app/api/lattice/investigations/[investigationId]/route.ts` only if publication evidence needs a supported fixture hook
- Add: `OrchestrationPlatform/frontend/features/lattice-next/tests/approved-windchill-sap-pair-publication.test.ts`

**Interfaces:**
- Consumes: `POST /api/lattice/investigations`, `publish-canonical` command.
- Produces: a fresh snapshot file, canonical event, revision 1/normal publication lifecycle, accepted evidence IDs, and knowledge graph.

- [ ] **Step 1: Write a failing normal-publication test**

```typescript
it("publishes the pair evidence through a canonical-published event", async () => {
  const published = await publishApprovedPairThroughKernel();
  expect(published.identity.revision).toBe(1);
  expect(published.canonical?.value.relationships).toEqual(expect.arrayContaining([
    expect.objectContaining({
      kind: "REPRESENTS_SAME_PRODUCT",
      family: "project-assumption",
      targetEntityId: "sap:material:mat7893",
      evidenceIds: ["approved-wc-sap-assumption"],
    }),
  ]));
  expect(published.acceptedEvidenceIds).toContain("approved-wc-sap-assumption");
  expect(published.canonical?.revision).toBe(published.identity.revision);
});
```

Run: `cd OrchestrationPlatform/frontend && npm exec vitest --run features/lattice-next/tests/approved-windchill-sap-pair-publication.test.ts`
Expected: FAIL until normal publication is exercised.

- [ ] **Step 2: Publish via the kernel API/event path, not direct snapshot mutation**

Create the investigation through `serverKernel` or the existing HTTP create path, add source-complete evidence or a test canonical payload through accepted evidence, then dispatch `publish-canonical` with the pair-specific canonical value. The route may enrich it with ontology/knowledge graph but must not alter relationship evidence.

- [ ] **Step 3: Run focused publication tests**

Run:
`cd OrchestrationPlatform/frontend && npm exec vitest --run features/lattice-next/tests/approved-windchill-sap-pair-publication.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts features/lattice-next/copilot/factual-retrieval/windchill-sap-material-resolver.test.ts`
Expected: PASS.

### Task 3: Verify fact-evidence and owned-stock boundaries

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts` only if tests expose a real pair-selection defect

**Interfaces:**
- Consumes: published canonical snapshot, `RelationshipTraversalPlanV1`, authorization decision, snapshot binding.
- Produces: selected `sap:material:mat7893`, relationship envelope, and `sap.stock.blocked = 0` with plant `1001` and unit `EA`.

- [ ] **Step 1: Add exact-pair fact-envelope tests**

Add assertions that:
- `MAT7893` is selected only from the exact accepted relationship target.
- another SAP Material cannot be substituted.
- exact blocked stock `0` is returned with plant `1001` and unit `EA`.
- the fact owner is the stock child and `materialEntityId` is `sap:material:mat7893`.
- the envelope is complete, snapshot-bound, and authorization-bound.
- missing blocked stock remains `no-fact`, not zero.

Run the relevant structured fact projection and relationship resolver tests.
Expected: PASS or expose one narrow defect.

- [ ] **Step 2: Fix only the smallest defect if a test fails**

Do not change source values or add fallback matching. Any correction must preserve the existing accepted-relationship resolver priority and structured stock-child ownership.

- [ ] **Step 3: Run affected focused tests**

Run targeted Vitest tests.
Expected: PASS.

### Task 4: Publish and restart for manual UI handoff

**Files:**
- No source edit if the existing runtime can publish the fixture; add only the publication helper/test needed for validation.

- [ ] **Step 1: Run focused validation**

Run targeted Vitest, ESLint, `git diff --check`, and inspect `tsc --noEmit`.
Expected: focused tests pass and task files introduce no new diagnostics.

- [ ] **Step 2: Start/rebuild the API and frontend**

Restart the `.NET` API and Next.js frontend from current source. Confirm `localhost:5212` and `localhost:3000` are responsive and the UI points to the rebuilt runtime.

- [ ] **Step 3: Publish the test investigation through the normal API/runtime**

Create one fresh investigation and dispatch its canonical publication with the pair-specific evidence. Verify:
- the investigation ID,
- snapshot revision,
- lifecycle,
- canonical relationship,
- accepted evidence,
- knowledge graph,
- `MAT7893`,
- stock child `1001 / 0 / EA`,
- relationship envelope binding.

- [ ] **Step 4: Return the investigation ID and stop**

Do not submit the broad or narrow UI questions. Report backend/frontend restart status and focused validation results.
