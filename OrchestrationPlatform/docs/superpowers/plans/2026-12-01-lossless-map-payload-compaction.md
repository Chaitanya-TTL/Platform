# Lossless Map Payload Compaction Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Reduce broad-answer latency by encoding every approved map candidate in a compact, reversible representation and testing only deployment-supported map concurrency.

**Architecture:** Add a typed compact map-pack encoder that preserves all candidate meaning and maps compact references back to the original ledger IDs. Activate a separately versioned map prompt to consume that encoding, decode references before existing parsing/reduction, and compare concurrency 2 versus 4 without changing provider behavior or the configured default.

**Tech Stack:** C# / .NET 10, existing `System.Text.Json` contracts, model tokenizer, Azure OpenAI gateway, xUnit, local replay UI.

**Spec:** `docs/superpowers/specs/2026-12-01-lossless-map-payload-compaction-design.md`

## Global Constraints

- Do not filter, rank, cap, truncate, or omit approved candidates or source-passage text.
- Do not merge records with conflicting values or provenance.
- Do not add a runtime completeness check, answer rejection gate, partial-answer fallback, or any other behavior that can drop an answer.
- Do not change authorization, retrieval eligibility, evidence approval, narrow routing, or citation-resolution policy.
- Do not change the provider timeout, retry policy, model, deployment, or user-owned v2 prompt files.
- A compact-reference decoder is representation translation only; it must not reject an answer or substitute evidence.
- The full approved `ContextPackage` remains authoritative for final citation resolution.
- The configured concurrency default remains unchanged unless measured replay evidence meets the spec's promotion conditions.

## Review Focus

- Null, empty, zero, false, and differently typed JSON values must remain distinct; Task 1 tests round-trip each value exactly.
- Same-valued records with different provenance or lifecycle metadata must not share a compact content row; Task 1 tests provenance and metadata differences.
- Exact duplicate content with different original candidate/evidence/citation IDs may share one content row only if every non-identity field is equal; Task 1 verifies every ID alias round-trips.
- Passage text, order, segments, and references must remain complete; Task 1 tests a multi-segment passage with distinct citations.
- Unknown compact references must not create a new answer-rejection path or rewrite prose; Task 2 tests unchanged existing parsing behavior.

---

### Task 1: Encode map packs losslessly

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/CompactApplicationAnswerPackSerializer.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/CompactApplicationAnswerPackSerializerTests.cs`

**Interfaces:**
- Consumes: `ApplicationAnswerPack` from `ApplicationAnswerPackBuilder`.
- Produces:
  - `CompactApplicationAnswerPackSerializer.Encode(ApplicationAnswerPack pack) -> CompactApplicationAnswerPack`
  - `CompactApplicationAnswerPackSerializer.RestoreReferences(AnswerCandidate candidate, CompactApplicationAnswerPack pack) -> AnswerCandidate`
  - `CompactApplicationAnswerPack` holds `ApplicationKey`, compact `JsonElement Payload`, `IReadOnlyList<string> CandidateIds`, and an in-memory alias-to-original-ID map. The alias map is not serialized into the model payload.
  - The compact payload uses format identifier `compact-map-v1`. Compact aliases are request-local, deterministic, and typed so candidate, claim, fact, passage, evidence, citation, and source references cannot collide.

- [ ] **Step 1: Write failing round-trip tests**

Add tests named:

- `Encode_PreservesTypedValuesAndAllCandidateFields`
- `Encode_AliasesEveryCandidateEvidenceCitationAndSourceReference`
- `Encode_SharesOnlyRowsWithEqualNonIdentityContentAndProvenance`
- `Encode_KeepsDifferentProvenanceAndConflictingValuesSeparate`
- `Encode_PreservesNullEmptyZeroFalseAndArrayOrder`
- `Encode_PreservesCompletePassageTextAndSegmentReferences`
- `RestoreReferences_RehydratesStructuredIdsWithoutChangingValuesOrText`

Use synthetic facts, claims, participation records, passages, and source references. Assert exact `JsonElement` kind/value preservation, complete text equality, original ID set equality after restoration, and that no candidate or conflicting record disappears.

- [ ] **Step 2: Run the tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~CompactApplicationAnswerPackSerializerTests`

Expected: FAIL because the compact pack serializer and type do not exist.

- [ ] **Step 3: Implement the compact pack serializer**

In `CompactApplicationAnswerPackSerializer.cs`, encode the existing pack into a sparse, schema-described payload with short field keys and pack-level catalogs for repeated metadata. Omit only null-valued optional fields. Share a content row only when all non-identity serialized fields—including provenance—match exactly; keep array order and JSON types. Keep all original candidate/evidence/citation/source IDs in the local alias map and retain all aliases on the compact row.

- [ ] **Step 4: Implement structured reference restoration**

Restore aliases only in the identifier fields of `AnswerCandidate`, `AnswerImpact`, `AnswerFactAssertion`, `AnswerApplicationContextAssertion`, and `AnswerSourceEvidenceAssertion`. Preserve summary, explanations, warnings, exact values, display metadata, unknown strings, and all non-ID text unchanged.

