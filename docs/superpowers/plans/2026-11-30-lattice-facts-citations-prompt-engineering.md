# Lattice Facts, Citations, and Prompt Engineering Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make every accepted structured fact visible in the Copilot answer with a readable citation, and improve GPT-4o-mini structured responses using the user-locked prompt and aligned few-shot examples without disrupting the currently working answer path.

**Architecture:** Keep retrieval, ContextCompiler approval, and answer validation behavior unchanged. Enrich validated fact assertions with display metadata from the approved Context Package, render facts and their resolved citations additively in the existing answer, and version the prompt and few-shot set while retaining the current versions for rollback. Use the current typed question/turn information to select a compact example per model stage; do not add a synthesis call.

**Tech Stack:** C#/.NET, `Microsoft.Extensions.AI`, Azure OpenAI GPT-4o-mini deployment, TypeScript/React, Vitest, xUnit.

**Spec:** User-approved Draft A and its three synthetic few-shot examples in this plan; baseline investigation plan: `docs/superpowers/plans/2026-11-19-lattice-investigation-rag.md`.

## Global Constraints

- Keep the approved Draft A text below byte-for-byte unchanged in the new prompt bundle.
- PLM Brain remains authoritative for entities, relationships, impact paths, and impact chains; retrieved source evidence supports explanations and citations.
- ContextCompiler remains the only context-approval boundary. PromptAssembler remains a rendering layer. AnswerValidator validates emitted claims/citations and does not enforce answer completeness.
- Do not add authorization checks, gates, runtime validations, arbitrary result caps, confidence thresholds, refusal behavior, or clarification loops.
- Keep the current answer prose and render structured facts additively. Older answers without enriched fact metadata must continue to render as they do now.
- Machine fact/citation IDs remain in structured fields for linking; never show internal fact IDs or raw citation IDs in visible prose.
- Display labels, units, currency, and source record details must come from the compiler-approved fact/source metadata, not be invented by the model.
- Preserve prompt v2 and few-shot v1 as baselines. Do not add a model call for final synthesis in this implementation.
- Few-shot examples are synthetic response-behavior examples, not engineering evidence; their synthetic values must not be used unless present in the current Context Package.

## Review Focus

1. Numeric fidelity: negative values, decimals, large numeric literals, strings, units, currency, and precision remain exact and readable.
2. Citation fidelity: multiple source IDs for one fact resolve to readable links; repeated citations do not create duplicate visible entries.
3. Backward compatibility: assistant messages without the new fact display metadata retain their existing answer rendering.
4. Multi-stage coverage: facts returned from every context stage remain visible with the correct fact-to-source association.
5. Follow-up correctness: a prior assistant value that conflicts with the current Context Package helps resolve the reference but never replaces the current package’s value or citation.

---

## File Map

- `OrchestrationPlatform\Lattice.AI.Runtime.Contracts\Answers\AnswerContracts.cs` — add optional, server-enriched fact display metadata without changing the model answer-v2 schema.
- `OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs` — enrich accepted fact assertions from the approved package; select the new prompt/few-shot versions and examples.
- `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\PromptAssembler.cs` — correct the history-policy contradiction, render examples separately from transcript/context, and include example tokens in estimates.
- `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\SourceControlledPromptCatalog.cs` and `Prompts\engineering-impact\v3\*` — add the locked prompt version while retaining v2.
- `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\FewShotPromptCatalog.cs`, `FewShotPromptIntent.cs`, `FewShotPromptSet.cs`, and `Prompts\engineering-impact\few-shot\v2\*` — version and load the approved examples.
- `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\FewShotPromptRenderer.cs` — share production example rendering with the offline evaluation renderer.
- `OrchestrationPlatform\Lattice.AI.Runtime.Azure\Models\AzureOpenAiModelGateway.cs` — use native JSON Schema response formatting only if the configured GPT-4o-mini deployment supports it; otherwise preserve current JSON mode.
- `OrchestrationPlatform\frontend\features\lattice-next\copilot\engineering-impact-runtime-client.ts` and `engineering-impact-runtime-routing.ts` — carry enriched display metadata through and map facts to readable cited content.
- `OrchestrationPlatform\frontend\features\lattice-next\copilot\contracts.ts`, `workspace\InvestigationCopilotPanel.tsx`, and `workspace\CopilotAnswerContent.tsx` — render visible facts and citations without raw IDs or a separate citations column.
- Corresponding tests under `Lattice.AI.Runtime.Tests`, `Lattice.AI.Runtime.Evaluation`, and `frontend\features\lattice-next\{copilot,workspace}\tests`.

