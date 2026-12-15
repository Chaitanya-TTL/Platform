# Windchill–Codebeamer Dual Retrieval Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add payload-free, request-correlated Windchill–Codebeamer diagnostics and use them to evaluate 15 explicit and attribute-led live questions.

**Architecture:** Extend the existing `CopilotExecutionTrace` event summaries in `ImpactAnswerService`; keep the current event schema, logger, and full-payload opt-in unchanged. Add one evaluation question set and ledger, then run each question through a fresh Copilot conversation and use the new trace detail to diagnose failures before proceeding.

**Tech Stack:** C# / .NET 10, existing `ICopilotExecutionTrace`, xUnit, existing local Orchestration API and frontend, Markdown evaluation artifacts.

**Spec:** [2026-12-10-windchill-codebeamer-dual-retrieval-design.md](../specs/2026-12-10-windchill-codebeamer-dual-retrieval-design.md)

## Global Constraints

- Routine traces contain no raw question text, source values, retrieved passages, prompts, or answers.
- Full-payload tracing stays disabled; use stable reason codes and aggregate counts. It remains prohibited in Production.
- Do not add or increase timeouts; a live answer over 20 seconds is a failed evaluation.
- Use the accepted `steering` investigation and record its actual snapshot revision.
- Preserve every supplied candidate and do not infer an individual Part-to-Requirement assignment.

## Review Focus

- Attribute-led questions omit application names: verify both expected source applications and their field IDs are selected. **Task 1:** assert inferred route and field IDs; **Task 3:** verify in each implicit prompt's trace.
- One source returns no facts: distinguish a successful empty retrieval from a skipped or failed stage. **Task 1:** assert zero-result retrieval outcome and per-source counts.
- Context compilation omits candidates: expose grouped omission counts and stable reason codes without identifiers. **Task 1:** test an omitted-candidate fixture.
- Conflicting or duplicate source facts exist: retain them and report their per-field counts rather than collapsing them. **Task 1:** use distinct facts from both applications in the trace fixture.
- A request fails after successful retrieval: correlate prompt/model/citation stage outcomes and final disposition. **Task 1:** assert stage events and citation counts on a model failure; **Task 3:** capture the complete correlated summary-event sequence for any live failure.

---

### Task 1: Add payload-free cross-application trace detail

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/ai-runtime/phase-1-local-setup.md`

**Interfaces:**
- Consumes: Existing `ICopilotExecutionTrace`, `CopilotExecutionTraceEventFactory`, and runtime retrieval/context/answer results.
- Produces: Existing trace events with additional summary fields: route selection (`windchillCodebeamerPathSelected`, `selectionReasonCode`, explicit-name booleans), requested app/field IDs, fact counts grouped by app/field at retrieval and answer, context inclusion/omission counts grouped by app/kind/`ContextCandidateDecision.ReasonCode`, and final citation coverage. Do not add record/candidate IDs or values.

- [ ] **Step 1: Write failing summary-trace tests**

Add focused tests using the existing recording trace fixture:

- `AnswerAsync_ReportsExplicitWindchillCodebeamerRoute`
- `AnswerAsync_ReportsRouteDecisionForAttributeLedQuestion`
- `AnswerAsync_TracesZeroRetrievalAndOmissionCountsBySource`
- `AnswerAsync_TracesModelFailureAfterSuccessfulRetrieval`
- `AnswerAsync_SummaryTraceContainsNoQuestionOrFactValues`

Use facts from both `windchill` and `codebeamer`, including multiple distinct facts for one source field. Assert that an explicit query reports the actual selected applications/field IDs and that an attribute-led query with both sets of fields reports the actual route decision without changing routing behavior in this diagnostics task. Assert per-application/per-field counts at retrieval and answer, omission reason-code groups, citation totals, correlated model failure disposition, and absence of raw question text, fact values, record IDs, and full payloads from summary events.

- [ ] **Step 2: Run the focused test and verify it fails**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~AnswerAsync_ReportsExplicitWindchillCodebeamerRoute|FullyQualifiedName~AnswerAsync_ReportsRouteDecisionForAttributeLedQuestion|FullyQualifiedName~AnswerAsync_TracesZeroRetrievalAndOmissionCountsBySource|FullyQualifiedName~AnswerAsync_TracesModelFailureAfterSuccessfulRetrieval|FullyQualifiedName~AnswerAsync_SummaryTraceContainsNoQuestionOrFactValues" --logger "console;verbosity=minimal"
```

