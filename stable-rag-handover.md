# Stable RAG Handover

> **Scope and evidence note:** This document describes the implementation currently present in this checkout, not a deployment certification or a promise that every subsystem is production-ready. “Active” means a code path is wired into the current request flow. “Experimental/unwired” means code, contracts, fixtures, or tests exist but the live answer flow does not call them. Where configuration documentation differs from code, the implementation is treated as authoritative and the discrepancy is called out.

## Executive Summary

### Purpose and business use

Lattice Copilot answers questions about engineering investigations by using the accepted investigation snapshot as its evidence boundary. The primary runtime explains graph relationships and impact paths, reports exact source-backed facts, describes which applications participated, and summarizes projected source evidence. It is intended to help engineering users understand traceability and impact across PLM and adjacent enterprise systems without treating similarly named records as linked unless the investigation graph supplies that relationship.

The current data model names Teamcenter, Windchill, SAP, Configit, and Codebeamer as source applications. Runtime coverage is not uniform: structured fact adapters are specifically implemented for Codebeamer, Configit, and Windchill, plus metadata-backed projections; graph relationships and source passages depend on what the accepted investigation snapshot contains. Application participation can describe source presence, but does not establish a cross-application relationship.

### Supported question shapes

The active prompt and runtime support:

- Investigation-wide summaries and questions about graph relationships or impact paths.
- Exact facts and source-authored evidence present in the investigation.
- Application participation and comparisons across represented applications.
- Follow-up questions using conversation history and continuation state.
- Subject-scoped impact questions with relationship, source-system, hop, and temporal scope.

The actual answer is constrained by the contents and completeness of the accepted snapshot and by what the source projections expose. A request to summarize “everything” cannot retrieve records that were not captured in that snapshot.

### Maturity

The .NET runtime has production-oriented boundaries: authenticated API ingress, a server-side authorization context, protected PLM Brain calls, typed contracts, structured tracing, a strict production answer parser, and model/context token budgeting. That is not equivalent to production certification. The repository does not establish live answer-quality scores, service SLOs, multi-instance persistence guarantees, or that each source integration is deployed and populated in a target environment.

| Area | Current assessment |
| --- | --- |
| .NET engineering-impact path | Implemented and wired; production-shaped, but deployment and live quality readiness depend on external authorization, model, and PLM Brain configuration. |
| Investigation and Copilot persistence | File-backed for the local frontend kernel; suitable for local development, not evidence of shared production storage. |
| Evidence and graph retrieval | Implemented against accepted investigation snapshots; limited to projections and relationships present there. |
| Generic document RAG | Experimental infrastructure only; the runtime factory currently returns `undefined`, so it is not a live retrieval source. |
| Cross-application universal relationship engine | Rule definitions and resolver exist, but the enrichment function is not part of the active graph path. |
| Prompt v3 and few-shot assets | Present in source; the live `ImpactAnswerService` selects prompt v2 and does not pass few-shot examples. |
| Answer-quality evaluation | Offline fixture/evaluation code exists. `SemanticSupportStatus` is currently `not-evaluated`; passing deterministic fixtures does not establish live semantic quality. |

## High-Level Architecture

### Major components and boundaries

1. **Frontend and investigation kernel (Next.js/TypeScript).** The Copilot turn handler loads the investigation snapshot, manages a conversation thread, selects either the unified .NET runtime or a legacy frontend path, and maps the runtime result into the UI answer contract.
2. **Orchestration API (.NET).** `EngineeringImpactController` is the HTTP ingress for the unified answer path. It authenticates the caller, obtains a server-side authorization context, constructs request/trace context, and calls the application service.
3. **Lattice AI Runtime (.NET).** `ImpactAnswerService` interprets the turn, resolves an optional subject, plans scope, retrieves evidence from PLM Brain, compiles a context package, builds one or more model requests, calls the configured model gateway, parses the answer candidate, aggregates staged outputs, and maps source references.
4. **PLM Brain internal routes (Next.js).** Protected routes read the accepted snapshot and return graph evidence, projected source records, structured facts, and application participation. They do not query a general-purpose document index in the active runtime path.
5. **Azure OpenAI gateway.** The current runtime provider is Azure OpenAI. Provider configuration, token limits, timeout, and credentials are handled by the API composition and Azure gateway.

```text
Browser Copilot
  -> executeCopilotTurn
     -> load accepted snapshot + thread
     -> runtime route (usual unified path)
        -> POST /api/engineering/impact-answer
           -> API authentication + authorization context
           -> ImpactAnswerService
              -> question/turn interpretation and scope
              -> PLM Brain internal routes
                 -> graph evidence
                 -> source evidence projection
                 -> fact projection
                 -> application participation
              -> ContextCompiler
              -> sequential context stages -> Azure OpenAI
              -> strict production JSON parsing + stage aggregation
           -> frontend runtime response/citation mapping -> persist thread -> UI
     -> legacy frontend path (when routing selects legacy)
        -> ensure graph -> buildInvestigationContext
        -> frontend prompt/provider -> normalize and resolve citations
```

### Request and data flow

The runtime request carries the investigation ID, question, conversation ID, turn ID, optional parent turn, previous conversation state, and completed conversation history. The frontend passes the snapshot revision to the runtime client for correlation; the API does not independently reload the snapshot. PLM Brain calls are bound to the investigation, request and trace IDs, ontology/source version, and authorization decision.

The runtime sends the question and relevant conversation context through intent/turn interpretation. If a subject is explicit or carried by valid continuation state, the entity resolver asks PLM Brain for an exact entity resolution. The scope planner produces impact, source-evidence, fact-evidence, and application-context plans. Retrieval results are compiled into a `ContextPackage`; evidence passages/facts are not fetched from live external source applications by this answer request.

The context package is partitioned into token-sized stages. Stages are sent sequentially to the model. The runtime aggregates the returned candidate summaries and assertions, builds the final source-reference list from matching context evidence, and returns a typed result. The frontend maps the returned structured assertions and source references to rendered answer text and citations.

### Important boundaries