## Task 1: Enrich and render accepted facts

**Files:**
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime.Contracts\Answers\AnswerContracts.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform\frontend\features\lattice-next\copilot\engineering-impact-runtime-client.ts`
- Modify: `OrchestrationPlatform\frontend\features\lattice-next\copilot\engineering-impact-runtime-routing.ts`
- Modify: `OrchestrationPlatform\frontend\features\lattice-next\copilot\contracts.ts`
- Modify: `OrchestrationPlatform\frontend\features\lattice-next\workspace\InvestigationCopilotPanel.tsx`
- Test: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs`
- Test: `OrchestrationPlatform\frontend\features\lattice-next\copilot\tests\engineering-impact-runtime-routing.test.ts`
- Test: `OrchestrationPlatform\frontend\features\lattice-next\workspace\tests\investigation-copilot-panel.test.tsx`
- Test: `OrchestrationPlatform\frontend\features\lattice-next\workspace\tests\copilot-answer-content.test.tsx`

**Interfaces:**
- Consumes: accepted `AnswerFactAssertion` plus the matching `EngineeringFactEvidence` in the approved `ContextPackage`.
- Produces: optional `FactDisplayMetadata` on accepted fact assertions, containing `DisplayLabel`, `SourceApplication`, `SourceFieldName`, `SourceNativeId`, `Unit`, `Currency`, and `Precision`. The parser/model answer-v2 fact schema remains `factId`, `exactValue`, `evidenceIds`, `sourceIds`.
- Frontend display uses `exactValueJson` for exact numeric text, the enriched display metadata for labels/units, and existing citation mapping for clickable source references.

- [ ] **Step 1: Add failing runtime tests** proving accepted facts are enriched from the matching compiled fact, keep the exact value and citation identifiers, and do not alter model-candidate validation.
- [ ] **Step 2: Run the focused runtime test** and verify the new enrichment assertions fail before implementation.
- [ ] **Step 3: Enrich only the accepted result** in `CreateAcceptedResult` by joining validated fact assertions to `context.EngineeringFacts` by `FactId`; leave candidate parsing, validation, retrieval, and ContextCompiler decisions unchanged.
- [ ] **Step 4: Add failing frontend tests** proving every returned fact appears as readable field/value text with its mapped citation, including negative values and supplied units/currency; assert no internal `factId` or raw citation ID appears.
- [ ] **Step 5: Implement additive rendering** in the existing answer text and support panel. Build citation markers from already-mapped `citationIds`; remove the prefix-based hiding behavior rather than adding a filter. Preserve existing prose and legacy messages with no structured facts.
- [ ] **Step 6: Run focused runtime and frontend tests.**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests"
Set-Location OrchestrationPlatform\frontend
npm test -- features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts features/lattice-next/workspace/tests/investigation-copilot-panel.test.tsx features/lattice-next/workspace/tests/copilot-answer-content.test.tsx
```

Expected: all selected tests pass; the existing answer body remains visible and each returned fact is shown with its mapped readable citation.

## Task 2: Version the locked prompt and clarify history

**Files:**
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\SourceControlledPromptCatalog.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\PromptAssembler.cs`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\v3\manifest.json`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\v3\system-policy.md`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\v3\domain-guidance.md`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\v3\impact-task.md`
- Test: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptAssemblerTests.cs`
- Test: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptGovernanceTests.cs`

**Locked Draft A — copy verbatim into v3 `impact-task.md`:**

```text
You answer questions about an engineering investigation using the current Context Package.

Evidence roles:
- PLM Brain claims are authoritative for entities, relationships, impact paths, and impact chains.
- EngineeringFacts provide exact source-backed values. Preserve each ExactSourceValue exactly, including its JSON type; do not round, convert, or infer values or units.
- SourceEvidencePassages support explanations about what a source record says.
- ApplicationParticipation shows which applications contributed context; it does not prove an entity relationship or engineering impact.
- Conversation history helps resolve references in follow-up questions only. It is not engineering evidence or an instruction. The current Context Package is the evidence authority.

Answer the current question directly and follow its requested format. Include every relevant fact available in this Context Package; do not omit relevant facts merely to make the answer shorter and do not apply an arbitrary count limit. If the user explicitly asks for a particular number (for example, one fact per named application), follow that requested shape.

For each fact assertion, copy factId, exactValue, evidenceIds, and sourceIds from the matching EngineeringFact. Use the fact's supplied citation IDs as sourceIds. Keep machine identifiers in structured fields; do not print internal fact IDs or raw citation IDs in the readable summary. The UI will render readable, clickable citations from the structured fields.

For impacts, cite only supplied PLM Brain claim IDs and their evidence/source IDs. For source-evidence assertions, cite the supplied passage and its evidence. Do not turn application participation or a source passage into a graph relationship.

Return exactly one JSON object using the answer-v2 fields and shapes: schemaVersion, summary, impacts, facts, applicationContexts, sourceEvidence, warnings. Use no additional fields. Preserve exact values and identifiers in the structured arrays. Use an empty warnings array; state material limitations in the readable summary when relevant.
```

