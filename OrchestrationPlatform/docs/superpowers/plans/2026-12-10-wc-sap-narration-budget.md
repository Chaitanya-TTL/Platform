# WC→SAP Narration Prompt Budget Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Allow narration-only WC→SAP prompts up to 40,000 estimated tokens when the configured model input limit still permits them.

**Architecture:** Add a dedicated narration budget rather than raising the shared broad-answer cap. Keep `ModelInputTokenBudget.Fits` as the deployment-context guard and include the estimate and both limits in the preflight trace.

**Tech Stack:** .NET 9, C#, xUnit, ASP.NET configuration.

**Spec:** `docs/superpowers/specs/2026-12-10-wc-sap-narration-budget-design.md`

## Global Constraints

- The narration budget defaults to and is capped at `40,000` tokens.
- A request must still fit within `MaxInputTokens - MaxOutputTokens`.
- Keep `BroadAnswerMaxPromptTokens` and map/reduce behavior unchanged.
- Do not change retrieval, deterministic facts/citations, routing, classification, or relationship resolution.

## Review Focus

- A narration prompt from 20,001 through 40,000 tokens must proceed only when the model input allowance permits it; cover with the narration preflight boundary test.
- A prompt above 40,000 tokens must not call the model; cover with the narration budget rejection test.
- A prompt under 40,000 tokens but over the model's remaining input allowance must not call the model; cover with the independent model-context guard test.
- An explicitly configured narration cap must map into `ModelConfiguration`; cover with the options mapping test.
- Shared broad-answer behavior must remain unchanged; assert its existing 20,000-token default and map/reduce cap in configuration tests.

---

### Task 1: Configure and apply the narration-only budget

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AiRuntimeOptions.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Generation/ModelContracts.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Generation/ModelConfigurationTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/ai-runtime/phase-1-local-setup.md`

**Interfaces:**
- Consumes: Existing `ModelConfiguration.MaxInputTokens`, `MaxOutputTokens`, and `ModelInputTokenBudget.Fits`.
- Produces: `AiRuntimeOptions.WindchillSapNarrationMaxPromptTokens` and `ModelConfiguration.WindchillSapNarrationMaxPromptTokens`, defaulting to `40_000`.

- [ ] **Step 1: Add configuration tests** for the `40_000` default, explicit option mapping, acceptance of `40_000`, and rejection of values outside `1..40_000`; assert the existing broad-answer default remains `20_000`.
- [ ] **Step 2: Run the focused configuration tests** with `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ModelConfigurationTests"`; expect the new budget assertions to fail before implementation.
- [ ] **Step 3: Add the narration-specific option and model property**, validate `1..40_000`, and map it in `AddAiRuntime`; do not change `BroadAnswerMaxPromptTokens`.
- [ ] **Step 4: Add narration preflight tests** proving (a) a 20,001-token prompt reaches the gateway when it fits the model allowance, (b) a prompt above 40,000 is rejected before the gateway, and (c) a prompt below 40,000 is still rejected when it exceeds `MaxInputTokens - MaxOutputTokens`.
- [ ] **Step 5: Use the narration-specific cap in `ImpactAnswerService`** and retain `ModelInputTokenBudget.Fits`; include estimated tokens, narration cap, model input cap, output reservation, and effective input budget in the prompt-rejection trace.
- [ ] **Step 6: Document `AiRuntime__WindchillSapNarrationMaxPromptTokens`** and its `40,000` default/range in the local setup guide, noting that the deployment input allowance remains the hard limit.
- [ ] **Step 7: Run focused .NET validation** with the configuration tests and `ImpactAnswerServiceTests.AnswerAsync_BroadImpactCompositionOmitsUnavailableSectionsAndHandlesNarrationFailure`; expect all selected tests to pass.