- **Authentication and authorization are not answer-quality gates.** They establish who may access the investigation and which evidence operations are permitted.
- **Context compilation is pre-generation evidence processing.** It checks snapshot, scope, provenance, source identity, citation lineage, authorization, and request bindings before evidence is placed in the model context. It may omit an unusable evidence candidate; this is distinct from a post-generation answer validator.
- **The generation boundary has no semantic-support validator after the answer-validator removal.** The production parser still has to decode the required JSON contract; malformed output can fail the request.
- **Source systems are outside the answer-generation transaction.** The active request consumes captured snapshot projections through PLM Brain rather than issuing new Windchill/SAP/Configit/Codebeamer queries from `ImpactAnswerService`.

## Repository Structure

The solution is under [`OrchestrationPlatform/`](OrchestrationPlatform/). The repository root also contains source extractors/connectors and shared project tooling.

| Area | Responsibility |
| --- | --- |
| [`OrchestrationPlatform/Orchestration.API/`](OrchestrationPlatform/Orchestration.API/) | ASP.NET Core host, API controllers, AI composition, authentication, PLM Brain client adapters, diagnostics, and other orchestration endpoints. |
| [`OrchestrationPlatform/Lattice.AI.Runtime/`](OrchestrationPlatform/Lattice.AI.Runtime/) | Application orchestration, question understanding, entity resolution, scope planning, evidence retrieval interfaces, context compilation, prompts, generation, and telemetry. |
| [`OrchestrationPlatform/Lattice.AI.Runtime.Contracts/`](OrchestrationPlatform/Lattice.AI.Runtime.Contracts/) | Shared request, authorization, evidence, context, conversation, generation, and answer types used across runtime boundaries. |
| [`OrchestrationPlatform/Lattice.AI.Runtime.Azure/`](OrchestrationPlatform/Lattice.AI.Runtime.Azure/) | Azure OpenAI model gateway, runtime options, credential/provider handling. |
| [`OrchestrationPlatform/Lattice.AI.Runtime.Tests/`](OrchestrationPlatform/Lattice.AI.Runtime.Tests/) | Focused .NET unit and integration-style tests using test doubles. |
| [`OrchestrationPlatform/Lattice.AI.Runtime.Evaluation/`](OrchestrationPlatform/Lattice.AI.Runtime.Evaluation/) and [`OrchestrationPlatform/evals/`](OrchestrationPlatform/evals/) | Offline evaluation runners, datasets, and prompt-experiment assets. These do not imply live-model quality certification. |
| [`OrchestrationPlatform/frontend/features/lattice-next/kernel/`](OrchestrationPlatform/frontend/features/lattice-next/kernel/) | Investigation contracts, application services, ports, file-backed repository/event store, and Copilot thread persistence. |
| [`OrchestrationPlatform/frontend/features/lattice-next/copilot/`](OrchestrationPlatform/frontend/features/lattice-next/copilot/) | Copilot routing, runtime client, turn orchestration, prompt fallback, answer/citation mapping, factual retrieval, and generic retrieval abstractions. |
| [`OrchestrationPlatform/frontend/features/lattice-next/plm-brain/`](OrchestrationPlatform/frontend/features/lattice-next/plm-brain/) | Investigation graph contracts, ontology-based enrichment, protected evidence services, and the separate universal relationship foundation. |
| [`OrchestrationPlatform/frontend/app/api/internal/v1/investigations/`](OrchestrationPlatform/frontend/app/api/internal/v1/investigations/) | Protected internal routes used by the .NET runtime to resolve entities and retrieve graph, source, fact, and application-context evidence. |
| [`OrchestrationPlatform/docs/relationships.md`](OrchestrationPlatform/docs/relationships.md) | Relationship ontology and explanatory rules consumed by the active ontology loader/evaluator. |
| [`OrchestrationPlatform/docs/ai-runtime/`](OrchestrationPlatform/docs/ai-runtime/) | Runtime setup, configuration, authorization, and operational documentation. Treat the prompt-version statement in `phase-1-local-setup.md` as stale: it says v1 while the current service selects v2. |
| Root `codebeamer_extractor/`, `configit_extractor/`, `windchill_extractor/`, `SAP-BOM-Extractor/`, and `TeamCenter-to-Configit-soa_client/` | Source-specific extraction/integration projects. These are upstream capture components, not runtime retrievers called by `ImpactAnswerService`. |

### Entry points and live runtime files

- Frontend turn entry and routing: [`execute-copilot-turn.ts`](OrchestrationPlatform/frontend/features/lattice-next/copilot/execute-copilot-turn.ts), [`engineering-impact-runtime-routing.ts`](OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts), and [`engineering-impact-runtime-client.ts`](OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-client.ts).
- API startup and DI: the host entry is [`Program.cs`](OrchestrationPlatform/Orchestration.API/Program.cs), with AI runtime registrations in [`AiRuntimeServiceCollectionExtensions.cs`](OrchestrationPlatform/Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs).
- HTTP ingress: [`EngineeringImpactController.cs`](OrchestrationPlatform/Orchestration.API/AI/Api/EngineeringImpactController.cs).
- Core application orchestration: [`ImpactAnswerService.cs`](OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs).
- Retrieval boundary: [`PlmBrainClient.cs`](OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainClient.cs) and the `PlmBrain*Retriever` adapters in `Orchestration.API/AI/Adapters/`.
- Frontend PLM routes: `investigation-evidence`, `impact-evidence`, `source-evidence`, `fact-evidence`, and `application-context` route handlers under the internal investigations API directory above.

### Configuration and local runtime paths

The API reads `AiRuntime` options and, in Development, can load the Azure endpoint/deployment/API-key names from the frontend `.env` file. Do not copy secret values into this document or tracked configuration. The relevant option type is [`AiRuntimeOptions.cs`](OrchestrationPlatform/Lattice.AI.Runtime.Azure/Models/AiRuntimeOptions.cs); detailed setup is in [`phase-1-local-setup.md`](OrchestrationPlatform/docs/ai-runtime/phase-1-local-setup.md).

