# Windchill Multi-Application Answer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a Windchill-anchored all-application answer route for Codebeamer, Configit, and SAP while preserving every existing single-pair pipeline.

**Architecture:** Gate additive field planning and cross-application answer composition on a normalized request for Windchill, Codebeamer, Configit, and SAP plus a Windchill part/native-ID anchor. Reuse the current pair context builders; requests outside that gate retain the existing planner and summary behavior.

**Tech Stack:** .NET 10, C#, xUnit, existing Lattice.AI.Runtime planner, context compiler, answer service, and browser replay ledger.

**Spec:** [../specs/2026-12-11-windchill-multi-application-design.md](../specs/2026-12-11-windchill-multi-application-design.md)

## Global Constraints

- Scope the new behavior to a request whose normalized application set includes Windchill, Codebeamer, Configit, and SAP and has a Windchill part/native-ID anchor.
- Keep all other requests on their current path. Do not broaden fields or application scope on pair requests as a side effect.
- Preserve exact facts, citations, provenance, source separation, warnings, and the answer-v2 schema.
- Target an end-to-end response under 20 seconds through measurement and route-local optimization, not by adding a timeout.
- Do not infer cross-application relationships, merge distinct records, or relax current evidence requirements.
- Inspect and preserve current uncommitted changes in affected files before implementation; do not revert unrelated work or commit it with this change.

## Review Focus

- **A native Windchill ID is the selector, not another application's identifier.** Test both native-ID and part-number anchors and require the Windchill identity field without conflating IDs.
- **A four-application request without a Windchill part/native-ID anchor is not this route.** Test the gate rejects an unanchored request.
- **A current pair request must not gain fields or contexts from the other applications.** Test Windchill-to-Codebeamer, Windchill-to-Configit, and Windchill-to-SAP requests remain on the existing path.
- **One selected application may have no matching fact or citation.** Test that the answer reports the gap rather than inventing a value or citing another application.
- **Conflicting records and values must stay separate.** Test that each fact retains its application and citation and no unsupported direct relationship is produced.

---

### Task 1: Gate All-Application Field Planning

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`
- Modify only if the regression exposes a gate-specific issue: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`

**Interfaces:**
- Consumes: `ResolveFieldIds(string question, FactualFieldRegistry registry, IReadOnlyList<string>? requestedApplications)` and the application's normalized list from `ResolveApplications`.
- Produces: `internal static bool IsWindchillAllApplicationRequest(string question, IReadOnlyList<string>? requestedApplications)`, true only when the list includes `windchill`, `codebeamer`, `configit`, and `sap` and the question contains a Windchill part-number or native-ID anchor.

- [ ] **Step 1: Capture the existing pair-route baseline**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore -p:BuildProjectReferences=false --filter "FullyQualifiedName~ResolveFieldIds_PlansExplicitAndAttributeLedWindchillConfigitQuestions|FullyQualifiedName~Interpret_PlansWindchillCodebeamerRelationshipWithCandidateIdentityFields|FullyQualifiedName~Interpret_PlansConnectedPartStockQuestionWithIdentityAndStockFields" --logger "console;verbosity=minimal"
```

Expected: existing Windchill-to-Configit, Windchill-to-Codebeamer, and Windchill-to-SAP tests pass. If any fail before changes, record the baseline failure and keep it separate from this work.

- [ ] **Step 2: Add failing gate and field-union tests**

Add `IsWindchillAllApplicationRequest_RequiresAllApplicationsAndWindchillAnchor` in `QuestionPlanningTests.cs`. Cover a positive request with all four applications and each anchor form, then negative cases missing one application or missing the part/native-ID anchor.

Add `Interpret_ResolvesFieldsForWindchillAllApplicationRequest` using a self-contained question requesting Codebeamer requirement title/status, Configit rule expression/enabled value, and SAP material number/stock/plant/unit. Assert the workload includes all requested per-application fields plus `windchill.part.identity`.

Add `Interpret_DoesNotExpandWindchillPairRequestsToOtherApplications` covering the three existing Windchill pair requests; assert each contains only its current requested application fields.

Add `ContextCompiler_IncludesAllRequestedWindchillPairContextsForAllApplicationWorkload`. Supply the all-application workload fields and synthetic evidence for the three target applications. Assert all three pair context blocks are present and each carries only its own application's facts and evidence.

- [ ] **Step 3: Run the new tests and confirm they fail**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore -p:BuildProjectReferences=false --filter "FullyQualifiedName~IsWindchillAllApplicationRequest_RequiresAllApplicationsAndWindchillAnchor|FullyQualifiedName~Interpret_ResolvesFieldsForWindchillAllApplicationRequest|FullyQualifiedName~Interpret_DoesNotExpandWindchillPairRequestsToOtherApplications|FullyQualifiedName~ContextCompiler_IncludesAllRequestedWindchillPairContextsForAllApplicationWorkload" --logger "console;verbosity=minimal"
```

Expected: the positive field-union and context-selection cases fail because the current pair predicate takes precedence; pair-route baseline tests remain unchanged.

