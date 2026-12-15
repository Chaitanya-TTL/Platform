# Windchill–Configit Pipeline Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use `subagent-driven-development` to implement this plan task-by-task and review each task before continuing. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build WC–Configit answer-time retrieval that returns every requested mapped Configit fact in the accepted investigation scope without requiring a URI or individual relationship proof.

**Architecture:** Follow the WC–CB field-wired pipeline: interpret requested fields, select the Windchill Part only from Windchill identifiers, scope all eligible Configit candidates from the same accepted snapshot, and retrieve only requested mapped fields plus candidate identity fields. Reuse the existing Configit adapter/projection, authorization and snapshot bindings, context compiler, answer pack, finalizer, and telemetry; do not route through universal relationship rules.

**Tech Stack:** TypeScript/Vitest, C#/.NET 10/xUnit, shared factual-field registry, existing Plm Brain factual-evidence API, and the answer-v2 Copilot pipeline.

**Spec:** `docs/superpowers/specs/2026-12-10-windchill-configit-pipeline-design.md`

## Global Constraints

- The pair has exactly 3 Windchill source field IDs × 44 Configit target field IDs = 132 approved field-wiring associations.
- Candidate scope is investigation-wide and `assumed`; it does not assert an individual Windchill-Part-to-Configit-entity relationship.
- Do not invoke universal relationship rules, URI checks, cross-system ID equality, reference joins, fuzzy matching, ranking, or candidate caps.
- Resolve exact selectors only against Windchill entity IDs, native IDs, and exact values/native IDs from the three mapped Windchill fields; retain every exact Windchill match.
- Retrieve requested Configit field IDs and only the candidate identity fields needed for those fields' canonical entity kinds; never expand all 44 fields by default.
- Preserve exact source values, separate candidates, conflicting values, provenance, source evidence, citations, and per-field coverage.
- Retain authorization, accepted-snapshot/revision, request/trace, source-authority, requested-field, and citation checks; one invalid/missing field must not discard other supported facts.
- The visible answer must state requested values; a structured facts payload alone is not a complete answer.
- Measure full submit-to-render latency against the existing 20-second objective; do not add a timeout as a substitute for reducing unnecessary work.
- Preserve unrelated dirty-worktree changes. Do not commit or stage existing changes; no commit is part of this plan.

## Review Focus

- **Windchill selector equals a Configit ID by coincidence:** keep the selector scoped to Windchill and include Configit candidates regardless of their IDs. Pin in Task 1 resolver tests and Task 3 service tests.
- **A part number appears in source metadata rather than entity identity:** select the Windchill entity from the exact mapped source fact. Pin in Task 3 service tests.
- **One requested Configit field belongs to several entity kinds or has an ambiguous alias:** preserve all supported registered fields/candidates and avoid inferring unrelated aliases. Pin in Task 2 planner tests.
- **A candidate has one missing or uncitable field while other candidates have valid facts:** report a field-level gap and retain valid facts. Pin in Task 4 context tests and Task 5 answer tests.
- **The model omits or changes an exact retrieved value:** restore the source-backed value in visible answer prose with the correct candidate and citation. Pin in Task 5 finalization tests.

---

### Task 1: Define the WC–Configit catalog and candidate-scope resolver

**Files:**
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-catalog.json`
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-catalog.ts`
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/configit-field-registry.v1.ts`
- Test: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts`

**Interfaces:**
- Consumes: `IntelligenceEntity[]`, Windchill selected entity IDs from the evidence service, the shared field registry, and the three source/44 target IDs in the approved design.
- Produces:
  - `resolveWindchillConfigitFactScope(entities: readonly IntelligenceEntity[], plan: WindchillConfigitFactScopePlan): WindchillConfigitFactScopeResolution`
  - `WindchillConfigitFactScopePlan` with `linkedEntityIds`, `exactIdentifiers`, and `fieldIds`.
  - `WindchillConfigitFactScopeResolution` with `targetEntityIds`, `candidateEntityIds`, `matches: []`, `resolutionState`, `catalogVersion`, and `resolverVersion`.
- The evidence service pre-resolves exact Windchill source-fact values into `linkedEntityIds`; `exactIdentifiers` in the resolver may match only Windchill entity/native IDs. The resolver never compares either input against Configit.
- Candidate Configit entity kinds are derived from `canonicalEntityKinds` of the mapped Configit field definitions in `factual-field-registry.v1.json`; add `canonicalEntityKinds` to the typed Configit field definition by projecting it from the shared registry.
- A selected authoritative Windchill Part plus eligible Configit candidates yields `assumed`; either side missing yields `unresolved`; a workload outside the pair yields `not-applicable`. Do not encode URI/edge evidence or target-side matching in this resolver.