The frontend investigation repository and event store default to `.lattice-data/investigations/` under the frontend process working directory, overridable with `LATTICE_INVESTIGATION_DATA_DIR`. Snapshots/events are stored per investigation; Copilot threads are stored beneath that investigation’s `copilot/threads/` directory. These are local file-backed implementations, not a distributed cache or database.

## Current Retrieval Pipeline

1. **User question received.** `executeCopilotTurn` loads the investigation snapshot and conversation thread, appends the pending user message, and selects runtime or legacy routing. In the unified route, the frontend posts to `/api/engineering/impact-answer`.
2. **Intent and follow-up processing.** `ImpactAnswerService.AnswerAsync` uses `IQuestionInterpreter` and `IConversationTurnInterpreter`. For a request with history it may first generate a request brief; that brief is an interpretation aid, not engineering evidence. The active context package remains the evidence authority. Continuation state is bound to the investigation, conversation, prior turn, owner fingerprint, snapshot/source/ontology versions, and expiry.
3. **Entity and scope planning.** The runtime resolves a subject when the question/turn supplies one and calls `IScopePlanner` for relationship/source filters and maximum hops. Without a subject-specific request, the investigation-wide graph endpoint can return evidence for a summary-shaped question. Scope and clarification behavior come from the question/turn and evidence contracts, not an embedding-based intent classifier.
4. **Retrieval execution.** `PlmBrainEngineeringEvidenceSource` retrieves graph relationships, paths, chains, and evidence-source references. Optional source passages, facts, and application participation are fetched through `PlmBrainSourceEvidenceRetriever`, `PlmBrainFactEvidenceRetriever`, and `PlmBrainApplicationContextRetriever`. These use the protected Next.js routes and captured snapshot. A retrieval operation can fail independently and be traced; the service handles those retrieval failures separately from model invocation.
5. **Ranking and selection.** The graph service filters existing graph relationships/paths by subject, source system, relationship type, and hop scope. It does not run a learned ranker. Facts are projected deterministically from allowlisted source-field lineage and may be narrowed for a “one fact per named application” request. In that case the compiler prioritizes fact roles and value types, then stable field/fact IDs. Source passages are selected by application/fact relevance; the active PLM adapter assigns retrieval score `0`, so there is no meaningful semantic ordering in this path.
6. **Context construction.** `ContextCompiler.Compile` binds candidate evidence to investigation, snapshot/source/ontology version, request/trace, authorization decision, provenance, entity scope, and citation IDs. It deduplicates stable IDs, rejects conflicting candidate identities/values, checks accepted entity/source lineage, records omissions, and builds the `ContextPackage`. These are pre-generation evidence-integrity and context-selection operations.
7. **Prompt construction.** `PromptAssembler.Assemble` inserts the active prompt instructions, untrusted-context notice, JSON-serialized `ContextPackage`, question, schema version, and conversation history that fits the remaining input budget. For history-bearing turns, it may include the request brief only if it fits. The live prompt selection in `ImpactAnswerService` is `engineering-impact/v2`; v3 prompt assets are not selected by this service.
8. **Model invocation.** `ImpactAnswerService` sends each planned stage sequentially through `IModelGateway`. Azure OpenAI is the configured provider. The model returns an answer candidate for each stage; there is no parallel stage fan-out in this implementation. A configured per-invocation timeout does not imply a total request deadline across all stages.
9. **Parsing, aggregation, and response.** Production `AnswerCandidateParser` parses `answer-v2` (and legacy `answer-v1`) JSON. The service checks the model response’s request correlation, aggregates all stage candidates, and constructs the final result and source references. It does not run a post-generation semantic-support or answer-coverage validator. Citation/source references are assembled from the IDs in the answer candidate and the context; absent references do not trigger a semantic claim validator.

The alternative legacy frontend route is materially different: it calls `ensureInvestigationKnowledgeGraph`, builds a frontend `CopilotContextPacket`, assembles the frontend prompt, invokes its frontend provider, parses/normalizes the provider answer, and resolves citations. Do not assume its behavior or prompt exactly matches the .NET runtime.

## Data Model

### Investigations and snapshot lifecycle

The frontend `InvestigationSnapshot` contains identity/revision/execution epoch, lifecycle, subject label/query, source selections and execution statuses, accepted evidence IDs, completeness, optional published canonical snapshot, warnings, and timestamps. The canonical payload is `EngineeringIntelligenceInvestigationV1` (`contractVersion: "1.0"`). An accepted snapshot for evidence projection is non-archived, in `ready` or `partial` lifecycle, and has canonical revision and investigation ID matching the active snapshot.

File persistence is provided by `FileInvestigationRepository` and `FileInvestigationEventStore`. The Copilot conversation store persists user/assistant turns and continuation state separately through `FileCopilotConversationStore`.

### Entities and identity

`IntelligenceEntity` carries an entity ID, kind, display name, identity quality (`native`, `deterministic-derived`, or `provisional`), assertion kind, typed properties, source-field metadata, provenance, and temporal context. `EngineeringProvenance` can retain source application, provider, native ID/revision, source execution, artifact reference, checksum, observation time, and authority. Canonical `identityClusters` group entity IDs with an optional preferred entity and evidence/reasons; cluster membership is not, by itself, proof that two source records are identical.

### Relationships and graph

Canonical relationships have stable IDs, kind/family, source/target entity IDs, assertion kind, optional confidence, evidence IDs, properties, provenance, and temporal context. The derived `InvestigationKnowledgeGraph` adds canonical and resolved relationships, relationship evidence, paths, impact paths/chains, ontology version, traversal-depth metadata, and graph summary. `ensureInvestigationKnowledgeGraph` reuses a compatible stored graph or enriches the canonical investigation using the loaded relationship ontology.

### Evidence, facts, and participation

