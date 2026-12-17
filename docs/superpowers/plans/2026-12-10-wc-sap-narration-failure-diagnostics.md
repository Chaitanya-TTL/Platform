# WC→SAP Narration Failure Diagnostics Implementation Plan

> **For agentic workers:** Use `superpowers:executing-plans` to implement this plan task-by-task. Preserve all unrelated worktree changes.

**Goal:** Make WC→SAP narration failure categories visible in returned answers and correlated server traces.

**Architecture:** Keep the existing generic issue code and deterministic fallback. Include the branch-specific safe reason code in the returned issue message, and add bounded technical metadata to the existing correlated failure traces. The frontend already renders issue messages, so no response-contract change is needed.

**Tech Stack:** .NET 9, C#, xUnit, TypeScript, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-10-wc-sap-narration-failure-diagnostics-design.md`

## Global Constraints

- Keep `wc-sap-narration-unavailable` and partial-answer behavior unchanged.
- Show only a stable, non-sensitive failure category in the answer.
- Correlate structured trace diagnostics with request and trace IDs.
- Do not expose raw provider messages, prompts, model output, or evidence in the answer.
- Preserve deterministic summaries, facts, sources, citations, retrieval, and map/reduce behavior exactly.

## Review Focus

- Missing narration context: assert `narration-context-unavailable` and zero narration calls in the existing failure theory.
- Prompt assembly or budget failure: assert `narration-prompt-assembly-failed` or `narration-prompt-exceeds-configured-budget`; use the existing throwing and overestimating assemblers and assert the model is not called.
- Provider timeout or failure: assert `narration-provider-timeout` or `narration-provider-failed`; verify exception type and HTTP status when available in the trace, never in the answer.
- Response correlation mismatch: assert `narration-response-correlation-mismatch` and retain the deterministic result using a mismatched-response gateway test double.
- Invalid model output: assert `narration-output-invalid` and parser position metadata in the trace without exposing model output.
- Caller cancellation: retain the existing assertion that cancellation propagates and no partial narration issue is returned.

---

### Task 1: Surface Narration Failure Diagnostics

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts`

**Interfaces:**
- Consumes: the existing local `NarrationUnavailable(string reasonCode)` fallback, `WriteTrace`, `ValidationIssue`, and frontend issue-message mapping.
- Produces: the existing `wc-sap-narration-unavailable` issue with a safe reason code in its message, plus correlated trace diagnostics with the reason and bounded technical metadata.

- [ ] **Step 1: Add failing runtime tests**

Extend `AnswerAsync_BroadImpactCompositionOmitsUnavailableSectionsAndHandlesNarrationFailure` with expected reason-code data for provider failure, provider timeout, invalid output, missing context, prompt assembly failure, and prompt-budget failure. Add a mismatched-response gateway case. For each caught failure, assert the generic issue code remains, the issue message contains the matching reason code, deterministic summary/facts/sources remain unchanged, and `impact.narration.unavailable` contains that reason code and the request/trace IDs. Assert provider traces include exception type and HTTP status when available, parser traces include line/byte position when available, and no raw provider or model content appears in the issue message. Keep the existing caller-cancellation case asserting cancellation propagates.

- [ ] **Step 2: Run the focused runtime test and verify the assertions fail**

Run from the repository root:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests.AnswerAsync_BroadImpactCompositionOmitsUnavailableSectionsAndHandlesNarrationFailure"
```

Expected: existing fallback and generic-issue-code assertions pass; new response reason-code and bounded trace-metadata assertions fail.

- [ ] **Step 3: Add the safe reason code to the returned issue**

In `NarrationUnavailable`, append the supplied `reasonCode` to the issue message while retaining `WindchillSapNarrationUnavailableCode`, partial completeness, and the deterministic result unchanged.

- [ ] **Step 4: Add bounded provider and parser details to existing trace events**

For provider failures, include exception type and `HttpRequestException.StatusCode` when available in `model.invocation.failed`. For invalid JSON, include parser exception type and line/byte position when available in `model.output.parse-failed`. Do not add these details to the returned issue message or include raw response content.

- [ ] **Step 5: Verify the runtime failure cases**

Run the focused runtime test command from Step 2.

Expected: PASS; reason codes are present in issue messages and correlated trace events, and deterministic facts/citations remain unchanged.

- [ ] **Step 6: Add a user-visible routing assertion**

Extend the existing partial-answer routing test with `wc-sap-narration-unavailable` and a diagnostic issue message. Assert that the rendered answer contains the safe reason code while `runtime.issueCodes` retains the generic issue code.

- [ ] **Step 7: Run the focused frontend test**

Run from `OrchestrationPlatform\frontend`:

```powershell
npm test -- features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts
```

Expected: PASS; the issue message is visible in the answer without changing the runtime contract or deterministic content.
