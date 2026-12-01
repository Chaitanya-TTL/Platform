# Existing Route Exact-Fact Execution Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make exact structured-fact questions use the existing protected fact route without paying for investigation-wide graph or source-passage retrieval.

**Architecture:** The frontend fact service derives source and ontology versions from its accepted snapshot when an exact-fact-only request has no graph binding. The .NET runtime requests that route only for an exact-fact-only workload with resolved field IDs, then uses the returned version metadata as the empty graph context binding. Mixed and broad workloads keep their existing version-bound retrieval.

**Tech Stack:** .NET 10 / C#, ASP.NET Core, Next.js / TypeScript, Vitest, xUnit.

**Spec:** [Existing Route Exact-Fact Execution](../specs/2026-11-30-development-snapshot-exact-fact-execution-design.md)

## Global Constraints

- Do not add authentication, an answer-blocking classifier, validation gates, evidence caps, ranking cutoffs, or result suppression.
- Exact-fact-only means `ExactStructuredFact` is the sole retrieval category and at least one field ID resolved; otherwise preserve or broaden retrieval.
- Preserve existing authorization, investigation, request, trace, and response-version bindings.
- Preserve source-native meaning, exact values, units, provenance, authority, freshness, fallback status, evidence IDs, and citation IDs.
- Never present `fallback-snapshot` values as live SAP observations.
- Do not stage or commit changes; the worktree already contains unrelated user changes.

## Review Focus

- Exact-fact-only with no resolved field IDs must broaden retrieval rather than suppress other evidence; pin this in Task 3.
- Mixed exact-fact and impact workloads must retain graph retrieval and version comparison; pin this in Task 3.
- Exact-fact retrieval failure or an empty result must fall back to graph/source retrieval, not reduce answer opportunities; pin this in Task 3.
- Unrestricted stock must retain its unit and plant dimensions and their citations; pin this in Task 1.
- An unbound exact-fact query must use versions from the current accepted snapshot, while a supplied stale binding must retain the existing conflict behavior; pin this in Task 1.
- Stale fallback facts must remain answerable with their existing temporal/provenance metadata, not be dropped or described as live; pin this in Tasks 1 and 3.

---

### Task 1: Support Snapshot-Bound Fact Requests Without a Prior Graph Version

**Files:**
- Modify: `OrchestrationPlatform/frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.ts`
- Create: `OrchestrationPlatform/frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.test.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`

**Interfaces:**
- Update `retrieveFacts(investigationId, plan, binding, authorization)` so `binding` is `FactualEvidenceSnapshotBinding | undefined`.
- When `binding` is absent, load the current accepted snapshot and return its existing graph `snapshotRevision` and `ontologyVersion`.
- When `binding` is supplied, preserve the current exact version match behavior.
- Route-test the request body so omitted/null version fields reach the service as `undefined`; both fields must be supplied together when a binding is present.

- [ ] **Step 1: Add a failing test for unbound snapshot retrieval**

Add a service test that calls `retrieveFacts` without a version binding and asserts that the response returns the current snapshot revision and ontology version, the requested SAP facts, and their citation IDs. Include unrestricted stock dimensions for `unit=EA` and `plant=1001`. Add a route test that posts a plan with both version fields omitted and asserts the service receives no binding and the route returns the derived versions.

- [ ] **Step 2: Run the focused frontend test and confirm it fails**

Run from `OrchestrationPlatform\frontend`:

```powershell
npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts "app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.test.ts"
```

Expected: the unbound fact request is not accepted by the current service contract.

- [ ] **Step 3: Allow an optional version binding in the existing fact route**

In the route request type, accept both version fields as omitted/null or both as strings. Pass `undefined` to `retrieveFacts` only when both are absent; do not change the protected route authorization.

Update `loadBoundSnapshot` to compare supplied versions when present and otherwise use the current graph’s versions. Keep returning those versions with every fact response.

- [ ] **Step 4: Test unbound retrieval and existing mismatch behavior**

Add or retain a service test proving a supplied mismatched version still returns the existing `409` service error, and a route test that passes the paired binding to the service unchanged. Run the focused frontend test command from Step 2.

Expected: PASS, including fact values, unit/plant dimensions, provenance, freshness, fallback metadata, and citations.

---

### Task 2: Make Fact-Version Inputs Optional Across the .NET Adapter

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Evidence/PlmBrainServiceContracts.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainClient.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/FactEvidence/PlmBrainFactEvidenceRetrieverTests.cs`

**Interfaces:**
- Depends on Task 1’s route accepting an absent version binding.
- Change `FactEvidenceQuery.SourceVersion` and `.OntologyVersion` to nullable strings; retain the fields so existing mixed-workload callers remain source-compatible.
- Change `PlmBrainFactEvidenceRequest.SourceVersion` and `.OntologyVersion` to nullable strings.
- Keep `IPlmBrainClient.RetrieveFactEvidenceAsync(...)` accepting nullable expected versions.
- The retriever compares response versions to expected versions when supplied and returns the route’s versions when they are not.

- [ ] **Step 1: Add failing adapter tests**

Cover an unbound fact request that serializes without expected versions and accepts the response versions, while retaining investigation, authorization-decision, request, and trace binding. Also cover a mixed-workload request with versions supplied and verify they remain compared.

- [ ] **Step 2: Run the focused API test and confirm it fails**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PlmBrainFactEvidenceRetrieverTests" -c Release
```