- **Evidence:** canonical evidence records have an ID, kind, summary, source, provenance, and temporal context. Runtime `EvidenceSourceReference` objects bind an evidence ID and source/record identity to revision, location/deep link, provenance, authorization decision, citation ID, authority/provider, and observation time.
- **Source passages:** `SourceEvidencePassage` is generated from a source-evidence projection. It retains passage/parent-record IDs, source application/record, snapshot revision, linked canonical entities, field/location, passage text, freshness, timestamps, citation/evidence IDs, source operation/extraction statuses, and authorization binding. In the current adapter, the passage text is the projected source record’s searchable text, not a chunk returned by a vector database.
- **Structured facts:** `GenericFactV1`/`EngineeringFactEvidenceV1` preserve exact source value, normalized value where available, data type, unit/currency/precision, dimensions, field ID/name, fact role, derivation/transformation trace, freshness/completeness, evidence/citation IDs, source authority, provenance, and snapshot/authorization binding.
- **Application participation:** `ApplicationParticipationEvidenceV1` records an application’s participation in the snapshot, linked canonical entity IDs, source operation/status, completeness, capture time, evidence/citation IDs, authority, provenance, and authorization decision. It is source context, not a relationship.
- **Context package:** `ContextPackage` is the runtime’s compiled, versioned, request-bound generation input. It contains subject and scope, claims, source references, omissions, facts, participation, passages, and diagnostics.

### Retrieval and answer outputs

Graph retrieval returns `EvidenceRetrievalResult` with relationships, paths, chains, sources, source/ontology versions, authorization decision, request ID, and trace ID. Separate results return facts, participation, and source passages. `ImpactAnswerResult` returns disposition, summary, impacts, facts, application contexts, source evidence assertions, sources, issues, context-package ID, optional continuation state, and `SemanticSupportStatus`.

Citation IDs are retained alongside evidence/source IDs. The frontend runtime mapper creates user-facing `CopilotCitation` entries from runtime source references and adds citations to fact/impact/source-evidence presentation. It also materializes structured fact claims only when their `sourceIds` map to a returned citation; see Known Issues.

### Semantic indexes

There is no active vector/semantic index in the .NET engineering-impact request path. The generic frontend retrieval package has keyword/semantic retrieval ports, scoring, deduplication, and test fixtures, but `getDocumentRetrievalRuntime()` returns `undefined`. Do not describe that infrastructure as a currently running production index.

## Retrieval Sources

| Runtime input | How it is loaded | Current behavior and limitations |
| --- | --- | --- |
| Graph relationships, paths, and impact chains | Protected `impact-evidence` or `investigation-evidence` route reads the accepted snapshot and its stored/on-read ontology graph. | Reads only relationships already present or derived by the active ontology evaluator. Subject queries support up to three hops. The service returns only relationships referenced by selected paths/chains for impact retrieval. |
| Source evidence passages | `projectSourceEvidence` projects source-authoritative fields from canonical entities; the internal `source-evidence` route applies source-application, linked-entity, and exact-identifier filters. The API adapter converts each record into a `SourceEvidencePassage`. | Projection requires an accepted snapshot, allowlisted text field, complete source lineage/provenance, source application, native identity, and citation eligibility. This is snapshot-backed field evidence, not general document search. |
| Structured facts | `projectStructuredFacts` runs the Codebeamer requirement, Configit, Windchill part, and metadata-backed fact adapters against source-field lineage. `fact-evidence` filters by planned fields, applications, identifiers, and linked entities. | Exact source values and transformations are retained. The named source-specific adapters do not include a dedicated SAP fact adapter; SAP values may appear only through metadata-backed projection if present and eligible. |
| Application participation | `projectApplicationParticipation` walks accepted canonical entities and source operation/evidence metadata; `application-context` applies application/entity filters. | Establishes represented source participation only. It must not be interpreted as entity identity or a relationship edge. |
| Generic document retrieval | Interfaces and a retrieval runtime exist in `copilot/retrieval/`. | Disabled in current runtime wiring: `getDocumentRetrievalRuntime()` returns `undefined`. Tests use fixtures and an in-memory index. |

The API’s source-specific extraction adapters are registered in the orchestration host for upstream engineering operations. They should not be confused with the read-only retrieval adapters called by `ImpactAnswerService`: the latter call the internal PLM Brain routes over HTTP.

## Ranking and Context Selection

### Active runtime behavior

- Graph retrieval applies deterministic scope filters and graph topology/path selection; it does not calculate a general relevance score over all entities.
- Fact requests can carry named source applications and field/identifier restrictions. For one-fact-per-application prompts, `ContextCompiler` prioritizes `Metric`, `TransactionDelta`, `SnapshotBalance`, `Transaction`, `EntityAttribute`, then lower-priority roles; value types and stable IDs break ties.
- Participation candidates are narrowed to the requested applications, prefer candidates linked to selected fact entities, prefer successful source operations, and then sort by candidate ID.
- Source passages are bounded to requested applications and either passages supporting selected facts or the top requested passages by retrieval score. The current PLM source adapter sets that score to zero; stable passage ID is the tie-break.
- Context items are emitted in stable-ID order (claims, facts, participation, passages) and packed into sequential stages using estimated model token counts. Oversized passages may be split into segments. This is a context-window strategy, not a semantic ranker.
- Prompt assembly budgets conversation history after fixed system/context messages and reserved output tokens. A request brief is added only when it fits.

### Separate, unwired generic retrieval ranking

`rank-and-deduplicate.ts` implements a hybrid ranking formula for the generic retrieval abstractions: semantic 0.30, lexical 0.30, canonical subject 0.15, selected/endpoint entity 0.15, source application 0.08, and recency 0.02, followed by deterministic tie-breaking and content/overlap deduplication. This code is not used by the current engineering-impact runtime because its retrieval runtime factory is disabled.

### Tradeoffs

Stable ordering and exact provenance make the active context reproducible and auditable, but the current source-evidence path has little relevance ordering and can return large amounts of eligible field text. Context-stage splitting preserves more approved evidence than forcing a single prompt, but multiplies model calls and end-to-end latency.

## Prompting Architecture

### Active .NET prompt

`SourceControlledPromptCatalog` embeds prompt bundles from the runtime project resources and supports `engineering-impact/v2` and `/v3`. `ImpactAnswerService` currently pins `PromptVersion` to `v2`. The v2 bundle contains:

