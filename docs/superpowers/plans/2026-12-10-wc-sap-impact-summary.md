# WC→SAP Impact Summary Composition Implementation Plan

> **For agentic workers:** Follow this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Compose broad Windchill Part impact answers deterministically from the existing change, SAP, and reconciliation facts.

**Architecture:** Keep the existing bounded Windchill change-fact and WC→SAP fact retrieval routes. For broad Part impact requests, bypass change-only early returns, retain both sets of retrieved facts, and format one concise evidence-backed summary before map/reduce.

**Tech Stack:** C# / .NET 9, xUnit.

**Spec:** [2026-12-10-wc-sap-impact-summary-design.md](../specs/2026-12-10-wc-sap-impact-summary-design.md)

## Global Constraints

- No new relationships, graph traversal, entity discovery, relationship validation/re-resolution, trust or confidence stages, ranking, or fallback relationship discovery.
- Use only the current bounded Windchill change-fact retrieval and existing WC→SAP fact traversal for registered SAP fields.
- Preserve existing behavior for narrow relationship, stock, movement, accounting, and change-only questions.
- Do not invent missing values or dump all movement/accounting records into a broad summary.

## Review Focus

- A combined change/inventory/accounting question must not return from the change-only early path; test the combined question and require all available sections.
- Broad impact answers must not call map/reduce or lose exact facts; verify the model gateway receives zero calls and summary contains `Change Notice 00042` and `SAP Material MAT7893`.
- Missing optional section facts must not fabricate content or prevent available sections from appearing; test with missing history and movement facts.
- Movement totals must sum each existing movement record once and include count, net quantity, and net inventory value; test with positive and negative values (three existing records net to `10 EA` and `5000 INR`).
- Narrow questions must continue to use their existing response; retain the focused change, movement, accounting, stock, and relationship regressions.

---

### Task 1: Deterministic Broad Impact Composition

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: the existing `FactEvidencePlan`, `FactEvidenceRetrievalResult`, `RelationshipResolutionResult`, and formatters for Windchill change and SAP movement/accounting/history facts.
- Produces: an `ImpactAnswerResult` whose summary contains available Engineering Change, Inventory Position, Movement Activity, Accounting Activity, and Historical Impact sections; facts and source references retain existing evidence/citation IDs.

- [ ] **Step 1: Add failing broad composition tests**

Add a test for “What supply-chain impacts exist for Windchill Part OR:wt.part.WTPart:1717121?” and a test for “What change activity, inventory activity, and accounting activity are associated with this part?”. Supply facts for Change Notice `00042`, SAP Material `MAT7893`, stock value/plant, three movement records, three accounting documents, six accounting lines, and history/reconciliation metrics.

Assert both answers include those values and section counts/metrics; assert the gateway call count is zero; assert returned facts/sources retain evidence and citations. Add a partial-data case that omits one or more optional categories and verifies the available sections remain while missing values are not invented. Add an empty-evidence broad case and assert a deterministic no-evidence/partial result with zero gateway calls.

- [ ] **Step 2: Run the focused tests and verify they fail**

Run:

```powershell
dotnet test '.\OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore --filter 'FullyQualifiedName~BroadImpactComposition'
```

Expected: the broad questions take current early-return/map-reduce paths and fail the multi-section assertions.

- [ ] **Step 3: Reuse the bounded change route without early return**

In `ImpactAnswerService.AnswerAsync`, classify only broad impact requests for a resolved Windchill Part. Update both existing change-only early-return sites: run the current bounded Windchill change-field request for broad requests and retain its facts, but do not return the change-only summary. Prevent the later change-field block from issuing the same retrieval again. For narrow change questions, preserve the current direct return behavior.

- [ ] **Step 4: Add deterministic summary composition**

Add `TryFormatBroadWindchillSapImpactSummary(IReadOnlyList<EngineeringFactEvidence> changeFacts, IReadOnlyList<WindchillSapRelationshipTraversalEvidence> changeTraversals, IReadOnlyList<EngineeringFactEvidence> sapFacts, RelationshipResolutionResult? relationshipResolution, string? partId, out string summary, out EngineeringFactEvidence[] includedFacts)` in `ImpactAnswerService.cs`. It consumes the existing change traversal, resolved target, and retrieved facts and returns false when no supported facts are available to summarize. Format:

- Change Notice number, status, description, and task when present.
- Current inventory metrics, value, plant, and units when present.
- Movement count and unique document list with net quantity/value deltas.
- Accounting document/line counts and concise available financial/production-order/G/L impacts.
- Existing history counts, net deltas, and reconciliation/reconstruction metrics.

Use only already retrieved field IDs and existing fact evidence. Run this formatter after existing bounded retrieval completes and before generic synthesis. For every request classified for broad WC→SAP composition, return deterministically: if the formatter has no supported facts, return a no-evidence/partial result instead of falling through to map/reduce. Preserve evidence and citation IDs in result sources/facts.

- [ ] **Step 5: Run focused and narrow regression tests**

Run:

```powershell
dotnet test '.\OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore --filter 'FullyQualifiedName~ImpactAnswerServiceTests'
```

Expected: composition tests and existing narrow WC→SAP deterministic route tests pass; no unrelated failures are introduced.

- [ ] **Step 6: Update the relationship guide**

Document that broad WC→SAP impact questions compose the existing change and material facts deterministically, and list the sections surfaced. State that narrow routes and relationship resolution remain unchanged.

- [ ] **Step 7: Validate the diff**

Run:

```powershell
git diff --check
```

Expected: no whitespace errors.
