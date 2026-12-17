# AI Runtime Phase 1: Local setup

This guide covers the .NET AI Runtime's local build, offline tests, and the settings needed to connect a developer instance to platform resources. It does not provision Azure resources or define production authorization policy. A Development-only synthetic identity for local PoC validation is documented below. Do not send client data through the runtime until the approval and deployment prerequisites in [Phase 1 Azure resources](phase-1-azure-resources.md) are met.

## Requirements

- .NET 10 SDK (`net10.0`); run commands from `OrchestrationPlatform`.
- An Entra developer identity with access to the Azure resources you intend to use.
- Platform-provided, non-secret endpoint, deployment, identity, and private PLM service values for any connected run.

Check the installed SDK and restore/build the solution:

```powershell
dotnet --version
dotnet restore .\OrchestrationPlatform.slnx
dotnet build .\OrchestrationPlatform.slnx --no-restore
```

Run the AI Runtime tests and offline evaluation:

```powershell
dotnet test .\Lattice.AI.Runtime.Tests\Lattice.AI.Runtime.Tests.csproj
dotnet run --project .\Lattice.AI.Runtime.Evaluation\Lattice.AI.Runtime.Evaluation.csproj -- --dataset .\evals\engineering-impact\v1
```

The evaluation runner uses checked-in fixtures and a deterministic fake model gateway; it does not call Azure OpenAI. To run the broader solution test suite, use:

```powershell
dotnet test .\OrchestrationPlatform.slnx
```

The evaluation report is a deterministic synthetic-fixture regression report, not a live-model evaluation. It sets `referenceIntegrityEvaluated` to `true`, and `semanticSupportEvaluated` and `liveModelQualityEvaluated` to `false` on every run. Reported intent, subject, clarification, bounded-scope, disposition, evidence/reference/path/chain, parse, and omission rates compare explicit case annotations with runtime observations; each rate includes its numerator and denominator, and has a `null` rate when the denominator is zero. Authorization leakage is the count of annotated denied scenarios that reached evidence retrieval or model invocation. Unsupported-reference rejection records deterministic validator rejection attempts; it does not measure prose truth or engineering correctness. A passing fixture run is not proof that generated prose is semantically supported or useful.

The default test suite uses test doubles for model and signing dependencies and does not require Azure credentials. There is no credentialed/live model integration-test target in this phase; do not add Azure credentials to make the default tests contact a model. Keep any future live-model smoke test explicitly separate, opt-in, and covered by the platform's data-handling approval.

## Entra developer sign-in

In Development, the Azure OpenAI gateway uses `AZURE_OPENAI_API_KEY` from the API process environment when it is set; otherwise it uses `DefaultAzureCredential`. Production always uses `DefaultAzureCredential`. For the local API-key path, the key must be available to the .NET API process; values in the frontend `.env` file are not automatically inherited by the API process.

When using the `DefaultAzureCredential` path, sign in with an approved Entra account using the Azure CLI:

```powershell
az login --tenant <platform-provided-tenant-id>
az account show
```

The selected identity must be granted the necessary resource permissions by the platform. This sign-in supplies credentials to Azure SDK clients; it does **not** by itself authenticate a request to the API or provide an authorization decision. Outside the local Development bridge below, API requests need a bearer token accepted by the configured API issuer and audience, and an available server-side authorization-decision provider.

## Local configuration

Use environment variables or an untracked user-secrets store for local values. Do not commit access tokens, client secrets, API keys, signing material, or production connection strings. Endpoint and deployment names are configuration, not credentials.

The model endpoint and deployment use the same environment-variable names as the frontend:

| Setting | Meaning and validation |
| --- | --- |
| `AZURE_OPENAI_ENDPOINT` | HTTPS Azure OpenAI endpoint. |
| `AZURE_OPENAI_DEPLOYMENT` | Required deployment name at that endpoint. |
| `AZURE_OPENAI_API_KEY` | Development only. Azure OpenAI API key read by the API process; never commit or log it. |
| `AiRuntime__TokenizerModelName` | Model identifier used by the Tiktoken tokenizer for token-accurate prompt and context-stage sizing; defaults to `gpt-4o` for the current GPT-4o-mini deployment. Set it to the model family matching a different deployment. |
| `AiRuntime__TimeoutSeconds` | Request timeout; default `45`, valid range `1`–`120`. |
| `AiRuntime__MaxOutputTokens` | Maximum output tokens; default `1024`, valid range `1`–`8192`. |
| `AiRuntime__MaxInputTokens` | Optional in Development; defaults to `128000` for the configured GPT-4o-mini deployment and is used to split the complete approved evidence set into model-sized stages. An explicit value is respected. Production requires a deployment-specific allowance. |
| `AiRuntime__WindchillSapNarrationMaxPromptTokens` | Maximum input tokens for WC→SAP impact narration; defaults to `40000`, valid range `1`–`40000`. The configured model input allowance minus reserved output tokens remains the hard limit. |
| `AiRuntime__MaxConcurrentAnswerStages` | Maximum answer stages executed concurrently; defaults to `2`, must be at least `1`. Set to `1`, `2`, or `4` for matched concurrency comparisons. |
| `AiRuntime__EnableRequestBrief` | Enables the optional request-brief model call for requests with conversation history; defaults to `true`. Set to `false` for an ablation; the original question, selected history, and answer-generation path remain enabled. |