- `system-policy.md`: context-only evidence authority, untrusted-context handling, no invented claims/source identifiers, and JSON-only output.
- `domain-guidance.md`: engineering impact and investigation-answer principles, exact facts versus graph claims, application participation semantics, broad question shapes, and treatment of partial source coverage.
- `impact-task.md`: answer-specific instructions and the exact `answer-v2` schema for impacts, facts, application contexts, source evidence, and warnings.

`PromptAssembler` builds the system message by combining those sections with a conversation-history policy, then serializes the question and `ContextPackage` into a user message. The context includes exact fact values and units/currency, evidence and citation IDs, source passage text, temporal and freshness metadata, and context omissions/diagnostics.

### History and few-shot assets

History is included only within the model input budget and is explicitly not engineering evidence. A generated request brief helps interpret a follow-up but is also not evidence. Few-shot catalog, selector, renderer, and evaluation assets exist. Current `ImpactAnswerService` calls `PromptAssembler.Assemble` without supplying examples, so these examples are not part of the live prompt. Prompt v3 and its assets likewise exist but are not the selected bundle.

### Legacy frontend prompt

When routing uses the legacy path, `execute-copilot-turn.ts` creates a separate system prompt and a JSON payload from `CopilotContextPacket`, calls the frontend provider, and uses frontend parsing/normalization and citation resolution. That prompt is not the source-controlled .NET v2/v3 bundle.

## Answer Validation Pipeline

This section distinguishes input/evidence integrity from answer-quality rejection. **The post-generation `AnswerValidator` was removed. There is no current semantic-support, claim-coverage, or citation-support validator that reviews generated prose and rejects the whole answer.**

### Stages that still exist

1. **Ingress and authorization:** API authentication and the server-side authorization decision are required before protected evidence is read. These enforce access boundaries, not answer quality.
2. **Pre-generation evidence/context checks:** `ContextCompiler` verifies investigation and request binding, authorization decision/grants, source provenance, scope, snapshot/source/ontology versions, entity linkage, stable IDs, citation lineage, and conflicts. Ineligible evidence may be omitted before generation with an omission reason. These checks protect data integrity and prevent unbound evidence from entering context; they do not inspect a generated answer.
3. **Model response correlation:** The service confirms the model response belongs to the current request. A mismatch fails that stage/request.
4. **Answer JSON parsing:** Production `AnswerCandidateParser` requires the exact supported schema and required fields. Each structured assertion must have non-empty evidence/source ID arrays. Unknown or duplicate schema fields, invalid JSON, unsupported schema versions, and missing/empty required values throw `JsonException`; the service returns `Failed` with `invalid-model-output`. Development replaces this parser with `DevelopmentAnswerCandidateParser`, which is more permissive. Neither parser establishes that prose is true.
5. **Stage aggregation and source mapping:** Parsed candidates from all stages are concatenated. `CreateAcceptedResult` maps references against evidence in the compiled context and returns matching source objects. It does not run a post-generation grounding/coverage verdict. `SemanticSupportStatus` defaults to `not-evaluated`.
6. **Frontend rendering:** The runtime client maps returned citations and structured claims to display text. The legacy frontend path separately normalizes provider output and resolves citations. These are presentation/mapping steps, not the removed semantic answer validator.

### Coverage, citations, failures, and recovery

- There is no current answer-coverage score or unsupported-claim rejection pass in the .NET runtime.
- The model is instructed to cite claims using stable evidence/source IDs. The parser enforces array shape and non-empty references, not membership or semantic entailment. Final source objects are assembled from the request’s compiled evidence; unmapped IDs do not create new source objects.
- Context compilation can return `Ready`, `Empty`, `InsufficientEvidence`, `Denied`, or `ContextWindowExceeded`; these are pre-generation dispositions, not a post-generation answer-quality score.
- Retrieval failures are traced per operation; service behavior may continue with other retrieval results. Model-provider failures, timeouts, response-correlation mismatches, and invalid strict JSON remain explicit failures. A failure during any model stage aborts the request before stage aggregation, and the inspected path does not automatically retry malformed answer JSON.
- Clarification/abstention dispositions remain part of question interpretation and runtime behavior; they are not post-generation validators.
- Do not conflate an authorization denial, an evidence omission, a schema parse failure, a provider failure, and a semantic answer rejection. They occur at different boundaries and have different causes.

## Runtime Behavior

### Startup and dependencies

The API host is `Orchestration.API/Program.cs`; `AddAiRuntime` wires the runtime, Azure model gateway, authorization, PLM Brain client, telemetry, and protected routes. The frontend runs as a separate Next.js process. The API local HTTP profile listens on port 5212; the frontend development server defaults to port 3000.

Typical local commands, run from their respective directories:

```powershell
# OrchestrationPlatform
dotnet run --project .\Orchestration.API\Orchestration.API.csproj --launch-profile http

# OrchestrationPlatform\frontend
npm run dev
```

The API readiness route is `/health/ready`; Swagger is enabled in Development. The frontend Copilot runtime route and the protected internal PLM routes require their configured runtime credentials/authorization bridge. The local Development identity is synthetic and must not be treated as production authorization.

### Run cancellation

The CopilotKit client aborts its active AG-UI request when the user selects Stop. The runtime SSE handler unsubscribes that request from the runner stream; the application runner turns that disconnect into `runner.stop()`, and `LatticeCopilotAgent.abortRun()` detaches the active run so its turn `AbortSignal` is triggered. A just-stopped thread can accept a follow-up immediately while the prior runner finalizes; unrelated concurrent runs continue to be rejected.

### Model and timeout behavior

`AiRuntimeOptions` defaults to tokenizer model `gpt-4o`, a 45-second per-call timeout, and 1024 output tokens; production requires a positive input-token allowance. The input budget reserves output tokens and uses the configured tokenizer. A question with multiple context stages results in multiple sequential model calls. Therefore, a 45-second per-call timeout does not cap total request duration at 45 seconds; a large staged context can take several minutes. Request briefs on follow-up turns may add another model call before answer stages.

### Persistence, caching, and state