- [ ] **Step 4: Add the narrow gate and additive filter branch**

Implement `IsWindchillAllApplicationRequest` in `FactFieldNeedResolver.cs`. In `ResolveFieldIds`, use an additive per-application field filter only when this gate is true: retain fields for each selected source application and include explicitly requested Windchill fields/identity. For false, preserve the current Codebeamer, Configit, and general application-filter branches without changing their predicates or ordering. If the context regression still fails after the union reaches the compiler, make only the smallest gate-scoped correction in `ContextCompiler.cs`; do not broaden a pair builder's selection rule.

- [ ] **Step 5: Run the new and pair-route tests**

Run the same commands from Steps 1 and 3, plus:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore -p:BuildProjectReferences=false --filter "FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~WindchillSapRelationshipContextBuilderTests" --logger "console;verbosity=minimal"
```

Expected: all-application planner, context-selection, and gate tests pass; all existing pair-route and pair-context tests retain their pre-change behavior.

### Task 2: Compose the All-Application Answer Without Overwriting

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: Task 1's all-application gate, selected pair contexts, and current Codebeamer/Configit summary builders.
- Produces: a gated answer summary that retains the synthesized answer and applicable pair-specific sections, plus all supported structured facts, evidence, and citations.

- [ ] **Step 1: Add a failing answer-composition regression**

Add `AnswerAsync_ComposesAllApplicationSummariesAndPreservesCitedFacts`. Use distinct synthetic Windchill, Codebeamer, Configit, and SAP facts with unique citations, including at least one unsupported/missing field and conflicting values tied to different source records. Assert:
  - the answer has the answer-v2 shape;
  - its summary retains the synthesized SAP/Windchill information and both Codebeamer and Configit candidate sections;
  - every supported fact and citation remains attributable to its source application;
  - a supplied missing-data warning is retained without a fabricated value;
  - no direct cross-application relationship is introduced without relationship evidence.

- [ ] **Step 2: Run the new test and confirm it fails**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore -p:BuildProjectReferences=false --filter "FullyQualifiedName~AnswerAsync_ComposesAllApplicationSummariesAndPreservesCitedFacts" --logger "console;verbosity=minimal"
```

Expected: the Configit-specific summary overwrites an earlier summary section or one of the source facts/citations is lost.

- [ ] **Step 3: Add route-gated summary composition**

In the final answer assembly in `ImpactAnswerService.cs`, detect the same all-application gate used for planning. For that route only, compose non-empty synthesized and pair-specific summaries instead of assigning the Configit summary over the current result. Preserve the existing assignments and `CarryForwardApplicationPackFacts` behavior for all requests outside the gate.

- [ ] **Step 4: Run answer and pair-summary regressions**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore -p:BuildProjectReferences=false --filter "FullyQualifiedName~AnswerAsync_ComposesAllApplicationSummariesAndPreservesCitedFacts|FullyQualifiedName~AnswerAsync_PassesOneCitationBackedFactPerRequestedApplicationToContextCompiler|FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"
```

Expected: all selected answer tests pass, including the generic four-application answer case and existing pair-summary behaviors.

### Task 3: Validate Pair-Pipeline Safety and the Latency Target

**Files:**
- Update: `OrchestrationPlatform/docs/windchill-multi-application-copilot-test-log.md`
- No additional runtime changes unless phase telemetry identifies a route-local latency bottleneck.

**Interfaces:**
- Consumes: the implemented gated route and existing trace/phase telemetry.
- Produces: a replay record proving pair-route non-regression, multi-application answer quality, provenance, and end-to-end latency.

- [ ] **Step 1: Run the focused regression set**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore -p:BuildProjectReferences=false --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~WindchillSapRelationshipContextBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"
```

Expected: all targeted tests pass. Compare the three existing pair routes and generic four-application test against the baseline from Task 1; there must be no added application fields, contexts, or summary changes on those routes.

- [ ] **Step 2: Replay self-contained all-application questions**

Replay part-number and native-ID variants that explicitly request facts from Codebeamer, Configit, and SAP. Also replay representative Windchill-to-Codebeamer, Windchill-to-Configit, and Windchill-to-SAP requests and compare them with their existing ledgers. Record the question, response, request/trace IDs, selected applications/fields, per-application fact and citation counts, relationship states, and full browser elapsed time in the multi-application ledger. Do not reuse Q2's ambiguous “same facts” wording.

- [ ] **Step 3: Verify the end-to-end latency target**

Expected: each completed all-application replay finishes in under 20 seconds without a timeout. If a replay misses the target, use its phase telemetry to identify the slow stage and make a separately testable optimization limited to the gated route; rerun the replay and the focused regression set. Do not omit an application or evidence to meet the target.

- [ ] **Step 4: Confirm pair-pipeline non-regression and record results**

Expected: existing Windchill-to-Codebeamer, Windchill-to-Configit, and Windchill-to-SAP tests pass; replay answers preserve each application's facts and citations without inventing relationships. Append the measured results and any remaining limitations to the ledger.
