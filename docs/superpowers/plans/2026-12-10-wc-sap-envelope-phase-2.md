# WC→SAP Envelope Phase 2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Expose existing Windchill change and SAP movement, accounting, history, and entity-inventory data through deterministic bounded traversal paths.

**Architecture:** Reuse the existing explicit-ID resolution, fact registry, context package, and relationship snapshot. Add only question routing and answer formatting around data already in `EngineeringFacts`, `RelationshipTraversals`, and the accepted Steering snapshot; do not add graph search or relationship resolution stages.

**Tech Stack:** C# / .NET 9, ASP.NET Core, xUnit, Next.js/TypeScript, Vitest.

**Spec:** Current user request: “WC→SAP Envelope Phase 2 (Focus on Existing Data, Not New Relationships)”

## Global Constraints

- WC→SAP relationship resolution remains resolved once and trusted; no relationship re-resolution or re-validation may be added.
- No new applications, relationship systems, graph frameworks, confidence systems, trust layers, scoring, ranking, chain verification, or guardrails.
- Use only existing snapshot entities and existing structural relationships:
  - Windchill part `OR:wt.part.WTPart:1717121`
  - change notice `OR:wt.change2.WTChangeOrder2:1715108`
  - change task `OR:wt.change2.WTChangeActivity2:1715126`
  - SAP material `MAT7893`
- SAP entity inventory is a fixed bounded list:
  Material, Stock Metrics, History Metrics, Material Movements, Accounting Documents, Accounting Lines, SAP Product Detail Entities, SAP Field Entities.
- Missing data remains missing. No synthetic entities or relationships may be created.
- Existing exact facts remain source-backed and must retain evidence/citation IDs.
- Answer synthesis must not be used for the required inventory or enumeration questions.
- Existing successful answers remain mandatory regressions and must stay unchanged:
  - `What SAP Material is connected to Windchill Part OR:wt.part.WTPart:1717121?`
  - `What is the blocked stock for Windchill Part OR:wt.part.WTPart:1717121?`
  - `What is the unrestricted stock for Windchill Part OR:wt.part.WTPart:1717121?`
  - `What plant and unit are reported for the blocked stock connected to Windchill Part OR:wt.part.WTPart:1717121?`
  - `Summarize all engineering and supply-chain information connected to Windchill Part OR:wt.part.WTPart:1717121.`

## Review Focus

- `What change notices...` must enumerate the one existing notice and stop, instead of returning generic no-evidence text. Test in Task 1.
- `What change activities...` must use the existing `implements` edge and include task `1715126`, without inferring another task. Test in Task 1.
- Movement questions must preserve all three real movement documents and their exact quantities/values. Test in Task 2.
- Accounting questions must preserve document-to-line separation and all available fields. Test in Task 3.
- History questions must preserve reconciliation/reconstruction text and exact counts/deltas. Test in Task 4.
- The inventory questions must return fixed bounded counts and never invoke the model, including when a count is zero. Test in Task 5.

---

### Task 1: Deterministic Windchill Change/Change-Task Traversal

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: existing `EngineeringFacts`, `ContextPackage.RelationshipTraversals`, and
  `windchill.change-notice.*` / `windchill.change-task.*` field IDs.
- Produces: a direct answer containing:
  `Change Notice 00042`, native ID `OR:wt.change2.WTChangeOrder2:1715108`,
  status `Implementation`, description `ECN for Orch Platform`, and connected task
  `OR:wt.change2.WTChangeActivity2:1715126`.

- [ ] **Step 1: Add failing tests for change-notice and change-task questions**

Add tests to `ImpactAnswerServiceTests.cs` that call:

```text
What change notices are connected to Windchill Part OR:wt.part.WTPart:1717121?
What change activities are associated with this part?
Which engineering changes affected this part?
What change notice introduced this revision?
```

Assert:

```text
number = 00042
native ID = OR:wt.change2.WTChangeOrder2:1715108
status = Implementation
description = ECN for Orch Platform
connected task = OR:wt.change2.WTChangeActivity2:1715126
```

Assert the tests fail before implementation because the answer contains no supporting claims/facts or because the model is invoked.

- [ ] **Step 2: Run the focused tests and verify they fail**

Run:

```powershell
dotnet test '.\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~ChangeNotice'
```

Expected: FAIL on missing change traversal or model fallback.

- [ ] **Step 3: Register change-question intent**

In `QuestionInterpreter.cs` and `QuestionWorkloadPlanner.cs`, recognize only:

- `change notice`
- `change notices`
- `engineering changes`
- `change activities`
- `change notice introduced this revision`