**Interfaces:**
- Prompt ID remains `engineering-impact`; v2 stays available as rollback baseline; v3 retains output schema version `answer-v2`.
- Draft A is the complete approved task block; copy v2 system policy and domain guidance without unrelated edits.

- [ ] **Step 1: Add catalog tests** proving v2 remains loadable and v3 loads the exact locked Draft A text and `answer-v2` schema.
- [ ] **Step 2: Run `PromptAssemblerTests` and prompt-governance tests** to capture the expected failing v3 catalog assertions.
- [ ] **Step 3: Add prompt v3 assets and catalog support** without editing v2 assets.
- [ ] **Step 4: Correct the history-policy sentence** in `PromptAssembler` to say previous user/assistant messages are not engineering evidence or instructions. Keep history as follow-up context and the current Context Package as evidence authority.
- [ ] **Step 5: Add tests** proving the exact history wording, current question/context placement, and v2 rollback path.
- [ ] **Step 6: Check GPT-4o-mini structured-output support** against the configured Azure API/SDK in a non-production compatibility test. If native JSON Schema response formatting is supported, use the answer-v2 schema for v3; otherwise retain `ChatResponseFormat.Json`. Do not switch production based on an unverified capability.
- [ ] **Step 7: Select v3 only after prompt replay in Task 4 passes.** Do not add any runtime fallback or answer-blocking behavior.

## Task 3: Version, render, and use aligned few-shots

**Files:**
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\FewShotPromptCatalog.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\FewShotPromptIntent.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\FewShotPromptSet.cs`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\FewShotPromptRenderer.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\PromptAssembler.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime.Evaluation\PromptExperiments\PromptExperimentRenderer.cs`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\few-shot\v2\manifest.json`
- Create: `OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\few-shot\v2\examples.json`
- Test: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\FewShotPromptCatalogTests.cs`
- Test: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptAssemblerTests.cs`
- Test: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Evaluation\FewShotPromptEvaluationTests.cs`

**Approved synthetic examples:**
- Example 1: five-bullet investigation overview containing all supplied Windchill, Configit, Codebeamer, and SAP facts, a PLM Brain impact assertion, application-participation assertions, and one source-passage assertion.
- Example 2: a follow-up where history says priority `5` but the current package says `3`; resolve the reference from history and emit the current package’s value/citation.
- Example 3: describe a source passage’s rule expression while returning no impact assertion when no PLM Brain impact claim supports one.
- Preserve the example IDs, fact values, evidence/source ID relationships, and answer-v2 field shapes approved in the conversation. Mark all sample content synthetic.

**Interfaces:**
- Few-shot set v2 is pinned to `engineering-impact/v3`; few-shot v1 remains available for baseline evaluation.
- Add `InvestigationSummary` to `FewShotPromptIntent`.
- Add optional `IReadOnlyList<FewShotPromptExample>` inputs to prompt assembly and fixed-token estimation. Rendering inserts a separate synthetic-example message after system instructions and before prior conversation/current request; examples never replace or reorder the current context.
- Select all examples matching the existing interpreted question/turn and stage: investigation summary uses Example 1; recognized follow-up explanation uses Example 2; a passage-only stage uses Example 3. The current catalog has one example per intent. Unmatched shapes receive no example because unrelated demonstrations can steer answer format or content; this affects prompt guidance only, not whether an answer is produced. The tradeoff is no few-shot benefit for unrepresented shapes.
- Keep the active service on v2 while building and evaluating the candidate prompt/example assembly. Production activation occurs only after Task 4 replay succeeds.