In Development, the .NET API loads only `AZURE_OPENAI_ENDPOINT`, `AZURE_OPENAI_DEPLOYMENT`, and `AZURE_OPENAI_API_KEY` from `frontend/.env`. Values already supplied to the API process take precedence, and no setting values are logged. The file is not loaded outside Development. From the `OrchestrationPlatform` directory, start the API:

```powershell
$env:AiRuntime__TimeoutSeconds = "45"
$env:AiRuntime__MaxOutputTokens = "1024"
$env:AiRuntime__Authentication__Authority = "<platform-provided-entra-authority>"
$env:AiRuntime__Authentication__Audience = "<platform-provided-api-audience>"
dotnet run --project .\Orchestration.API\Orchestration.API.csproj --launch-profile http
```

Development uses the finite `128000` input allowance when no explicit value is configured. The runtime uses the configured model's Tiktoken tokenizer for prompt and context-stage sizing, reserves the configured output allowance, and partitions the approved evidence across stages rather than trimming the evidence set to fit one request.

`AiRuntime:Authentication:Authority` and `AiRuntime:Authentication:Audience` configure JWT bearer validation at API ingress. The API validates issuer, audience, signature, and lifetime with no clock skew. The Phase 1 model provider is fixed to Azure OpenAI, and the prompt is the source-controlled `engineering-impact/v1`; neither is selected by configuration.

Outside Development, the input allowance is the configured maximum model input/context window for the selected deployment. The runtime counts prompt messages and compiled context stages with the Tiktoken encoding selected by `AiRuntime__TokenizerModelName`, and reserves `MaxOutputTokens` before assigning the full approved context across stages. Keep the tokenizer model aligned with the actual deployment; Azure deployment aliases do not identify their underlying model automatically. The provider remains authoritative for request acceptance, but the stage planner no longer relies on UTF-8-bytes-divided-by-four estimates for configured Azure model calls.

Telemetry keeps request/trace correlation, stage/outcome data, bounded quality counts, model configuration/version, and token counts. Investigation, canonical entity, tenant, and Context Package identifiers are excluded by default. The `AiRuntime__Telemetry__IncludeInvestigationIdentifier`, `IncludeEntityIdentifier`, `IncludeTenantIdentifier`, and `IncludeContextPackageIdentifier` settings are opt-in and should only be enabled with explicit security approval. Subject IDs, authorization decision IDs, credential headers, URL query values, and raw question/prompt/answer/evidence content remain excluded.

Quality metrics are aggregate only: request outcomes include disposition counts, and context metrics count omissions and input-budget exhaustion. These metrics have no case, entity, source, claim, or request identifiers. The runtime does not compute answer-grounding or unsupported-assertion scores.

PLM Brain settings are nested under `AiRuntime:PlmBrain` (use double underscores in environment-variable names):

| Environment variable | Purpose |
| --- | --- |
| `AiRuntime__PlmBrain__BaseAddress` | Platform-provided private PLM service base address. |
| `AiRuntime__PlmBrain__WorkloadScope` | Entra scope requested for the API workload token. |
| `AiRuntime__PlmBrain__TenantClaimType` | Tenant claim read from the validated API identity; default `tid`. |
| `AiRuntime__PlmBrain__SubjectClaimType` | Subject claim read from the validated API identity; default `sub`. |
| `AiRuntime__PlmBrain__TicketIssuer` | Issuer placed in the signed authorization decision ticket. |
| `AiRuntime__PlmBrain__TicketAudience` | Audience placed in the signed authorization decision ticket. |
| `AiRuntime__PlmBrain__SigningKeyVaultUri` | Platform-provided Key Vault URI used by the signing adapter. |
| `AiRuntime__PlmBrain__SigningKeyName` | Key Vault key name used to sign decision tickets. |
| `AiRuntime__PlmBrain__MaximumAuthorizationTicketLifetimeSeconds` | Ticket lifetime cap; default `60`, valid range `1`–`60` seconds. |

These are platform configuration values, not substitutes for policy. Outside Development, the API derives identity and authorization server-side; callers must not supply tenant, subject, grants, policy decision, or a signed ticket. `AddAiRuntime` registers `UnavailableResourceAuthorizationDecisionProvider` unless the host supplies a real provider. That default returns no decision, so requests are denied (fail closed); configuring model settings or signing-key settings alone does not enable authorization. Development instead uses the explicitly documented synthetic local identity and does not load Key Vault ticket signing.

`AzureMonitor:Enabled` defaults to `false`. When enabled, configure `AzureMonitor:ConnectionString` or `APPLICATIONINSIGHTS_CONNECTION_STRING`; enabling the exporter without either value causes startup to fail. Do not put an environment-specific connection string in tracked files.

## PLM service environment

The TypeScript PLM service requires the following environment variables for protected internal routes:

| Variable | Requirement |
| --- | --- |
| `LATTICE_PLM_SERVICE_ISSUER` | Expected issuer for the API workload token. |
| `LATTICE_PLM_SERVICE_AUDIENCE` | Expected audience for the API workload token. |
| `LATTICE_PLM_SERVICE_JWKS_URL` | URL from which the service verifies workload-token public keys. |
| `LATTICE_PLM_SERVICE_ROLE` | Required role or scope on the workload token. |
| `LATTICE_DECISION_ISSUER` | Expected issuer of the signed authorization decision ticket. |
| `LATTICE_DECISION_AUDIENCE` | Expected audience of the signed authorization decision ticket. |
| `LATTICE_DECISION_TRUSTED_JWKS` | JSON JWK set containing trusted public decision-signing keys. |
| `LATTICE_DECISION_MAX_LIFETIME_SECONDS` | Optional ticket-lifetime cap; default `60`, valid range `1`–`60`. |
| `LATTICE_DECISION_REVOCATION_CHECK_REQUIRED` | Optional; set to the literal `true` to require a configured revocation checker. |

The service verifies RS256 signatures and issuer/audience, requires the ticket to be unexpired and bound to the active investigation, operation, request, and required grant, and rejects an expired ticket. If revocation checking is required but unavailable—or a configured check cannot determine status—the request is denied. When a checker is configured, it runs and rejects a revoked decision; with no checker, revocation checking is not performed unless the required flag is set, in which case the request is denied.

Authorization tests use a test-only fake signer; they do not generate an ephemeral RSA key, call Key Vault, or produce a cryptographically verifiable ticket. Production signing uses the configured Key Vault key. Do not copy test signing output or use a production private key in local tests. The production signing and public-key distribution boundary is described in the [Azure resource guide](phase-1-azure-resources.md).

## Copilot engineering-impact routing

In `Development`, the runtime endpoint defaults to `http://localhost:5212`, the PLM Brain base address defaults to `http://localhost:3000`, and the frontend Copilot server-side flag `LATTICE_AI_RUNTIME_ENGINEERING_IMPACT_ANSWERS_ENABLED` defaults to enabled. An explicit `true` or `false` overrides that default. The API creates a synthetic local identity for requests without a caller credential; it also accepts the local development token `lattice-local-development`. Protected local PLM routes use that token as both the workload identity and decision ticket. This is a synthetic development identity, not the signed-in developer's identity, and it is not enabled outside `Development`.

When validating the local frontend's fact-evidence route with the frontend running on `http://localhost:3001`, set `AiRuntime__PlmBrain__BaseAddress=http://localhost:3001` in the API process environment before starting the API. The default `http://localhost:3000` remains appropriate when a separate local PLM Brain is running there.

This bridge exists only to validate the local Question → Runtime → ContextCompiler → stages → model path. It grants the two runtime operations to local development requests without investigation ownership or per-user authorization. Do not use it with production or client data, expose the local API to a network, or enable this mode outside a local development environment. Production retains JWT bearer authentication, the unavailable authorization-provider default, and signed PLM decision tickets.

In Development, the answer pipeline uses a permissive parser: it extracts a JSON `summary` when available, otherwise returns model text as the summary. Production uses the strict answer parser. Neither path runs a post-generation answer validator or rejects an answer based on citation or claim support. Retrieval failures are recorded in execution traces; the runtime continues with other successfully retrieved context and does not add infrastructure error details to the investigation context. Model-provider failures remain explicit failures.

Development API configuration keeps summary execution traces enabled and disables full-payload traces by default. Summary traces retain stage timing and counts and report explicit application-name mentions, whether the Windchill–Codebeamer relationship path was selected, a stable selection reason, requested application/field IDs, fact counts grouped by application and field at retrieval/context/answer stages, context candidate counts grouped by application/kind/reason code, and citation-resolution totals. These summaries contain no fact values, evidence passages, prompts, answers, candidate IDs, or record IDs. Per-candidate IDs and raw payloads remain exclusive to full traces.

To temporarily include the question, retrieved evidence, compiled context, exact model prompt, model response, and final answer in local traces, set `LATTICE_COPILOT_DIAGNOSTICS_FULL_PAYLOAD_TRACE=true` in the frontend server environment and `AiRuntime__Diagnostics__FullPayloadTraceEnabled=true` in the API environment while `NODE_ENV=development`. Full traces serialize investigation content and can create very large logs; a regression trace produced about 110 MB across three requests. Enable them only briefly with synthetic data when necessary. Credential fields and bearer tokens are redacted, but investigation content is not. Full-payload tracing is prohibited in Production.

The local API readiness endpoint reports `AI_RUNTIME_MODEL_CONFIGURATION_NOT_CONFIGURED` until `AiRuntime` has a valid HTTPS endpoint, deployment, and token budgets. The runtime logs only the active credential provider path (`DevelopmentApiKey` or `DefaultAzureCredential`), never the key. With the flag enabled, questions with an active investigation ID—including broad summaries, evidence, application participation, and exact facts—route to the runtime; other cases retain the existing route.