- [ ] **Step 1: Write catalog and resolver tests first.** Assert exactly the three source IDs (`windchill.part.identity`, `windchill.part.native-id`, `windchill.part.number`), 44 unique Configit target IDs, all 132 source-target combinations, and that every target exists in the shared Configit registry. Assert that an authoritative selected Windchill Part returns all eligible Configit fact candidates even when candidate IDs/values do not match Windchill values and no URI exists; `matches` stays empty. Assert non-authoritative/provisional candidates are excluded without removing other eligible candidates, and missing selected Part/Configit candidates produce `unresolved`.
- [ ] **Step 2: Run the focused frontend test and verify RED.**

  Run: `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts`

  Expected: the new tests fail because the catalog, typed canonical-kind field, and resolver are not implemented.
- [ ] **Step 3: Implement the catalog, typed field metadata, and resolver.** Use a versioned `windchill-configit-v1` JSON catalog with `relationshipBasis: "approved-field-wiring"`. Derive candidate canonical kinds from the shared field registry, preserve all candidate IDs, and do not compare a Windchill selector to Configit IDs or values.
- [ ] **Step 4: Re-run the focused frontend test and verify GREEN.**

  Run: `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts`

  Expected: catalog shape, all 132 associations, scope semantics, and negative candidate cases pass.

### Task 2: Plan explicit and attribute-led WC–Configit questions

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/QuestionUnderstanding/FactFieldNeedResolver.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/QuestionUnderstanding/QuestionPlanningTests.cs`

**Interfaces:**
- Consumes: The shared `FactualFieldRegistry`, requested applications, and natural-language question.
- Produces: Existing `ResolveFieldIds` and `ResolveApplications` results extended for WC–Configit, with `windchill.part.identity`, requested Configit fields, and identity fields for only the canonical entity kinds represented by those requested fields.
- Add `IsWindchillConfigitRelationshipQuestion(string question)` as the pair-specific predicate. It should recognize explicit Windchill/Configit questions and attribute-led requests that combine a Windchill Part selector/subject with a registered Configit field or entity label. Do not trigger on an unrelated two-application question.
- Derive candidate identity fields from Configit registry fields with `FactRole == "entity-identity"` whose canonical entity kinds overlap the requested Configit fields; for example, requesting `configit.rule.expression` adds Configit rule identity fields, not every Configit identity field.

- [ ] **Step 1: Add planner tests first.** Cover explicit app names; attribute-led wording without app names (for example, “For Part 0000003874, what is the Configit rule expression?” and “What is this part’s rule expression?”); each of the 44 target field IDs through registered aliases; addition of Windchill Part identity and only relevant Configit entity identity fields; unrelated Windchill-only questions; ambiguous generic aliases; and unrelated cross-application questions.
- [ ] **Step 2: Run the focused .NET planner tests and verify RED.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests"`

  Expected: the new WC–Configit cases fail while existing planner behavior remains unchanged.
- [ ] **Step 3: Add the WC–Configit predicate and field expansion.** Recognize target aliases only in Windchill Part context (unless both applications are explicit), add the pair source identity, and derive candidate identity fields using registry entity kinds and fact roles. Do not add all 44 target fields as defaults.
- [ ] **Step 4: Re-run the focused .NET planner tests and verify GREEN.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests"`

  Expected: explicit and implicit pair questions select the right applications and fields; unrelated questions do not activate Configit retrieval.

### Task 3: Integrate candidate selection and query-scoped fact retrieval

**Files:**
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.ts`
- Create: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts`
- Modify: `OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts` only if a Configit projection regression is missing
- Inspect/modify response mapping as needed: `OrchestrationPlatform/frontend/app/api/internal/v1/investigations/[investigationId]/fact-evidence/route.ts`

**Interfaces:**
- Consumes: Task 1's resolver/catalog and Task 2's `FactEvidencePlanV1` with selected Windchill identifiers, source applications, and requested field IDs.
- Produces: A `windchillConfigitRelationshipResolution` response property carrying state, candidate/target IDs, catalog version, and resolver version; keep any relationship-mapping collection empty because field wiring is not per-entity evidence.
- The service identifies selected Windchill Part IDs from planned linked IDs or exact Windchill entity/native/fact identifiers and values for the three mapped fields. It then expands only requested mapped Configit facts for resolver candidate IDs, bypassing the generic exact-identifier filter for Configit in this selected pair branch.