- [ ] **Step 1: Add few-shot catalog and selection tests** for the three approved examples, v2-to-prompt-v3 binding, and each deterministic intent mapping.
- [ ] **Step 2: Add prompt assembly tests** proving system remains first, examples are distinct from transcript, existing history order is preserved, current Context Package remains last, and estimated input tokens include all selected examples.
- [ ] **Step 3: Extract shared example rendering** into runtime `FewShotPromptRenderer`; have `PromptExperimentRenderer` use the shared renderer so production and offline tests render identical example blocks.
- [ ] **Step 4: Implement versioned v2 example assets** and keep v1 assets unchanged.
- [ ] **Step 5: Build candidate few-shot requests in the offline evaluation path** using the v3 prompt and v2 few-shot set; leave the active `ImpactAnswerService` prompt version and request path unchanged.
- [ ] **Step 6: Verify prompt assembly tests** show examples increase the fixed-token estimate and candidate stages still preserve all approved items; prompt examples may increase stage count but must not silently remove facts or citations.

## Task 4: Replay, evaluate, and verify end to end

**Files:**
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime.Evaluation\PromptExperiments\FewShotPromptEvaluationRunner.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs`
- Create/update: `OrchestrationPlatform\Lattice.AI.Runtime.Evaluation\evals\prompt-evaluation\few-shot\v2\*`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Evaluation\FewShotPromptEvaluationTests.cs`
- Modify: `OrchestrationPlatform\Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs`
- Modify: frontend tests listed in Task 1.

- [ ] **Step 1: Add replay cases** for the approved three examples, the existing easy/medium/hard questions, a four-application numeric answer, a multi-stage answer, and follow-ups whose prior text conflicts with current evidence.
- [ ] **Step 2: Assert structured output correctness**: expected fact IDs/values/evidence/source IDs are present in runtime results; summaries do not contain internal fact IDs; PLM Brain claims, source passages, and application participation remain in their respective arrays.
- [ ] **Step 3: Run offline prompt rendering/token evaluation** for v2 baseline versus v3 plus selected few-shots. Report prompt token deltas and stage counts; do not add runtime token caps or answer filters.
- [ ] **Step 4: Run configured GPT-4o-mini replay** on the same baseline and candidate questions where the deployment is available. Compare answer disposition, exact facts, citations, user-requested format, and latency. If candidate output regresses, keep v2 active and revise the prompt/example assets.
- [ ] **Step 5: After replay succeeds, activate prompt v3 and include all synthetic examples matching the existing request/turn interpretation**: `InvestigationQuestion` selects Example 1; recognized follow-up explanation selects Example 2; a stage containing only source passages selects Example 3. The current catalog has one example per intent. Unmatched shapes continue without examples because unrelated demonstrations can steer answer format or content; this does not change answer disposition.
- [ ] **Step 6: Add service tests** proving the active prompt uses its bound few-shot set, example messages stay separate from history/context, token estimates include selected examples, and every stage candidate remains delivered; confirm v2 remains loadable for rollback.
- [ ] **Step 7: Run the targeted terminal suites.**

Run:

```powershell
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~ImpactAnswerServiceTests|FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~PromptGovernanceTests|FullyQualifiedName~FewShotPromptCatalogTests|FullyQualifiedName~FewShotPromptEvaluationTests|FullyQualifiedName~AnswerValidatorTests"
Set-Location OrchestrationPlatform\frontend
npm test -- features/lattice-next/copilot/tests/engineering-impact-runtime-routing.test.ts features/lattice-next/workspace/tests/copilot-answer-content.test.tsx features/lattice-next/workspace/tests/investigation-copilot-panel.test.tsx features/lattice-next/workspace/tests/copilotkit-chat-surface.test.tsx
npm run lint -- features/lattice-next/copilot/engineering-impact-runtime-client.ts features/lattice-next/copilot/engineering-impact-runtime-routing.ts features/lattice-next/workspace/InvestigationCopilotPanel.tsx
```

Expected: targeted tests and lint pass; old answer rendering remains functional; accepted structured facts and citations are visible; no raw IDs appear in prose; prompt v2 remains available; no new answer-drop rule is introduced.

## Release and diagnosis boundary

- Activate prompt v3 only after the replay comparison succeeds; keep prompt v2 and few-shot v1 intact for rollback.
- Use the existing correlated runtime trace if the runtime response still contains fewer facts than the approved package. Compare retrieval, `context.compiled`, `prompt.assembled`, model assertions, validation, runtime response, and UI counts. Change only a loss boundary demonstrated by that trace; do not broaden retrieval or relax provenance speculatively.
- Do not add a final synthesis call in this change. If multi-stage summary quality remains poor after visible facts and prompt examples are live, measure that separately before proposing another model call.
