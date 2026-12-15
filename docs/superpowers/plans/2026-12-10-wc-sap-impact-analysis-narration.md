# WC→SAP Impact Analysis Narration Implementation Plan

> **For agentic workers:** Follow this plan task-by-task. Keep changes scoped to the WC→SAP narration path and preserve the existing worktree changes.

**Goal:** Add a grounded LLM explanation to broad WC→SAP impact answers without replacing deterministic evidence sections, facts, or citations.

**Architecture:** Add a versioned, source-controlled prompt for the focused narration call. After the existing composer builds its deterministic answer, pass only already-selected WC→SAP evidence to the existing prompt assembler, model gateway, and parser; append only the parsed readable summary as an explanatory section. On narration failure, return the deterministic answer with an explicit partial-result issue.

**Tech Stack:** .NET 9, C#, embedded Markdown/JSON prompt resources, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-10-wc-sap-impact-analysis-narration-design.md`

## Global Constraints

- No new retrieval, relationship resolution, traversal, classification, or evidence-validation logic.
- Do not add impact scoring, risk/confidence models, or inferred business outcomes.
- Preserve deterministic fact values, evidence IDs, source IDs, and citations exactly.
- The narrated summary supplements rather than replaces deterministic evidence sections.
- Narration synthesizes related facts and explains relevance instead of restating every fact or producing one-to-one paraphrases.
- Narrow deterministic routes and map/reduce behavior remain unchanged.

## Review Focus

- **Model output contains altered facts/citations:** adopt only the parsed readable summary; assert deterministic `Facts` and `Sources` are unchanged.
- **Narration merely paraphrases each field:** require cross-domain synthesis and assert the dedicated prompt explicitly forbids one-to-one paraphrases.
- **Provider failure or invalid JSON:** keep deterministic sections and evidence, add `wc-sap-narration-unavailable`, and set completeness to partial.
- **No compiled package is available:** skip the model call and return the deterministic result with the same explicit partial-result issue.
- **Caller cancellation during narration:** propagate cancellation rather than converting it to a fallback answer.
- **Narration leaks into map/reduce or retrieval:** assert one narration call, zero map/reduce calls, and unchanged retrieval counts.

---

### Task 1: Add the Focused Narration Prompt

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/manifest.json`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/system-policy.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/domain-guidance.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/wc-sap-impact-narration/v1/impact-task.md`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/SourceControlledPromptCatalog.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptGovernanceTests.cs`

**Interfaces:**
- Consumes: `SourceControlledPromptCatalog.GetRequired(string id, string version)`.
- Produces: prompt bundle `wc-sap-impact-narration/v1`, with `answer-v2` output schema and the existing three required sections.

- [ ] **Step 1: Write the failing prompt-governance test**

Add a test that loads `wc-sap-impact-narration/v1`, checks its ID, version, and schema, and verifies its task instructions require explanation of activity and operational relevance while forbidding invented facts, relationships, risks, shortages, delays, and outcomes.

- [ ] **Step 2: Run the targeted test and verify it fails**

Run: `dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PromptGovernanceTests"`

Expected: the new test fails because the prompt bundle is not registered.

- [ ] **Step 3: Add and register the embedded prompt bundle**

Add the manifest and three prompt sections under `Prompts/wc-sap-impact-narration/v1`, register their embedded resource names in `Lattice.AI.Runtime.csproj`, and map the new ID/version to those resources in `SourceControlledPromptCatalog`.

- [ ] **Step 4: Run prompt-governance tests**

Run: `dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PromptGovernanceTests"`

Expected: PASS, including the new bundle test and existing prompt-version tests.

### Task 2: Append Narration to Deterministic WC→SAP Answers

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/windchill-sap-relationship-guide.md`

**Interfaces:**
- Consumes: the existing deterministic `ImpactAnswerResult`, its selected `EngineeringFactEvidence`, compiled `ContextPackage`, and the prompt bundle from Task 1.
- Produces: the same deterministic result with a separate `Impact Interpretation` section appended to `Summary`; the result's `Facts`, `Sources`, evidence IDs, and citation IDs remain unchanged.

- [ ] **Step 1: Update the broad-composition success test**

Supply a valid `answer-v2` model response with a grounded explanatory summary. Assert that the response retains all existing deterministic sections and values, appends the narrative under `Impact Interpretation`, preserves the deterministic facts and citations exactly, and makes one narration call with zero map/reduce calls and no additional retrieval.

- [ ] **Step 2: Run the focused success test and verify it fails**

Run: `dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ComposesBroadWindchillSapImpactFromDeterministicFacts"`

Expected: FAIL because the current broad-composition branch does not call the model or append narration.

- [ ] **Step 3: Add the narration call to the existing broad WC→SAP branch**

Build a request-bound context containing the already-selected WC→SAP facts and their source references, plus only the existing relationship evidence needed to explain supported cross-system connections. Use `wc-sap-impact-narration/v1` with the existing prompt assembler, gateway, and parser. Use only `AnswerCandidate.Summary`; append it after the unchanged deterministic summary as `Impact Interpretation`. Do not adopt model-generated facts, impacts, sources, or citations.

- [ ] **Step 4: Add failure and edge-case tests**

Cover provider failure, invalid model output, missing compiled package, and caller cancellation. For provider/parse/context failure, assert deterministic sections and evidence remain, `IssueCodes` contains `wc-sap-narration-unavailable`, and `Completeness` is `partial`; assert caller cancellation propagates. Verify existing narrow-route tests still do not enter this path.

- [ ] **Step 5: Implement explicit narration failure handling**

Keep the deterministic result as the fallback when narration cannot run or be parsed. Add the specific issue and partial completeness without swallowing caller cancellation or catching unrelated exceptions. Do not retry through map/reduce.

- [ ] **Step 6: Update the relationship guide**

Document that broad WC→SAP answers retain deterministic evidence sections and append a separate model-generated explanation, while facts and citations remain deterministic.

- [ ] **Step 7: Run focused runtime and prompt tests**

Run: `dotnet test Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~PromptGovernanceTests"`

Expected: PASS; no map/reduce regression and all focused narration/fallback assertions pass.

Do not commit as part of this work: the existing worktree contains extensive unrelated user changes.