- [ ] **Step 1: Add evidence-service tests first.** Build an accepted snapshot with one selected Windchill Part and multiple Configit entity kinds. Assert that an exact Windchill part number selects the Part; all authoritative candidate entities’ requested Configit facts are returned despite absent URIs and unequal/equal-looking cross-system IDs; conflicting values remain distinct; unrequested Configit fields and unrelated entities are not returned; and missing one candidate field does not remove other facts.
- [ ] **Step 2: Run the focused frontend test and verify RED.**

  Run: `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts`

  Expected: tests fail because the service does not yet expose the WC–Configit resolution or expand scoped candidate facts.
- [ ] **Step 3: Add the WC–Configit branch to `createFactualEvidenceService`.** Match the selected Windchill Part using only Windchill facts and identifiers; call the field-wired resolver; expand only planned Configit target fields for its candidate IDs; attach existing snapshot, authorization, request, trace, evidence, and citation data. Do not invoke `plm-brain/universal` or require a mapping row/URI.
- [ ] **Step 4: Re-run the focused evidence-service test and verify GREEN.**

  Run: `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts`

  Expected: all mapped-candidate behaviors pass and narrow/unrelated retrieval remains unchanged.

### Task 4: Bind Configit candidates into runtime context and answer packs

**Files:**
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Relationships/WindchillConfigitRelationshipCatalog.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/Relationships/WindchillConfigitRelationshipCatalogProvider.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Lattice.AI.Runtime.csproj`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/WindchillConfigitRelationshipContext.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Evidence/EngineeringFactEvidence.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompilationInput.cs`
- Modify: `OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainFactEvidenceRetrievers.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/WindchillConfigitRelationshipContextBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Relationships/WindchillConfigitRelationshipCatalogTests.cs`
- Create: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/WindchillConfigitRelationshipContextBuilderTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ContextCompilerTests.cs`

**Interfaces:**
- Consumes: Task 3's response resolution and existing engineering facts, bound to the current investigation, snapshot, authorization decision, request, and trace.
- Produces: `WindchillConfigitRelationshipResolutionEvidence`, `WindchillConfigitRelationshipContextBlock`, and `WindchillConfigitRelationshipContextBuilder.Build(QuestionWorkloadPlan? workload, ContextPackage context)`.
- The context block contains the field-wiring resolution, requested Configit fields, selected Configit facts, and complete/partial field coverage. It contains no URI-based mapping evidence.

- [ ] **Step 1: Add catalog, response-binding, and context-builder tests first.** Assert the .NET catalog reads the same versioned 3×44 catalog; a valid `assumed` resolution exposes every requested, source-authoritative candidate fact with same-snapshot citations; missing fields yield partial coverage while other valid facts remain; `unresolved` never erases separately selected Windchill facts; invalid request/snapshot/authorization bindings are rejected; and no URI/equal-ID/link evidence is required.
- [ ] **Step 2: Run the focused .NET tests and verify RED.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~WindchillConfigitRelationshipCatalogTests|FullyQualifiedName~WindchillConfigitRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests"`

  Expected: new WC–Configit catalog/context cases fail because their contract and builder do not exist.
- [ ] **Step 3: Add the shared .NET catalog contract/provider and response/context contracts.** Embed the same JSON catalog in the runtime project and validate its version, rule identity, three source fields, 44 unique Configit target fields, and 132 associations. Add pair-specific fields to the evidence/context contracts and Plm Brain response mapping.
- [ ] **Step 4: Implement `WindchillConfigitRelationshipContextBuilder`.** Require the existing security and request-binding invariants; include only requested Configit facts whose entity IDs are in the candidate set and whose authority/citations satisfy the factual-evidence contract. Record missing requested fields as partial coverage; never require a URI or universal relationship edge.
- [ ] **Step 5: Wire the context into `ContextCompiler` and run the focused .NET tests.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~WindchillConfigitRelationshipCatalogTests|FullyQualifiedName~WindchillConfigitRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests"`

  Expected: catalog, context binding, candidate inclusion, and partial-coverage tests pass without breaking existing WC–CB/WC–SAP cases.

### Task 5: Preserve exact Configit values in visible answers

**Files:**
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ApplicationAnswerPackBuilder.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs`
- Modify: `OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs` only if pair-specific prompt selection needs a new context block
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/ContextCompilation/ApplicationAnswerPackBuilderTests.cs`
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Application/ImpactAnswerServiceTests.cs`

**Interfaces:**
- Consumes: Task 4's `WindchillConfigitRelationshipContextBlock` and bound Configit facts/sources.
- Produces: A cross-application answer pack that retains every requested candidate fact, plus deterministic finalization that includes exact requested Configit values, readable candidate identities, and citations in answer-v2 prose.

- [ ] **Step 1: Add answer-pack and finalization tests first.** Assert multiple Configit candidates, conflicting values, all requested facts, and evidence references survive pack construction/serialization; answer summary explicitly states the requested figures/values and candidate labels; missing requested fields are described as gaps without suppressing present values; and the prose never claims a proven individual Part-to-Configit assignment.
- [ ] **Step 2: Run the focused .NET tests and verify RED.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"`

  Expected: tests fail where Configit values are omitted, merged, or described as a verified relationship.