Expected: the nullable-version request and response path is not yet supported.

- [ ] **Step 3: Update the .NET fact request and adapter binding**

Propagate nullable expected versions through the contracts and client. In `PlmBrainFactEvidenceRetriever`, preserve supplied-version comparisons and use the returned versions when no expectations were supplied. Do not relax request, investigation, or authorization-decision bindings.

- [ ] **Step 4: Run focused API and runtime contract tests**

Run the API test command from Step 2 and the runtime test command from Task 3 after its tests are added.

Expected: PASS; existing version-bound callers continue to send and compare both versions.

---

### Task 3: Route Exact-Fact-Only Requests Around Graph and Passage Retrieval

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Requests/QuestionWorkloadPlan.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ScopePlanning/ScopePlanner.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ScopePlanning/ScopePlannerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Depends on Tasks 1 and 2.
- Add `QuestionWorkloadPlan.IsExactStructuredFactOnly`, true only when `ExactStructuredFact` is the sole category and at least one field ID resolved. Use this same typed-plan property in both `ScopePlanner` and `ImpactAnswerService`.
- For that path, construct `FactEvidenceQuery` with null expected versions.
- After facts return, construct an empty `EvidenceRetrievalResult` binding from the fact result’s investigation, source version, ontology version, authorization decision, request ID, and trace ID. Keep graph collections empty.

- [ ] **Step 1: Add failing planner and runtime tests**

Add tests proving:
- Exact SAP field questions request the resolved fact fields and do not request source passages.
- Exact-fact-only with no resolved field IDs does not use the narrow path.
- Exact-fact-only with resolved IDs skips graph and source retrievers, calls the fact retriever with null version expectations, and reaches compilation/model generation when the fact result contains evidence.
- Exact-fact retrieval failure, unavailability, or an empty result broadens to graph/source retrieval and preserves the existing model path.
- A mixed exact-fact plus impact workload retains graph retrieval and passes its graph versions to fact retrieval.

- [ ] **Step 2: Run the focused runtime tests and confirm the new cases fail**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ScopePlannerTests|FullyQualifiedName~ImpactAnswerServiceTests"
```

Expected: new exact-fact tests fail because graph/source retrieval still runs and fact version expectations are mandatory.

- [ ] **Step 3: Update planning for exact-fact-only workloads**

In `ScopePlanner`, suppress the source-evidence plan only when `ExactStructuredFact` is the sole category and at least one field ID resolved. Preserve or broaden current planning when another category is present or no field IDs resolve.

- [ ] **Step 4: Skip unrelated runtime retrieval for the exact-fact-only path**

In `ImpactAnswerService`, branch on the typed workload plan before base graph retrieval. For the exact-only path, do not call investigation/impact or source-passage retrievers; retrieve facts with null expected versions and use their returned version metadata to create the empty graph binding for `ContextCompiler`. If the fact retrieval fails, is unavailable, or returns no facts, invoke the existing graph and source-evidence retrieval paths before compilation so other evidence can still support the answer.

Keep all other workloads on their existing paths. Preserve retrieval traces as “not requested” for stages skipped on successful exact fact retrieval; do not convert the narrow-workload decision into an answer eligibility check.

- [ ] **Step 5: Run focused runtime tests**

Run the command from Step 2.

Expected: PASS, including unchanged mixed-workload behavior and answer generation from returned facts.

---

### Task 4: Align Local PLM Route Configuration and Validate the Manual Questions

**Files:**
- Modify: `OrchestrationPlatform/docs/ai-runtime/phase-1-local-setup.md`

**Interfaces:**
- Depends on Tasks 1–3.
- Document `AiRuntime__PlmBrain__BaseAddress` as the URL of the running Next.js internal evidence routes. For the current setup, use `http://localhost:3001`; keep it configurable and do not change the general runtime default to a user-specific port.

- [ ] **Step 1: Update the local setup instructions**

Explain that the API and frontend must target the same frontend port. Show the environment-variable override for the current `3001` setup without changing production settings or the default used by other local configurations.

- [ ] **Step 2: Run the focused verification suites**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ScopePlannerTests|FullyQualifiedName~ImpactAnswerServiceTests"
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PlmBrainFactEvidenceRetrieverTests" -c Release
```

From `OrchestrationPlatform\frontend`, run:

```powershell
npm test -- features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts
```

Expected: all focused tests pass; mixed and broad paths remain unchanged.

- [ ] **Step 3: Verify the connected local route, then request user-led end-to-end validation**

Confirm the runtime points to the active frontend route and the fact response reports the snapshot’s revision, ontology version, citation IDs, and stale fallback status. Do not automatically resubmit the two failed Copilot questions; ask the user to retry them and record latency, retrieval stages, model calls, and citation coverage.