Expected: FAIL because the additional summary diagnostics are not yet emitted.

- [ ] **Step 3: Implement the minimum trace summary fields**

Extend the existing event payloads in `ImpactAnswerService.cs`. Aggregate counts from the existing typed plans, retrieval results, compiler omissions, and final result. Use stable reason codes, retain source application/field IDs, and do not serialize raw question/evidence/prompt/answer content. Do not change retrieval or answer behavior.

- [ ] **Step 4: Run focused telemetry regressions**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"
```

Expected: all `ImpactAnswerServiceTests` pass, including the new summary-privacy and grouped-count assertions.

- [ ] **Step 5: Update local trace documentation**

Document the new summary fields and reaffirm that raw payload tracing remains opt-in, disabled by default, and prohibited in Production. Recommend enabling it only briefly in Development with synthetic data when absolutely necessary.

### Task 2: Create the 15-question replay artifacts

**Files:**
- Create: `OrchestrationPlatform/docs/windchill-codebeamer-dual-retrieval-question-set.md`
- Create: `OrchestrationPlatform/docs/windchill-codebeamer-dual-retrieval-test-log.md`

**Interfaces:**
- Consumes: The approved 15 prompts and rubrics in the design doc.
- Produces: A stable test set with 7 explicit-name questions and 8 attribute-led questions, plus a ledger with columns for prompt, readable answer, quality verdict, browser duration, request ID/snapshot revision, and correlated trace outcome.

- [ ] **Step 1: Create the question set and ledger**

Copy the 15 approved prompts from the design, preserve the explicit/implicit split, and define rubric checks for both applications selected/retrieved, exact values and citations, evidence gaps, relationship scope, and the 20-second limit.

- [ ] **Step 2: Verify prompt constraints and question count**

Check the question set contains exactly 15 prompts, that prompts 1–7 each include both exact application names, and prompts 8–15 include neither “Windchill” nor “Codebeamer.”

### Task 3: Run the live evaluation and harden evidenced failures

**Files:**
- Update: `OrchestrationPlatform/docs/windchill-codebeamer-dual-retrieval-test-log.md`
- Add focused tests and modify production code only if a trace-backed failure requires it.

**Interfaces:**
- Consumes: Task 1's trace fields and Task 2's stable prompts/rubrics.
- Produces: 15 correlated live outcomes and a final scorecard. Every failure is paired with its root cause, regression test, fix, and passing replay.

- [ ] **Step 1: Verify local app readiness and snapshot**

Check the existing frontend and API are responsive and that the `steering` investigation is still on the accepted revision. Restart only a specific app process if required by the rebuilt assemblies; record the revision used.

- [ ] **Step 2: Run prompts 1–7 in fresh Copilot conversations**

For each question, record browser submit-to-final elapsed time and correlate the API trace by request ID. Confirm both source applications and requested field IDs appear in the retrieval plan and that the trace records their result counts separately, then grade factual accuracy, completeness, citations, and scope.

- [ ] **Step 3: Run prompts 8–15 in fresh Copilot conversations**

Use the same rubric and verify the trace attributes each implicit query to both source applications based on its requested fields, not explicit application names.

- [ ] **Step 4: Diagnose each failed replay before advancing**

At 20 seconds, stop an unfinished request, capture its terminal trace, and classify the failure stage. For an attribute-led routing failure, first add a failing planner/interpreter regression proving that the Windchill and Codebeamer fields select the intended two-source path without application-name mentions. Make the smallest behavior change consistent with the design, run its focused tests, then replay that question before continuing. Apply the same regression-first process to failures at other stages.

- [ ] **Step 5: Verify the final evaluation record**

Confirm all 15 prompts have a readable Copilot response or explicit stopped outcome, a satisfaction verdict, a browser duration, and correlated terminal diagnostics. Report the scorecard and any unresolved failures without marking them as passes.