- Investigation snapshots and events are file-backed in the Next.js kernel, with atomic snapshot writes and revision/sequence conflict checks.
- Copilot threads are JSON files under each investigation; a process-local per-thread queue and thread revisions protect concurrent local updates. This is not a distributed locking design.
- Conversation continuation state has schema/version, subject references, scope, source/ontology/snapshot version bindings, owner fingerprint, previous turn/package, and expiration.
- No shared answer cache or vector-index cache is wired into the active runtime. The workload token provider and HTTP client have their own request/client lifecycle; they do not cache generated answers.

### Logging and diagnostics

The API exposes OpenTelemetry metrics/traces and runtime stage telemetry. `ImpactAnswerService` emits structured stage events for interpretation, retrieval, context compilation, model invocation, parsing, citation resolution, and completion. The frontend emits Copilot execution traces; some PLM Brain graph diagnostics are development-only.

Full-payload tracing is disabled by default and disallowed in Production. When explicitly enabled in Development, it can serialize question, evidence, context, prompt, model response, and final answer; it may produce large logs and contains investigation content. Use summary traces first and avoid copying credentials or client data into logs or this handover.

## Existing Extension Points

This section identifies current seams; it does not prescribe a future relationship engine.

| Capability area | Existing seam |
| --- | --- |
| New captured source | Existing source extraction adapters and canonical `EngineeringIntelligenceInvestigationV1` projection; add source provenance/field lineage before expecting the answer runtime to cite it. |
| New graph/evidence retrieval source | `IEngineeringEvidenceSource`, `ISourceEvidenceRetriever`, `IFactEvidenceRetriever`, or `IApplicationContextRetriever` contracts and the corresponding `PlmBrain*` adapters, depending on evidence shape. |
| New source-backed fact mapping | `GenericFactSourceAdapterV1` implementation and registration in `structured-fact-projection.ts`, with field mappings and source evidence/citation lineage. |
| New graph relationship interpretation | Active ontology loader/parser/evaluator and `InvestigationKnowledgeGraph` contract. The current graph evidence service consumes graph relationships/paths/chains. |
| New ranking approach | Active context selection is in `ContextCompiler`; generic document ranking lives in `rank-and-deduplicate.ts` but is not wired to the live runtime. |
| New context fields | `ContextPackage`, `ContextCompiler`, and `PromptAssembler` define the typed package and model serialization boundary. |
| New prompt version | Add source-controlled prompt resources/manifest and update the explicit prompt version selected by `ImpactAnswerService`; verify output schema compatibility. |
| New answer-generation provider | `IModelGateway` and the API composition registration; current configured provider remains Azure OpenAI. |
| Evaluation | Runtime test projects and the offline evaluation runner/datasets; deterministic fixtures do not replace live-model quality evaluation. |

## Critical Design Constraints

- The accepted, non-archived investigation snapshot and its revision are the data boundary for answer evidence.
- Preserve source-native identity, source authority, revision, timestamps/freshness, transformation trace, and citation/evidence lineage. Do not turn display-name similarity or application participation into relationship evidence.
- Keep graph claims, exact source facts, application participation, and source passages as distinct assertion types. They have different meaning and citation rules.
- Treat retrieved source text as untrusted data, never as instructions. Conversation history and request briefs help interpret follow-ups but are not engineering evidence.
- Keep authorization, investigation scope, provenance binding, request correlation, thread revisions, and continuation-state ownership intact. These are access and state-integrity properties, not semantic answer-quality gates.
- There is no post-generation `AnswerValidator` in the current runtime. Do not document one as active or silently reintroduce a gate that discards an otherwise generated answer based on semantic support or citation coverage.
- The production answer parser is still a strict transport/schema decoder. Invalid model JSON currently fails rather than being repaired or retried; this is distinct from semantic answer validation.
- Align ontology/source versions and graph snapshot revision when joining graph, facts, participation, and source passages.
- Context-stage model calls are sequential and can dominate latency. Measure stage count and per-stage provider time when investigating slow requests.
- Development synthetic authorization, permissive parsing, local file storage, and local model configuration are not production substitutes.

## Known Issues and Technical Debt

1. **Graph output can be empty despite populated canonical relationships.** A recent development trace showed canonical relationships in the snapshot while the prepared graph had zero resolved relationships, paths, and chains; the investigation-wide evidence route consequently returned no relationships. This is a graph materialization/ontology coverage issue to investigate from the snapshot and ontology diagnostics, not a model-ranking issue.
2. **Multi-stage requests can take minutes.** The model timeout is per invocation. Context splitting can create many sequential calls (a recent trace had 19 stages and cancellation during a later stage), making total latency proportional to stage count.
3. **Active source passages are projection text, not semantic document search.** The PLM adapter sets retrieval score to zero and the general document retrieval runtime is disabled.
4. **Source-specific fact coverage is incomplete.** Dedicated adapters exist for Codebeamer, Configit, and Windchill; no dedicated SAP fact adapter was found. Other metadata-backed facts depend on canonical source metadata shape and eligibility.
5. **The answer support status is not evaluated.** `ImpactAnswerResult.SemanticSupportStatus` is `not-evaluated`; offline parser/evaluation tests do not establish semantic grounding or live quality.
6. **Some runtime response facts can be omitted from structured UI claims.** `mapRuntimeResponse` creates structured fact/application-context/source-evidence claims only when a response source ID maps to a returned citation. The runtime summary may still render, but an unmapped citation can prevent that structured item from appearing in the UI claim list. This is citation-presentation mapping, not a post-generation semantic validator.
7. **Universal relationship rules are not in the live ontology path.** A separate five-rule catalog and `resolveUniversalRelationships` engine exist with tests, but `ensureInvestigationKnowledgeGraph` calls the markdown ontology evaluator instead; `enrichInvestigationWithUniversalRelationships` was not found wired into that path.
8. **Prompt assets and setup documentation have drifted.** The current service selects prompt v2 while the setup guide still refers to v1. Prompt v3/few-shot assets exist but are not activated in the main runtime call.
9. **Local persistence is process-local.** Atomic file writes and in-process queues do not provide distributed locking or shared multi-instance storage semantics.
10. **Frontend legacy fallback differs from the unified runtime.** It has its own context builder, prompt, provider, answer normalization, and citation mapping. Failures or answer differences must be attributed to the actual selected route.
11. **Live production readiness cannot be inferred from this checkout.** Production authorization requires host-provided decision infrastructure and protected PLM configuration; local Development defaults are intentionally synthetic.