- [ ] **Step 3: Add Configit pair context to answer-pack selection and synthesis.** Retain all requested distinct source facts, candidate IDs, citations, and source evidence; describe the candidate scope as mapped/assumed, not as a verified assignment.
- [ ] **Step 4: Add deterministic value carry-forward to finalization.** Restore exact source values and candidate identities from the approved context into the visible summary when the model omits or alters them. Keep missing-value coverage separate from present values and keep the answer-v2 shape unchanged.
- [ ] **Step 5: Re-run focused answer tests and verify GREEN.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"`

  Expected: exact value, conflict, candidate, caveat, source, citation, and answer-v2 regressions pass.

### Task 6: Add focused diagnostics, document the pipeline, and verify end-to-end

**Files:**
- Modify only if existing summaries lack the required WC–Configit fields: `OrchestrationPlatform/Orchestration.API/AI/Telemetry/CopilotExecutionTraceLogger.cs` and the relevant `Lattice.AI.Runtime/Telemetry/` trace contracts
- Test: `OrchestrationPlatform/Lattice.AI.Runtime.Tests/Telemetry/CopilotExecutionTraceTests.cs`
- Create: `OrchestrationPlatform/docs/windchill-configit-pipeline-architecture.md`
- Test: existing focused frontend, runtime, and API fact-evidence suites

**Interfaces:**
- Consumes: Completed WC–Configit planner, resolver, retrieval, context, and answer path.
- Produces: Summary-only per-stage diagnostics and an architecture/wiring reference describing mappings, scope semantics, Copilot wiring, tests, and operational limits.

- [ ] **Step 1: Add a WC–Configit trace test first if an existing summary is missing a required field.** In `CopilotExecutionTraceTests.cs`, assert pair selected/state, planned field IDs, candidate counts by kind, facts by field, omission counts, context inclusion counts, citation counts, stage durations, and final outcome are available without recording source values or prompt text.
- [ ] **Step 2: Run the focused telemetry test and verify RED if changes are needed.**

  Run: `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~CopilotExecutionTraceTests"`

  Expected: if the existing trace lacks WC–Configit summaries, the new assertion fails; if all required summaries already exist, do not add redundant telemetry.
- [ ] **Step 3: Add only missing summary telemetry.** Reuse current correlated request/trace events and redaction behavior; do not add payload logging by default.
- [ ] **Step 4: Run focused acceptance suites once after integration.**

  Run:
  - `npm --prefix OrchestrationPlatform/frontend test -- features/lattice-next/copilot/factual-retrieval/windchill-configit-relationship-resolver.test.ts features/lattice-next/copilot/factual-retrieval/factual-evidence-service.test.ts features/lattice-next/copilot/factual-retrieval/structured-fact-projection.test.ts`
  - `dotnet test OrchestrationPlatform/Lattice.AI.Runtime.Tests/Lattice.AI.Runtime.Tests.csproj --no-restore --filter "FullyQualifiedName~QuestionPlanningTests|FullyQualifiedName~WindchillConfigitRelationshipCatalogTests|FullyQualifiedName~WindchillConfigitRelationshipContextBuilderTests|FullyQualifiedName~ContextCompilerTests|FullyQualifiedName~ApplicationAnswerPackBuilderTests|FullyQualifiedName~ImpactAnswerServiceTests"`
  - `dotnet test OrchestrationPlatform/Orchestration.API.Tests/Orchestration.API.Tests.csproj --no-restore --filter "FullyQualifiedName~FactEvidence"`

  Expected: all targeted tests pass; no unrelated broad suite is repeated without a failure requiring escalation.
- [ ] **Step 5: Replay a small representative set through Copilot.** Include explicit and attribute-led questions, different Configit entity/field families, multiple/conflicting candidate values, a missing field, and an unrelated narrow Windchill question. Record request IDs, stage timings, plan/retrieval/context/final value counts, citations, answer quality, and submit-to-render latency. Confirm the full request meets the 20-second objective without adding a timeout.
- [ ] **Step 6: Write `windchill-configit-pipeline-architecture.md`.** Document actual shipped file paths and interfaces, the confirmed 132 associations, field-wired vs verified relationship semantics, Copilot request/data flow, diagnostics, test commands, live replay findings, and known limitations. Do not claim a live result that was not measured.
- [ ] **Step 7: Check the worktree and report changes without committing.** Confirm only intended WC–Configit files were added/modified, preserve pre-existing user changes, and do not stage or commit the dirty worktree.