Set the existing workload to exact Windchill change facts rather than exhaustive/map-reduce classification. Do not add a new relationship resolver.

- [ ] **Step 4: Implement direct existing-relationship formatting**

In `ImpactAnswerService.cs`, add a private deterministic branch that is selected only by the new exact workload category. It must:

- Traverse existing `affected-by` and `implements` relationship evidence already in the context.
- Read existing change-notice/change-task facts.
- Return notice and task values directly.
- Return no extra entities or relationships.
- Preserve evidence and citation IDs for returned facts.

- [ ] **Step 5: Run focused tests and verify they pass**

Run the focused test command. Expected: all added change traversal tests pass.

- [ ] **Step 6: Live-verify both change questions**

Restart the API after rebuild and post both questions through `/api/lattice/investigations/{id}/copilot`.

Expected visible answers include notice `00042`, native ID `1715108`, status `Implementation`, and task `1715126`.

- [ ] **Step 7: Document and commit the change traversal**

Update the guide, document that no relationship discovery was added, and commit the task changes.

### Task 2: Deterministic SAP Material Movement Traversal

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: registered `sap.material-movement.*` fields and existing movement facts.
- Produces one deterministic record per movement document:
  `4900000311`, `4900000314`, `5000000200`.

- [ ] **Step 1: Add failing movement tests**

Add tests for:

```text
What material movements are associated with SAP Material MAT7893?
What inventory movements occurred?
What movement history exists?
What movement records are connected to this part through MAT7893?
```

Assert exact movement values already in the snapshot:

| Material document | Movement type | Posting date | Quantity delta | Inventory value delta |
|---|---|---|---:|---:|
| 4900000311 | 261 | 2016-08-25 | -1 | -500 INR |
| 4900000314 | 561 | 2016-08-25 | 10 | 5000 INR |
| 5000000200 | 101 | 2016-08-24 | 1 | 500 INR |

- [ ] **Step 2: Run the movement tests and verify they fail**

Run:

```powershell
dotnet test '.\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~MaterialMovement'
```

Expected: FAIL because no bounded movement route is selected or only broad synthesis is returned.

- [ ] **Step 3: Implement exact movement intent and formatting**

Recognize movement wording in the existing interpreter/planner and route to the existing
`sap.material-movement.*` field IDs. In `ImpactAnswerService.cs`, enumerate only
existing `CanonicalEntityKind == "material-movement"` facts. Return document-number
groups without model synthesis.

- [ ] **Step 4: Run movement tests and verify they pass**

Expected: 3 movement records with exact source values and citation IDs.

- [ ] **Step 5: Live-verify movement questions**

Post at least one direct movement question and verify the answer contains all three
documents before running any model call.

- [ ] **Step 6: Document and commit the movement traversal**

Document the bounded movement path and live values.

### Task 3: Deterministic SAP Accounting Traversal

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: existing `sap.accounting-document.*` and `sap.accounting-line.*` facts.
- Produces existing accounting documents `1000000050`, `1000000052`, `5000000017`
  and their 6 existing accounting lines.

- [ ] **Step 1: Add failing accounting tests**

Add tests for:

- `What accounting records are associated with SAP Material MAT7893?`
- `What financial records are connected to this material?`
- `What accounting impacts exist?`

Assert one document per existing number and preserve each available line field:
G/L account, profit center, business area, currency, quantity, signed amount,
debit/credit indicator, unit, and production-order reference where present.

- [ ] **Step 2: Run accounting tests and verify they fail**

Run:

```powershell
dotnet test '.\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~Accounting'
```

- [ ] **Step 3: Implement exact accounting intent and formatting**

Recognize accounting wording in the existing planner and route to existing
`sap.accounting-document.*` and `sap.accounting-line.*` field IDs. Format
documents and lines separately. Never invent missing fields.

- [ ] **Step 4: Run accounting tests and verify they pass**

Expected: exactly 3 documents and 6 lines, with no model call.

- [ ] **Step 5: Live-verify one accounting question**

Post the accounting question and confirm document and line counts are visible.

- [ ] **Step 6: Document and commit the accounting traversal**

### Task 4: Deterministic SAP History/Reconciliation Traversal

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: existing `sap.history.*` facts.
- Produces exact movement count, accounting-line count, net deltas,
  reconstruction values, reconciliation states, and reconstruction method.

- [ ] **Step 1: Add failing history tests**

Add tests for:

- `What historical inventory activity exists for MAT7893?`
- `What inventory reconciliation exists?`
- `What valuation history exists?`
- `What historical impacts exist for this material?`