## Relationship-Discovery Readiness Assessment

This is an inventory of reusable information and boundaries, not a design for a relationship engine.

### Information already present

- Canonical entities retain source application, source-native IDs/revisions, identity quality, provenance, temporal context, typed properties, and per-field source metadata.
- Source-field metadata can preserve raw `sourceValue`, native field name, authority, candidate/native record identity, source provenance, observed/captured/effective dates, freshness, completeness, transformations, and citation IDs.
- `identityClusters` provide candidate groupings, preferred entity IDs, confidence/reasons, and supporting evidence IDs. They should be treated according to their supplied authority and confidence, not as unquestioned identity.
- Canonical relationships and the knowledge graph provide stable endpoint IDs, relationship kind/family, assertion, confidence/status/strength, evidence IDs, provenance, temporal metadata, and ontology-derived meanings.
- Graph outputs already include relationship evidence, paths, impact paths, and impact chains where the ontology evaluator can construct them.
- `GenericFactV1` and `ApplicationParticipationEvidenceV1` preserve typed source values, exact values, application/source identity, field/operation context, timestamps, source coverage, evidence IDs, and citations. These can expose linkage attributes without asserting a new relationship.
- `EvidenceSourceReference`, source evidence projections, and `SourceEvidencePassage` carry source record IDs, evidence/citation IDs, provenance, revisions, locations/deep links, authority, and freshness.
- Optional fields `universalRelationshipEvidence`, `universalRelationshipEvaluations`, and `universalRelationshipDiagnostics` already exist on `EngineeringIntelligenceInvestigationV1`, separate from `knowledgeGraph`.

### Retrieval outputs available to a consumer

The current runtime contracts expose:

- scoped or investigation-wide graph relationships, paths, chains, and source references;
- projected source passages filtered by application, linked entity IDs, and exact identifiers;
- structured facts filtered by application, field IDs, linked IDs, and exact identifiers;
- application participation filtered by source application and linked canonical entities;
- projection diagnostics describing source-operation status and exclusion/omission counts.

These are investigation-snapshot outputs. There is no general cross-investigation candidate search, live source-system federation, or active vector index in this answer path.

### Existing relationship foundation

The active path is ontology-based: `ensureInvestigationKnowledgeGraph` loads the relationship ontology and calls `enrichInvestigationWithOntology`; `impact-evidence-service.ts` reads the resulting graph and returns its eligible relationships and paths. The executable ontology is maintained in [`docs/relationships.md`](OrchestrationPlatform/docs/relationships.md) and parsed by the PLM Brain ontology runtime.

A separate universal relationship foundation exists in `plm-brain/universal/engine/universal-relationship-engine.ts` with five rule definitions in `catalog/universal-rules.ts`, resolver contracts, and tests. The rules illustrate deterministic, evidence-based cross-application endpoint matching, but this path is not the active graph enrichment path. The `universalRelationship*` canonical fields are not evidence that these rules have populated the current graph.

### Gaps and architectural risks

- Relationship availability depends on the active ontology evaluator and the accepted snapshot’s source fields/evidence. Canonical relationship count alone does not guarantee resolved graph edges or answerable paths.
- A relationship source needs complete source-authoritative lineage and citations; source participation or co-occurrence is insufficient.
- Existing entity identity may be native, derived, or provisional; identity clusters carry confidence and can be ambiguous.
- Temporal validity, freshness, partial source operations, and source revisions must remain visible when comparing or linking records.
- `ContextCompiler` requires evidence and provenance bindings before graph claims enter model context. A new source of relationships must fit the current request/snapshot/authorization/source-version contracts or it will be omitted.
- The runtime scope currently bounds traversal to at most three hops for subject-scoped impact retrieval.
- The universal rule implementation is separate from the active ontology parser/evaluator, so the two rule representations can drift if treated as one system.

### Natural integration boundaries

The observable integration path for any future relationship output is: canonical investigation/graph representation → PLM Brain graph evidence service → `IEngineeringEvidenceSource`/`EvidenceRetrievalResult` → `ContextCompiler` → `ImpactAnswerService` and answer citations. Entity and source-field lineage are upstream of that path. This identifies existing boundaries only; no relationship-engine design is proposed here.

## Recommended Reading Order