- [ ] **Step 5: Run the serializer tests**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter FullyQualifiedName~CompactApplicationAnswerPackSerializerTests`

Expected: PASS; every candidate, exact value, provenance difference, passage segment, and original ID survives encoding and restoration.

- [ ] **Step 6: Commit Task 1**

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\ContextCompilation\CompactApplicationAnswerPackSerializer.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\ContextCompilation\CompactApplicationAnswerPackSerializerTests.cs
git commit -m "feat: encode compact map packs losslessly"
```

### Task 2: Activate compact map prompt v2

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v2/manifest.json`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v2/system-policy.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v2/domain-guidance.md`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/engineering-impact/map/v2/impact-task.md`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/SourceControlledPromptCatalog.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/IPromptAssembler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptGovernanceTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Prompts/PromptAssemblerTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: Task 1's `CompactApplicationAnswerPack` and `CompactApplicationAnswerPackSerializer`.
- Produces:
  - Catalog bundle `engineering-impact-map/v2`, output schema `answer-v2`; keep map v1, reduce v1, and `engineering-impact/v2` unchanged.
  - An `IPromptAssembler.AssembleMap` overload accepting `CompactApplicationAnswerPack`.
  - Broad orchestration that partitions by the compact request's `EstimatedInputTokens`, sends every compact work item, parses map output with the existing parser, restores recognized aliases in structured identifier fields, then passes restored results to the existing reducer and citation resolver.

- [ ] **Step 1: Write failing prompt and orchestration tests**

Add tests asserting:

- `PromptGovernanceTests` loads map v2 as `answer-v2` and continues to load map v1, reduce v1, and the user's `engineering-impact/v2` unchanged.
- `PromptAssemblerTests.AssembleMap_CompactPayloadUsesSchemaAliasesWithoutOriginalIdCatalog` includes the compact schema and every compact candidate/reference while keeping the original-ID lookup out of model-visible JSON.
- `ImpactAnswerServiceTests.AnswerAsync_BroadRequestUsesCompactMapInputsAndRestoresOriginalIds` verifies every approved candidate is represented and map output IDs are restored before reduce.
- `ImpactAnswerServiceTests.AnswerAsync_UnknownCompactReferenceDoesNotAddAnswerRejection` verifies unknown strings preserve existing parser/result behavior.
- `ImpactAnswerServiceTests.AnswerAsync_ReduceReceivesRestoredOriginalIdsAndOriginalLedgerCitations` verifies reducer input and final resolution use original identifiers.
- Existing narrow call count, routing, and prompt version assertions remain unchanged.

- [ ] **Step 2: Run the selected tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~AssembleMap_Compact|FullyQualifiedName~BroadRequestUsesCompact|FullyQualifiedName~UnknownCompactReference|FullyQualifiedName~RestoredOriginalIds"`

Expected: FAIL because the compact map bundle and orchestration path are not registered.

- [ ] **Step 3: Add separately versioned map v2 prompt resources**

Embed the four map v2 resources in `Lattice.AI.Runtime.csproj`; register only the exact `engineering-impact-map/v2` catalog pair. Describe the compact schema and alias contract in the new map prompt. Keep all v1 and user-edited prompt resources unchanged.

- [ ] **Step 4: Add compact map request assembly**

Add the compact-pack overload to `IPromptAssembler` and `PromptAssembler`. Include the question and compact payload once, use the map v2 bundle, and estimate input tokens with the configured tokenizer. Do not serialize the in-memory alias map.

- [ ] **Step 5: Use compact estimates for complete deterministic partitioning**

In `ImpactAnswerService`, encode each application pack before partition estimation. Partition with compact assembled-token estimates, preserve stable ordering, and send every generated work item under the existing configured concurrency limit. Keep the existing map v1 overload available for governance and comparison tests.

- [ ] **Step 6: Restore structured IDs after parsing**

Carry the compact pack's alias map with each prepared map work item. Parse the successful map response with the existing `IAnswerCandidateParser`, then restore recognized aliases in the resulting candidate's structured identifier fields before storing it or passing it to reduce. Do not add a completeness gate, reject output for unknown aliases, or alter the full approved ledger.

- [ ] **Step 7: Run focused prompt and orchestration tests**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~PromptGovernanceTests|FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~ImpactAnswerServiceTests"`

Expected: PASS; every map input remains candidate-complete, reduce receives original IDs, final citations use the original ledger, and narrow behavior remains unchanged.