Assert exact values:

```text
Movement count = 3
Accounting-line count = 6
Net quantity delta = 10
Net inventory-value delta = 5000
Quantity reconstruction = +1 -1 +10 = 10
Value reconstruction = +500 -500 +5000 = 5000
Quantity reconciliation = Yes
Value reconciliation = Yes
Historical reconstruction method = running reconstruction from all accessible MATDOC rows
```

- [ ] **Step 2: Run history tests and verify they fail**

Run:

```powershell
dotnet test '.\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~History'
```

- [ ] **Step 3: Implement exact history intent and formatting**

Route history/reconciliation aliases to registered `sap.history.*` field IDs and
format existing facts directly; do not derive or synthesize new reconciliation values.

- [ ] **Step 4: Run history tests and verify they pass**

- [ ] **Step 5: Live-verify one history question**

- [ ] **Step 6: Document and commit the history traversal**

### Task 5: Bounded SAP Entity Inventory

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionInterpreter.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/QuestionWorkloadPlanner.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: `ContextPackage.EngineeringFacts` and fixed allowed entity-kind categories.
- Produces: deterministic counts only for:
  Material, Stock Metrics, History Metrics, Material Movements,
  Accounting Documents, Accounting Lines, SAP Product Detail Entities,
  SAP Field Entities.

- [ ] **Step 1: Add failing inventory tests**

Add tests for:

- `What other SAP entities are connected to SAP Material MAT7893?`
- `Show all entity types connected to SAP Material MAT7893.`
- `What records reference SAP Material MAT7893?`
- `What SAP entity types exist for MAT7893?`

Assert HTTP/answer behavior never calls the model and returns:

```text
Material: 1
Stock Metrics: 9
History Metrics: 9
Material Movements: 3
Accounting Documents: 3
Accounting Lines: 6
SAP Product Detail Entities: 9
SAP Field Entities: 70
```

- [ ] **Step 2: Run inventory tests and verify they fail**

Run:

```powershell
dotnet test '.\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj' --no-restore -p:BuildProjectReferences=false --filter 'FullyQualifiedName~SapEntityInventory'
```

- [ ] **Step 3: Implement fixed inventory classification**

In `ImpactAnswerService.cs`, detect the three inventory question shapes in a private
deterministic branch. Count only existing facts/entities by canonical kind:

- material/source-representation as Material
- stock-metric
- history-metric
- material-movement
- accounting-document
- accounting-line
- product-detail
- sap-field

Do not walk relationships or invoke the model.

- [ ] **Step 4: Run inventory tests and verify they pass**

- [ ] **Step 5: Live-verify all three inventory questions**

Verify no answer-model timeout and the fixed inventory list is returned.

- [ ] **Step 6: Add implementation report section**

Update `docs/windchill-sap-relationship-guide.md` with live Phase 2 results,
missing traversals, and no-change-note about new relationship architecture.

- [ ] **Step 7: Commit the inventory implementation**

### Task 6: Phase 2 Live Validation and Report

**Files:**
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`
- Create: `docs/superpowers/reports/2026-12-10-wc-sap-envelope-phase-2.md`
- Optional test script: no new production script

- [ ] **Step 1: Run focused .NET suites**

Run the existing .NET test project with the Phase 2 filters.
Expected: all phase-specific tests pass.

- [ ] **Step 2: Run frontend runtime parsing tests**

Run:

```powershell
Set-Location '.\OrchestrationPlatform\frontend'
npm run test -- features/lattice-next/copilot/tests/engineering-impact-runtime-client.test.ts
```

Expected: 20 tests pass.

- [ ] **Step 3: Rebuild and restart API**

Build the API and restart it on port `5212`. Verify `/health/ready`.

- [ ] **Step 4: Run live Phase 2 examples**

Post all success-criteria questions through the frontend Copilot route.
Capture status, answer, counts, and whether model synthesis was invoked.

- [ ] **Step 5: Write the implementation report**

Create `docs/superpowers/reports/2026-12-10-wc-sap-envelope-phase-2.md`
with:

1. Change Notice traversal results
2. Material Movement traversal results
3. Accounting traversal results
4. History/Reconciliation traversal results
5. SAP entity inventory implementation
6. Remaining missing traversal paths
7. Live validation examples

Also state:

- no WC→Codebeamer implementation
- no WC→Configit implementation
- no generic graph expansion
- no relationship re-validation or trust additions

- [ ] **Step 6: Final verification**

Run `git diff --check`, focused tests, live questions, and verify no unrelated files were modified by this plan.