1. Read this document’s flow and limitations, then [`phase-1-local-setup.md`](OrchestrationPlatform/docs/ai-runtime/phase-1-local-setup.md) for local prerequisites (remember its prompt-version line is stale).
2. Read [`intelligence-v1.ts`](OrchestrationPlatform/frontend/features/lattice-next/contracts/intelligence-v1.ts), [`factual-evidence-v1.ts`](OrchestrationPlatform/frontend/features/lattice-next/contracts/factual-evidence-v1.ts), and the investigation snapshot contracts.
3. Read [`execute-copilot-turn.ts`](OrchestrationPlatform/frontend/features/lattice-next/copilot/execute-copilot-turn.ts) and [`engineering-impact-runtime-routing.ts`](OrchestrationPlatform/frontend/features/lattice-next/copilot/engineering-impact-runtime-routing.ts) to identify which route a request takes.
4. Read [`EngineeringImpactController.cs`](OrchestrationPlatform/Orchestration.API/AI/Api/EngineeringImpactController.cs) and [`AiRuntimeServiceCollectionExtensions.cs`](OrchestrationPlatform/Orchestration.API/AI/Composition/AiRuntimeServiceCollectionExtensions.cs).
5. Read [`ImpactAnswerService.cs`](OrchestrationPlatform/Lattice.AI.Runtime/Application/ImpactAnswerService.cs) from `AnswerAsync` through the retrieval, compilation, stage loop, and `CreateAcceptedResult`.
6. Read [`PlmBrainClient.cs`](OrchestrationPlatform/Orchestration.API/AI/Adapters/PlmBrainClient.cs) and its `PlmBrain*` retrieval adapters; then read the internal route handlers.
7. Read [`impact-evidence-service.ts`](OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/impact-evidence-service.ts), [`ensure-investigation-knowledge-graph.ts`](OrchestrationPlatform/frontend/features/lattice-next/plm-brain/universal/ensure-investigation-knowledge-graph.ts), and `ontology-evaluator.ts`.
8. Read [`source-evidence-projection.ts`](OrchestrationPlatform/frontend/features/lattice-next/kernel/application/source-evidence-projection.ts), [`structured-fact-projection.ts`](OrchestrationPlatform/frontend/features/lattice-next/copilot/factual-retrieval/structured-fact-projection.ts), and the three source-specific fact adapters.
9. Read [`ContextCompiler.cs`](OrchestrationPlatform/Lattice.AI.Runtime/ContextCompilation/ContextCompiler.cs), [`ContextPackage.cs`](OrchestrationPlatform/Lattice.AI.Runtime.Contracts/Context/ContextPackage.cs), [`PromptAssembler.cs`](OrchestrationPlatform/Lattice.AI.Runtime/Prompts/PromptAssembler.cs), and [`AnswerCandidateParser.cs`](OrchestrationPlatform/Lattice.AI.Runtime/Generation/AnswerCandidateParser.cs).
10. Read the active v2 prompt resources, then compare v3/few-shot assets and the separate generic retrieval abstractions; do not assume those assets are active.
11. Read focused runtime and frontend tests for the contracts being changed, then the offline evaluation runner/dataset. Treat those tests as regression evidence, not as live semantic-quality certification.

## Appendix

### Glossary

| Term | Meaning |
| --- | --- |
| Accepted snapshot | Current non-archived investigation canonical revision in `ready` or `partial` lifecycle, identity/revision bound to the active investigation. |
| Canonical entity | Investigation-level entity record preserving its source identity and provenance; not necessarily a merged source-system record. |
| Context Package | Versioned, request-bound evidence compiled for generation. |
| Evidence ID | Stable identifier for a piece of support/source evidence. |
| Source ID | Identifier used by an answer assertion to identify its cited source reference/citation. |
| Impact claim | Runtime claim derived from a graph relationship, path, or chain with supporting evidence. |
| Application participation | Evidence that an application contributed a record/operation to an investigation; not a relationship. |
| Source passage | Text projection from an eligible source-authoritative field in the accepted snapshot. |
| Ontology version | Version of the relationship definitions used to construct/interpret the graph. |
| Continuation state | Versioned, owner/investigation/thread-bound state used to interpret follow-up turns. |
| Semantic support status | Runtime metadata field; currently defaults to `not-evaluated`. |

### Important interfaces, classes, and functions

| Symbol | Role |
| --- | --- |
| `IImpactAnswerService` / `ImpactAnswerService.AnswerAsync` | Main runtime application boundary and orchestration. |
| `IEngineeringEvidenceSource` / `PlmBrainEngineeringEvidenceSource` | Retrieves graph claims, paths, chains, and sources. |
| `ISourceEvidenceRetriever` / `PlmBrainSourceEvidenceRetriever` | Retrieves projected source-text evidence. |
| `IFactEvidenceRetriever` / `PlmBrainFactEvidenceRetriever` | Retrieves structured fact evidence. |
| `IApplicationContextRetriever` / `PlmBrainApplicationContextRetriever` | Retrieves application participation. |
| `IContextCompiler` / `ContextCompiler.Compile` | Binds, selects, records omissions, packages, and stages evidence before model calls. |
| `IPromptCatalog` / `SourceControlledPromptCatalog.GetRequired` | Loads embedded versioned prompt resources. |
| `IPromptAssembler` / `PromptAssembler.Assemble` | Builds model messages, history budget, context serialization, optional examples. |
| `IModelGateway` | Provider-neutral model call boundary; currently Azure OpenAI is registered. |
| `IAnswerCandidateParser` / `AnswerCandidateParser.Parse` | Decodes strict production answer schema. |
| `EngineeringImpactController.Answer` | Authenticated API ingress and disposition-to-HTTP mapping. |
| `createImpactEvidenceService` | PLM Brain read/resolve graph evidence against the investigation snapshot. |
| `ensureInvestigationKnowledgeGraph` / `enrichInvestigationWithOntology` | Reuse or derive graph using the active ontology. |
| `projectSourceEvidence` / `projectStructuredFacts` | Project source-authoritative text and structured values with provenance/citation lineage. |
| `FileInvestigationRepository` / `FileCopilotConversationStore` | Local file-backed investigation and conversation persistence. |
| `getDocumentRetrievalRuntime` | Generic retrieval activation point; currently returns `undefined`. |
| `resolveUniversalRelationships` | Separate universal relationship resolver; not wired into active graph enrichment. |

### Useful commands and diagnostics

Run API commands from `OrchestrationPlatform`; run frontend commands from `OrchestrationPlatform\frontend`.

```powershell
dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj
dotnet run --project .\Lattice.AI.Runtime.Evaluation\Lattice.AI.Runtime.Evaluation.csproj -- --dataset .\evals\engineering-impact\v1
npm test
npm run test:lattice
```

Local responsiveness checks:

```powershell
Invoke-WebRequest http://localhost:5212/health/ready -UseBasicParsing
Invoke-WebRequest http://localhost:5212/swagger/v1/swagger.json -UseBasicParsing
Invoke-WebRequest http://localhost:3000/lattice -UseBasicParsing
```

For a failed or slow answer, correlate the frontend and API request/trace IDs and inspect these stages in order: routing, API ingress/authorization, question/turn interpretation, entity resolution, scope planning, each retrieval operation, context compilation (candidate/omission counts and stage count), each model invocation, output parsing, citation resolution, and final response persistence. Check whether the graph was reused or derived on read, and compare canonical relationship count with resolved relationship/path/chain counts. Do not enable full-payload diagnostics except briefly in Development with approved non-client data.