- [ ] **Step 8: Commit Task 2**

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\Lattice.AI.Runtime.csproj OrchestrationPlatform\Lattice.AI.Runtime\Prompts\SourceControlledPromptCatalog.cs OrchestrationPlatform\Lattice.AI.Runtime\Prompts\IPromptAssembler.cs OrchestrationPlatform\Lattice.AI.Runtime\Prompts\PromptAssembler.cs OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs OrchestrationPlatform\Lattice.AI.Runtime\Prompts\engineering-impact\map\v2 OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptGovernanceTests.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\Prompts\PromptAssemblerTests.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs
git commit -m "feat: use compact map prompt v2"
```

### Task 3: Measure compact execution and supported concurrency

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`
- Modify: `OrchestrationPlatform/docs/superpowers/specs/2026-12-01-broad-copilot-answer-latency-design.md`
- Modify: `OrchestrationPlatform/docs/superpowers/specs/2026-12-01-lossless-map-payload-compaction-design.md`

**Interfaces:**
- Consumes: Task 2's complete compact map flow and existing `ICopilotExecutionTrace`.
- Produces: payload-free telemetry for pre/post-compaction token totals, work-item counts, compact row/reference counts, configured and observed concurrency, provider-reported usage/duration, provider HTTP status when exposed, map/reduce durations, final citation resolution, and outcome.

- [ ] **Step 1: Write failing telemetry assertions**

Add or extend tests asserting:

- `AnswerAsync_EmitsCompactMapTokenAndCandidateCounts` records pre/post estimated token totals and compact row/reference counts without values or raw IDs.
- `AnswerAsync_EmitsConfiguredConcurrencyAndProviderStatus` records the configured concurrency and an exposed provider HTTP status such as 429 without changing failure behavior.
- `AnswerAsync_EmitsNoRawEvidenceInCompactMapTraceSummary` excludes prompt text, source values, and raw identifiers from summary traces.

- [ ] **Step 2: Run telemetry tests and verify they fail**

Run: `dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --filter "FullyQualifiedName~CompactMapTokenAndCandidateCounts|FullyQualifiedName~ConfiguredConcurrencyAndProviderStatus|FullyQualifiedName~NoRawEvidenceInCompactMapTraceSummary"`

Expected: FAIL because compact-size and provider-status summaries are not emitted.

- [ ] **Step 3: Add payload-free compact execution telemetry**

Record aggregate pre-compaction estimates from the existing map v1 assembly and compact estimates from map v2 work items. Include counts, provider token usage and durations where returned, `HttpRequestException.StatusCode` where exposed, phase durations, and citations requested/resolved. Do not log request content, raw evidence, source IDs, secrets, or authorization details. Do not alter timeout, SDK retries, model, deployment, or concurrency defaults.

- [ ] **Step 4: Run focused tests and runtime build**

Run:

```powershell
dotnet build OrchestrationPlatform\Lattice.AI.Runtime\Lattice.AI.Runtime.csproj --no-restore
dotnet test OrchestrationPlatform\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~CompactApplicationAnswerPackSerializerTests|FullyQualifiedName~PromptGovernanceTests|FullyQualifiedName~PromptAssemblerTests|FullyQualifiedName~ImpactAnswerServiceTests" --logger "console;verbosity=minimal"
```

Expected: Build succeeds and all selected tests pass.

- [ ] **Step 5: Run matched live replays at concurrency 2 and 4**

Build and restart the Development API so it loads the new runtime. Use fresh conversations against Steering revision 1 and run all four fixed questions at `AiRuntime__MaxConcurrentAnswerStages=2`, then at `4`:

1. “What is the unrestricted SAP stock for this material?”
2. “What is the Configit product-model code?”
3. “Summarize everything captured in this Steering investigation.”
4. “How is Steering represented across SAP, Configit, Windchill, and Codebeamer?”

Keep the timeout, model, deployment, retrieval settings, and prompts other than the versioned map v2 unchanged. Measure from UI submission through rendered completion. Record every case, per-call durations and usage, estimated input before/after compaction, work-item count, observed concurrency, provider status/throttling, application/value coverage, and citation resolution. Treat failures, cancellations, timeouts, 429s, or unresolved citations as misses.

- [ ] **Step 6: Evaluate promotion without adding a runtime gate**

Retain concurrency 4 only if both broad cases complete in under 20 seconds and the four-case run has no provider throttling, provider timeouts, or structural evidence-coverage loss. Otherwise keep the configured default unchanged and record the precise remaining latency bottleneck. Report output-quality or coverage misses as evaluation results; do not reject or suppress the runtime answer.

- [ ] **Step 7: Update latency results and commit Task 3**

Append the matched measurements and limitations to the parent latency design. Mark the compaction design implementation status and record whether the target was met; do not claim success if any fixed case misses acceptance.

```powershell
git add OrchestrationPlatform\Lattice.AI.Runtime\Application\ImpactAnswerService.cs OrchestrationPlatform\Lattice.AI.Runtime.Tests\Application\ImpactAnswerServiceTests.cs OrchestrationPlatform\docs\superpowers\specs\2026-12-01-broad-copilot-answer-latency-design.md OrchestrationPlatform\docs\superpowers\specs\2026-12-01-lossless-map-payload-compaction-design.md
git commit -m "test: measure compact broad answer latency"
```
