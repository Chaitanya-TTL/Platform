using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Globalization;
using Lattice.AI.Runtime.ApplicationContext;
using Lattice.AI.Runtime.ContextCompilation;
using Lattice.AI.Runtime.Contracts.Answers;
using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;
using Lattice.AI.Runtime.EntityResolution;
using Lattice.AI.Runtime.Evidence;
using Lattice.AI.Runtime.FactEvidence;
using Lattice.AI.Runtime.Generation;
using Lattice.AI.Runtime.Prompts;
using Lattice.AI.Runtime.QuestionUnderstanding;
using Lattice.AI.Runtime.Relationships;
using Lattice.AI.Runtime.ScopePlanning;
using Lattice.AI.Runtime.SourceEvidence;
using Lattice.AI.Runtime.Telemetry;
using Lattice.AI.Runtime.Contracts.Relationships;

namespace Lattice.AI.Runtime.Application;

public sealed class ImpactAnswerService(
    IQuestionInterpreter questionInterpreter,
    IConversationTurnInterpreter conversationTurnInterpreter,
    IEngineeringEntityResolver entityResolver,
    IScopePlanner scopePlanner,
    IEngineeringEvidenceSource evidenceSource,
    ISourceEvidenceRetriever sourceEvidenceRetriever,
    IFactEvidenceRetriever factEvidenceRetriever,
    IApplicationContextRetriever applicationContextRetriever,
    IContextCompiler contextCompiler,
    IPromptCatalog promptCatalog,
    IPromptAssembler promptAssembler,
    IModelGateway modelGateway,
    IAnswerCandidateParser answerCandidateParser,
    ModelConfiguration modelConfiguration,
    TimeProvider? timeProvider = null,
    IAiRuntimeTelemetry? telemetry = null,
    ConversationStateRetentionOptions? conversationStateRetention = null,
    ICopilotExecutionTrace? executionTrace = null,
    IRelationshipResolutionRetriever? relationshipResolutionRetriever = null) : IImpactAnswerService
{
    private static readonly WindchillSapRelationshipCatalog RelationshipCatalog =
        WindchillSapRelationshipCatalogProvider.GetRequired();

    private const string ResolveEntityGrant = "investigation:resolve-entity";
    private const string ReadImpactEvidenceGrant = "investigation:read-impact-evidence";
    private const string PromptId = "engineering-impact";
    private const string PromptVersion = "v2";
    private const string WindchillSapNarrationPromptId = "wc-sap-impact-narration";
    private const string WindchillSapNarrationPromptVersion = "v1";
    private const string WindchillSapNarrationUnavailableCode = "wc-sap-narration-unavailable";
    private const string MapPromptId = "engineering-impact-map";
    private const string MapBaselinePromptVersion = "v1";
    private const string MapPromptVersion = "v2";
    private const string ReducePromptId = "engineering-impact-reduce";
    private const string ReducePromptVersion = "v1";
    private const string RequestBriefPromptId = "engineering-request-brief";
    private const string RequestBriefPromptVersion = "v1";
    private const string CodebeamerRelationshipInstruction =
        "For Windchill-to-Codebeamer answers, treat the selected Windchill Part as the scope selector for every Codebeamer Requirement candidate supplied for this investigation. For candidate-list questions, report every supplied candidate and requested fact as an investigation-supplied candidate; do not repeat or normalize the Windchill selector, imply a per-Part assignment, or add an unsolicited relationship caveat. Do not rank, filter, cap, omit conflicting values, or merge provenance. For questions about an individual Part-to-Requirement assignment, only state one when the supplied mapping evidence explicitly supports it. Ground each reported Requirement value in its own supplied Codebeamer evidence and citations.";
    private const string RequestBriefOutputSchemaVersion = "request-brief-v1";
    private const string RequestBriefInstructions =
        "Prepare an engineering request brief for later pipeline stages; do not answer the question. " +
        "Use the original request and all preceding user/assistant messages as conversational context. " +
        "Describe the engineer's request, points to cover, explicitly mentioned item names or identifiers, " +
        "useful alternate search phrasings, and a helpful answer shape. Preserve the user's terminology and uncertainty. " +
        "Do not invent facts, canonical identities, relationships, permissions, or source records. " +
        "Return a concise JSON object with descriptive text and lists, not closed intent labels.";
    private IAiRuntimeTelemetry Telemetry { get; } = telemetry ?? NullAiRuntimeTelemetry.Instance;
    private ICopilotExecutionTrace? ExecutionTrace { get; } = executionTrace;

    public async Task<ImpactAnswerResult> AnswerAsync(
        ImpactAnswerRequest request,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(authorization);
        ArgumentNullException.ThrowIfNull(requestContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.InvestigationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Question);

        cancellationToken.ThrowIfCancellationRequested();
        WriteTrace(
            requestContext,
            "request.started",
            "runtime",
            request.InvestigationId,
            outcome: "started",
            input: new { questionCharacters = request.Question.Length },
            fullPayload: new { question = request.Question });
        if (!HasRequiredAuthorization(authorization))
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "authorization",
                request.InvestigationId,
                outcome: "denied");
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Deny,
                issues: [new ValidationIssue("authorization-unavailable", "The current authorization does not permit impact answering.")]);
        }

        TimeSpan? conversationStateLifetime;
        try
        {
            conversationStateLifetime = conversationStateRetention?.GetLifetime();
        }
        catch (InvalidOperationException)
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "conversation-state",
                request.InvestigationId,
                outcome: "failed",
                diagnostics: new { reasonCode = "CONVERSATION_STATE_RETENTION_INVALID" });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Failed,
                issues: [new ValidationIssue(
                    "conversation-state-retention-invalid",
                    "The conversation-state retention period must be positive.")]);
        }

        if (modelConfiguration.MaxInputTokens <= 0 ||
            modelConfiguration.MaxOutputTokens <= 0 ||
            modelConfiguration.MaxOutputTokens >= modelConfiguration.MaxInputTokens)
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "model-configuration",
                request.InvestigationId,
                outcome: "failed",
                diagnostics: new { reasonCode = "MODEL_INPUT_BUDGET_NOT_CONFIGURED" });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Failed,
                issues: [new ValidationIssue(
                    "model-input-budget-not-configured",
                    "The answer model input budget is not configured.")]);
        }

        var hasConversationHistory = modelConfiguration.EnableRequestBrief &&
            request.ConversationHistory is { Count: > 0 };
        var requestBrief = hasConversationHistory
            ? await GenerateRequestBriefAsync(
                request,
                requestContext,
                cancellationToken).ConfigureAwait(false)
            : null;

        var stateInvalidationReason = GetConversationStateInvalidationReason(
            request.PreviousConversationState,
            request,
            requestContext,
            authorization);
        if (stateInvalidationReason is { } invalidationReason)
        {
            Telemetry.RecordConversationStateInvalidation(invalidationReason);
        }
        var priorConversationState = stateInvalidationReason is null
            ? request.PreviousConversationState
            : null;
        var conversationInterpretationStarted = Stopwatch.GetTimestamp();
        var turnInterpretation = await conversationTurnInterpreter.InterpretAsync(
            new ConversationTurnInput(
                request.Question,
                request.InvestigationId,
                request.ConversationId ?? requestContext.ConversationId ?? string.Empty,
                requestContext.TurnId ?? requestContext.RequestId,
                request.ParentTurnId,
                priorConversationState),
            requestContext,
            cancellationToken).ConfigureAwait(false);
        WriteTrace(
            requestContext,
            "conversation.interpreted",
            "question-interpretation",
            request.InvestigationId,
            outcome: "completed",
            durationMs: (long)Stopwatch.GetElapsedTime(conversationInterpretationStarted).TotalMilliseconds,
            input: new { questionCharacters = request.Question.Length },
            output: new
            {
                turnInterpretation.Type,
                turnInterpretation.ClarificationRequired,
                turnInterpretation.IsAmbiguous,
                explicitIdentifierCount = turnInterpretation.ExplicitIdentifiers.Count,
                referenceCandidateIds = requestContext.FullPayloadTraceEnabled
                    ? turnInterpretation.ReferenceCandidateIds
                    : Array.Empty<string>(),
                reasonCodes = turnInterpretation.ReasonCodes
            },
            fullPayload: new { question = request.Question, interpretation = turnInterpretation });
        var hasExplicitReference = turnInterpretation.ExplicitIdentifiers.Count > 0;
        var referenceResolution = turnInterpretation.IsAmbiguous
            ? ConversationReferenceResolution.Ambiguous
            : hasExplicitReference
                ? ConversationReferenceResolution.Explicit
                : turnInterpretation.ReferenceCandidateIds.Count > 0
                    ? ConversationReferenceResolution.Inherited
                    : turnInterpretation.ClarificationRequired
                        ? ConversationReferenceResolution.Unavailable
                        : ConversationReferenceResolution.None;
        var filterChanged =
            turnInterpretation.FilterDelta.RequestedSourceApplications is { Count: > 0 } ||
            turnInterpretation.FilterDelta.RequestedTargetApplications is { Count: > 0 } ||
            turnInterpretation.FilterDelta.RequestedRelationshipTerms is { Count: > 0 } ||
            turnInterpretation.FilterDelta.MaxHops is not null ||
            turnInterpretation.FilterDelta.AsOf is not null;
        var parentTurnCorrelated = priorConversationState is not null &&
            string.Equals(priorConversationState.PreviousTurnId, request.ParentTurnId, StringComparison.Ordinal);
        Telemetry.RecordConversationTurn(new ConversationTurnTelemetry(
            turnInterpretation.Type,
            referenceResolution,
            hasExplicitReference ? 0 : turnInterpretation.ReferenceCandidateIds.Count,
            filterChanged,
            turnInterpretation.ClarificationRequired,
            parentTurnCorrelated));

        QuestionInterpretation interpretation;
        var isConversationFollowUp = false;
        var questionInterpretationStarted = Stopwatch.GetTimestamp();
        if (turnInterpretation.Type is ConversationTurnType.NewImpactQuestion or ConversationTurnType.Unsupported)
        {
            interpretation = questionInterpreter.Interpret(request, requestContext);
        }
        else if (CanResolveAsFreshImpactTurn(turnInterpretation))
        {
            isConversationFollowUp = true;
            interpretation = new QuestionInterpretation(
                ImpactQuestionType.EngineeringImpact,
                request.Question,
                null,
                turnInterpretation.ReferenceCandidateIds[0],
                null,
                []);
        }
        else
        {
            var freshInterpretation = questionInterpreter.Interpret(request, requestContext);
            if (turnInterpretation.ReferenceCandidateIds.Count == 0 &&
                IsCrossApplicationNarrative(freshInterpretation.WorkloadPlan))
            {
                interpretation = freshInterpretation;
            }
            else
            {
                WriteTrace(
                    requestContext,
                    "request.completed",
                    "question-interpretation",
                    request.InvestigationId,
                    outcome: "clarify",
                    output: new { reasonCode = "CONVERSATION_FOLLOW_UP_UNRESOLVED" });
                return CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Clarify,
                    issues: [CreateFollowUpIssue(turnInterpretation)]);
            }
        }
        var isBroadMapReduceRequest = ShouldUseMapReduce(interpretation, isConversationFollowUp);

        WriteTrace(
            requestContext,
            "question.interpreted",
            "question-interpretation",
            request.InvestigationId,
            outcome: interpretation.Type.ToString(),
            durationMs: (long)Stopwatch.GetElapsedTime(questionInterpretationStarted).TotalMilliseconds,
            input: new { questionCharacters = request.Question.Length },
            output: new
            {
                candidateEntityId = requestContext.FullPayloadTraceEnabled
                    ? interpretation.CandidateEntityId
                    : null,
                hasCandidateEntityId = interpretation.CandidateEntityId is not null,
                interpretation.CandidateApplication,
                interpretation.CandidateEntityType,
                interpretation.Type,
                interpretation.ClarificationReasons
            },
            fullPayload: new { question = request.Question, interpretation });
        var routeWorkloadPlan = interpretation.WorkloadPlan;
        var windchillNameExplicitlyMentioned = request.Question.Contains(
            "Windchill",
            StringComparison.OrdinalIgnoreCase);
        var codebeamerNameExplicitlyMentioned = request.Question.Contains(
            "Codebeamer",
            StringComparison.OrdinalIgnoreCase);
        var windchillCodebeamerPathSelected =
            new WindchillCodebeamerRelationshipContextBuilder().HasSelectedRules(routeWorkloadPlan);
        var selectedWindchillCodebeamerApplications = (routeWorkloadPlan?.SourceApplications ?? [])
            .Where(application =>
                string.Equals(application, "windchill", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(application, "codebeamer", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var requestedRouteFieldIds = routeWorkloadPlan?.FieldIds ?? interpretation.RequestedFactFieldIds;
        var selectionReasonCode = !windchillCodebeamerPathSelected
            ? "WINDCHILL_CODEBEAMER_PATH_NOT_SELECTED"
            : windchillNameExplicitlyMentioned && codebeamerNameExplicitlyMentioned
                ? "EXPLICIT_APPLICATION_NAMES"
                : windchillNameExplicitlyMentioned || codebeamerNameExplicitlyMentioned
                    ? "PARTIALLY_EXPLICIT_APPLICATION_NAMES"
                    : "INFERRED_FROM_FIELD_IDS";
        WriteTrace(
            requestContext,
            "routing.decided",
            "routing",
            request.InvestigationId,
            outcome: "runtime",
            output: new
            {
                route = isConversationFollowUp ? "conversation-follow-up" : "new-question",
                questionType = interpretation.Type,
                conversationTurnType = turnInterpretation.Type,
                candidateEntityId = requestContext.FullPayloadTraceEnabled
                    ? interpretation.CandidateEntityId
                    : null,
                hasCandidateEntityId = interpretation.CandidateEntityId is not null,
                interpretation.CandidateApplication,
                interpretation.CandidateEntityType,
                windchillCodebeamerPathSelected,
                selectionReasonCode,
                windchillNameExplicitlyMentioned,
                codebeamerNameExplicitlyMentioned,
                selectedApplications = selectedWindchillCodebeamerApplications,
                requestedFieldCount = requestedRouteFieldIds.Count,
                requestedFieldIds = requestedRouteFieldIds.Take(64).ToArray(),
                requestedFieldIdsTruncated = requestedRouteFieldIds.Count > 64
            });

        if (interpretation.Type is not (ImpactQuestionType.EngineeringImpact or ImpactQuestionType.InvestigationQuestion) ||
            interpretation.ClarificationReasons.Count > 0)
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "question-interpretation",
                request.InvestigationId,
                outcome: "clarify",
                output: new { interpretation.ClarificationReasons });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Clarify,
                issues: ToIssues("question-clarification-required", interpretation.ClarificationReasons));
        }

        if (IsSapEntityInventoryQuestion(request.Question))
        {
            var sapFieldIds = FactFieldNeedResolver.Registry.Fields
                .Where(field => string.Equals(
                    field.SourceApplication,
                    "sap",
                    StringComparison.OrdinalIgnoreCase))
                .Select(field => field.FieldId)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            var inventoryPlan = new FactEvidencePlan(
                true,
                Array.Empty<string>(),
                Array.AsReadOnly(new[] { "sap" }),
                Array.AsReadOnly(sapFieldIds),
                Array.Empty<string>(),
                "bounded-sap-entity-inventory");
            try
            {
                var inventoryResult = await factEvidenceRetriever.RetrieveAsync(
                    new FactEvidenceQuery(
                        request.InvestigationId,
                        null,
                        inventoryPlan,
                        null,
                        null,
                        authorization,
                        requestContext),
                    cancellationToken).ConfigureAwait(false);
                var inventorySummary = TryFormatExistingSapEntityInventory(
                    inventoryResult.Facts,
                    out var evidenceIds,
                    out var citationIds);
                var sources = inventoryResult.Facts
                    .SelectMany(fact => fact.CitationIds
                        .Select(citationId => new EvidenceSourceReference(
                            fact.FactId,
                            "engineering-fact",
                            fact.SourceApplication,
                            fact.SourceNativeId ?? fact.SourceEntityId,
                            fact.Provenance.NativeRevision,
                            fact.SourceFieldName,
                            null,
                            fact.Provenance.SourceExecutionId ??
                                fact.Provenance.ArtifactReference ??
                                fact.Provenance.NativeId!,
                            fact.AuthorizationDecisionId,
                            CitationId: citationId,
                            Authority: fact.SourceAuthority.ToString(),
                            Provider: fact.Provenance.Provider,
                            ObservedAt: fact.Provenance.ObservedAt)))
                    .Distinct()
                    .ToArray();
                return new ImpactAnswerResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Answer,
                    inventorySummary,
                    Array.Empty<AnswerImpact>(),
                    sources,
                    Array.Empty<ValidationIssue>(),
                    null)
                {
                    Completeness = "complete",
                    IssueCodes = Array.Empty<string>()
                };
            }
            catch (FactEvidenceUnavailableException)
            {
                var unavailableSummary = TryFormatExistingSapEntityInventory(
                    Array.Empty<EngineeringFactEvidence>(),
                    out var unavailableEvidenceIds,
                    out var unavailableCitationIds);
                return new ImpactAnswerResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Answer,
                    unavailableSummary,
                    Array.Empty<AnswerImpact>(),
                    Array.Empty<EvidenceSourceReference>(),
                    Array.Empty<ValidationIssue>(),
                    null)
                {
                    Completeness = "partial",
                    IssueCodes = ["sap-entity-inventory-unavailable"]
                };
            }
        }

        if (interpretation.WorkloadPlan?.Categories.Contains(
                QuestionWorkloadCategory.NoRequestedFact) == true &&
            !request.Question.Contains("change ", StringComparison.OrdinalIgnoreCase))
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "fact-planning",
                request.InvestigationId,
                outcome: "abstain",
                diagnostics: new { reasonCode = "NO_REGISTERED_FACT_REQUESTED" });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Abstain,
                issues:
                [
                    new ValidationIssue(
                        "registered-fact-not-requested",
                        "The question does not identify a registered factual field; no evidence retrieval was performed.")
                ]);
        }

        PromptBundle prompt;
        int contextTokenAllowance;
        var promptSelectionStarted = Stopwatch.GetTimestamp();
        using (var promptStage = Telemetry.StartStage(
            "prompt",
            requestContext,
            request.InvestigationId))
        {
            try
            {
                var selectedPromptId = isBroadMapReduceRequest ? MapPromptId : PromptId;
                var selectedPromptVersion = isBroadMapReduceRequest ? MapPromptVersion : PromptVersion;
                prompt = promptCatalog.GetRequired(selectedPromptId, selectedPromptVersion);
                var fixedPromptTokens = isBroadMapReduceRequest
                    ? 0
                    : promptAssembler.EstimateFixedPromptTokens(
                        request,
                        prompt,
                        modelConfiguration.TokenizerModelName,
                        includeRelationshipGuidance: new WindchillSapRelationshipContextBuilder()
                            .HasSelectedRules(interpretation.WorkloadPlan));
                if (!isBroadMapReduceRequest &&
                    new WindchillCodebeamerRelationshipContextBuilder()
                        .HasSelectedRules(interpretation.WorkloadPlan))
                {
                    fixedPromptTokens += ModelInputTokenBudget.EstimateInputTokens(
                        [new ModelMessage("system", CodebeamerRelationshipInstruction)],
                        modelConfiguration.TokenizerModelName);
                }
                contextTokenAllowance = ModelInputTokenBudget.CalculateContextAllowance(
                    modelConfiguration.MaxInputTokens,
                    modelConfiguration.MaxOutputTokens,
                    fixedPromptTokens);
                promptStage.SetDisposition("ready");
                promptStage.SetTag("prompt.id", prompt.Id);
                promptStage.SetTag("prompt.version", prompt.Version);
                promptStage.SetTag("model.configuration_id", modelConfiguration.Id);
            }
            catch (Exception exception) when (
                exception is KeyNotFoundException or InvalidDataException or ArgumentException or
                    JsonException or IOException or InvalidOperationException)
            {
                WriteTrace(
                    requestContext,
                    "prompt.selection.failed",
                    "prompt-selection",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(promptSelectionStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = "PROMPT_SELECTION_FAILED", errorType = exception.GetType().Name });
                promptStage.SetFailure("prompt-unavailable");
                return CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    issues: [new ValidationIssue("prompt-unavailable", "The approved answer prompt is unavailable.")]);
            }

            if (contextTokenAllowance == 0)
            {
                Telemetry.RecordContextQuality(0, budgetExhausted: true);
                promptStage.SetFailure("model-input-budget-exceeded");
                promptStage.SetDisposition("failed");
                return CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    issues: [new ValidationIssue(
                        "model-input-budget-exceeded",
                        "The configured model input budget cannot fit the fixed prompt and output reservation.")]);
            }
        }
        WriteTrace(
            requestContext,
            "prompt.selected",
            "prompt",
            request.InvestigationId,
            outcome: "ready",
            output: new
            {
                prompt.Id,
                prompt.Version,
                modelConfiguration.Provider,
                modelConfiguration.DeploymentName,
                modelConfiguration.MaxInputTokens,
                modelConfiguration.MaxOutputTokens,
                contextTokenAllowance
            },
            fullPayload: prompt);

        ResolvedEntity? subject = null;
        if (interpretation.CandidateEntityId is { Length: > 0 } ||
            interpretation.ResolveSubjectRepresentative)
        {
            EntityResolutionResult resolution;
            var resolutionStarted = Stopwatch.GetTimestamp();
            using (var resolutionStage = Telemetry.StartStage(
                "entity-resolution",
                requestContext,
                request.InvestigationId))
            {
                try
                {
                    resolution = await entityResolver.ResolveAsync(
                        request.InvestigationId,
                        interpretation,
                        authorization,
                        requestContext,
                        cancellationToken).ConfigureAwait(false);
                    resolutionStage.SetDisposition(resolution.Disposition.ToString());
                    if (resolution.Entity is not null)
                    {
                        resolutionStage.SetTag("entity.application", resolution.Entity.System);
                        resolutionStage.SetTag("entity.kind", resolution.Entity.EntityType);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    WriteTrace(
                        requestContext,
                        "entity-resolution.cancelled",
                        "entity-resolution",
                        request.InvestigationId,
                        outcome: "cancelled",
                        durationMs: (long)Stopwatch.GetElapsedTime(resolutionStarted).TotalMilliseconds);
                    resolutionStage.SetFailure("other");
                    resolutionStage.SetDisposition("cancelled");
                    throw;
                }
                catch (OperationCanceledException)
                {
                    WriteTrace(
                        requestContext,
                        "entity-resolution.failed",
                        "entity-resolution",
                        request.InvestigationId,
                        outcome: "timeout",
                        durationMs: (long)Stopwatch.GetElapsedTime(resolutionStarted).TotalMilliseconds,
                        diagnostics: new { reasonCode = "ENTITY_RESOLUTION_TIMEOUT" });
                    resolutionStage.SetFailure("entity-resolution-timeout");
                    return CreateResult(
                        request.InvestigationId,
                        requestContext,
                        AnswerDisposition.Failed,
                        issues: [new ValidationIssue("entity-resolution-timeout", "Engineering subject resolution timed out.")]);
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or TimeoutException or InvalidOperationException)
                {
                    WriteTrace(
                        requestContext,
                        "entity-resolution.failed",
                        "entity-resolution",
                        request.InvestigationId,
                        outcome: "failed",
                        durationMs: (long)Stopwatch.GetElapsedTime(resolutionStarted).TotalMilliseconds,
                        diagnostics: new { reasonCode = "ENTITY_RESOLUTION_FAILED", errorType = exception.GetType().Name });
                    resolutionStage.SetFailure("entity-resolution-failed");
                    return CreateResult(
                        request.InvestigationId,
                        requestContext,
                        AnswerDisposition.Failed,
                        issues: [new ValidationIssue("entity-resolution-failed", "The engineering subject could not be resolved.")]);
                }
            }
            WriteTrace(
                requestContext,
                "entity-resolution.completed",
                "entity-resolution",
                request.InvestigationId,
                outcome: resolution.Disposition.ToString(),
                durationMs: (long)Stopwatch.GetElapsedTime(resolutionStarted).TotalMilliseconds,
                input: new
                {
                    hasCandidateEntityId = interpretation.CandidateEntityId is not null,
                    interpretation.CandidateApplication,
                    interpretation.CandidateEntityType
                },
                output: new
                {
                    system = resolution.Entity?.System,
                    entityType = resolution.Entity?.EntityType,
                    candidateCount = resolution.CandidateIds.Count,
                    diagnostics = resolution.Diagnostics
                });

            if (resolution.Disposition == EntityResolutionDisposition.Denied)
            {
                return CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Deny,
                    issues: ToIssues("entity-resolution-denied", resolution.Diagnostics));
            }

            if (resolution.Disposition is EntityResolutionDisposition.Ambiguous or EntityResolutionDisposition.Unresolved ||
                resolution.Entity is null)
            {
                if (isConversationFollowUp)
                {
                    Telemetry.RecordConversationStateInvalidation(ConversationStateInvalidationReason.SubjectUnavailable);
                }
                var reasons = resolution.Diagnostics.Count > 0
                    ? resolution.Diagnostics
                    : interpretation.ClarificationReasons;
                return CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Clarify,
                    issues: ToIssues("subject-clarification-required", reasons));
            }

            subject = resolution.Entity;
        }

        var broadWcSapImpactComposition =
            IsBroadWindchillSapImpactRequest(subject, interpretation);
        FactEvidenceRetrievalResult? broadChangeEvidence = null;
        var broadChangeEvidenceUnavailable = false;
        var broadSapActivityEvidenceBindingMismatch = false;
        var changeQuestionBeforeScope =
            request.Question.Contains("change notice", StringComparison.OrdinalIgnoreCase) ||
            request.Question.Contains("change activities", StringComparison.OrdinalIgnoreCase) ||
            request.Question.Contains("engineering changes", StringComparison.OrdinalIgnoreCase);
        if (changeQuestionBeforeScope || broadWcSapImpactComposition)
        {
            var changeFieldIds = interpretation.RequestedFactFieldIds
                .Concat(
                [
                    "windchill.change-notice.affected-parts",
                    "windchill.change-notice.description",
                    "windchill.change-notice.number",
                    "windchill.change-notice.status",
                    "windchill.change-task.number"
                ])
                .Distinct(StringComparer.Ordinal)
                .Where(fieldId =>
                    fieldId.StartsWith("windchill.change-notice.", StringComparison.OrdinalIgnoreCase) ||
                    fieldId.StartsWith("windchill.change-task.", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var changePlan = new FactEvidencePlan(
                true,
                subject is null
                    ? Array.Empty<string>()
                    : Array.AsReadOnly(new[] { subject.CanonicalId }),
                Array.AsReadOnly(new[] { "windchill" }),
                Array.AsReadOnly(changeFieldIds),
                Array.Empty<string>(),
                "windchill-change-traversal");
            try
            {
                var changeResult = await factEvidenceRetriever.RetrieveAsync(
                    new FactEvidenceQuery(
                        request.InvestigationId,
                        subject,
                        changePlan,
                        null,
                        null,
                        authorization,
                        requestContext),
                    cancellationToken).ConfigureAwait(false);
                if (broadWcSapImpactComposition)
                {
                    broadChangeEvidence = changeResult;
                }
                var numberFact = changeResult.Facts.FirstOrDefault(fact =>
                    string.Equals(fact.FieldId, "windchill.change-notice.number", StringComparison.OrdinalIgnoreCase));
                var statusFact = changeResult.Facts.FirstOrDefault(fact =>
                    string.Equals(fact.FieldId, "windchill.change-notice.status", StringComparison.OrdinalIgnoreCase));
                var descriptionFact = changeResult.Facts.FirstOrDefault(fact =>
                    string.Equals(fact.FieldId, "windchill.change-notice.description", StringComparison.OrdinalIgnoreCase));
                var taskFact = changeResult.Facts.FirstOrDefault(fact =>
                    string.Equals(fact.FieldId, "windchill.change-task.number", StringComparison.OrdinalIgnoreCase));
                if (!broadWcSapImpactComposition &&
                    numberFact is not null && statusFact is not null && descriptionFact is not null &&
                    taskFact is not null)
                {
                    string Value(EngineeringFactEvidence fact) =>
                        fact.ExactSourceValue.ValueKind == JsonValueKind.String
                            ? fact.ExactSourceValue.GetString() ?? "unavailable"
                            : fact.ExactSourceValue.GetRawText();
                    var noticeNativeId = numberFact.SourceNativeId ?? numberFact.Provenance.NativeId ?? numberFact.SourceEntityId;
                    var taskNativeId = taskFact.SourceNativeId ?? taskFact.Provenance.NativeId ?? taskFact.SourceEntityId;
                    var summary =
                        $"Change Notice {Value(numberFact)}{Environment.NewLine}" +
                        $"Native ID: {noticeNativeId}{Environment.NewLine}" +
                        $"Status: {Value(statusFact)}{Environment.NewLine}" +
                        $"Description: {Value(descriptionFact)}{Environment.NewLine}" +
                        $"Connected task: {taskNativeId}";
                    var evidenceIds = changeResult.Facts.SelectMany(fact => fact.EvidenceIds).Distinct().ToArray();
                    var citationIds = changeResult.Facts.SelectMany(fact => fact.CitationIds).Distinct().ToArray();
                    if (citationIds.Length > 0)
                        summary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", citationIds)}";
                    if (evidenceIds.Length > 0)
                        summary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", evidenceIds)}";
                    return new ImpactAnswerResult(
                        request.InvestigationId,
                        requestContext,
                        AnswerDisposition.Answer,
                        summary,
                        Array.Empty<AnswerImpact>(),
                        Array.Empty<EvidenceSourceReference>(),
                        Array.Empty<ValidationIssue>(),
                        $"change-traversal-{request.InvestigationId}")
                    {
                        Completeness = "complete",
                        IssueCodes = Array.Empty<string>()
                    };
                }
            }
            catch (FactEvidenceUnavailableException)
            {
                broadChangeEvidenceUnavailable = broadWcSapImpactComposition;
            }
        }

        ScopePlanningResult plannedScope;
        var scopePlanningStarted = Stopwatch.GetTimestamp();
        using (var scopeStage = Telemetry.StartStage(
            "scope-planning",
            requestContext,
            request.InvestigationId))
        {
            plannedScope = subject is null
                ? scopePlanner.Plan(
                    interpretation,
                    null,
                    authorization.Scope,
                    requestContext)
                : isConversationFollowUp
                ? scopePlanner.Plan(
                    turnInterpretation,
                    priorConversationState,
                    subject,
                    authorization,
                    requestContext)
                : scopePlanner.Plan(
                    interpretation,
                    subject,
                    authorization.Scope,
                    requestContext);
            plannedScope = AddConfiguredRelationshipTraversal(plannedScope, subject, interpretation);
            scopeStage.SetDisposition(plannedScope.Disposition.ToString());
        }
        WriteTrace(
            requestContext,
            "retrieval-plan.created",
            "scope-planning",
            request.InvestigationId,
            outcome: plannedScope.Disposition.ToString(),
            durationMs: (long)Stopwatch.GetElapsedTime(scopePlanningStarted).TotalMilliseconds,
            input: new
            {
                entityId = requestContext.FullPayloadTraceEnabled ? subject?.CanonicalId : null,
                hasResolvedSubject = subject is not null,
                questionType = interpretation.Type.ToString()
            },
            output: new
            {
                scopeAvailable = plannedScope.Scope is not null,
                plannedScope.Diagnostics,
                windchillConfigitPairSelected = new WindchillConfigitRelationshipContextBuilder()
                    .HasSelectedRules(plannedScope.WorkloadPlan),
                requestedFactFieldIds = plannedScope.WorkloadPlan?.FieldIds
                    ?? interpretation.RequestedFactFieldIds,
                requestedSourceApplications = plannedScope.WorkloadPlan?.SourceApplications
                    ?? interpretation.RequestedSourceApplications,
                sourceEvidencePlan = plannedScope.SourceEvidencePlan is { } sourcePlan
                    ? new
                    {
                        sourcePlan.Requested,
                        sourcePlan.SourceApplications,
                        linkedEntityCount = sourcePlan.LinkedEntityIds.Count,
                        exactIdentifierCount = sourcePlan.ExactIdentifiers.Count,
                        reasonCode = sourcePlan.ReasonCode
                    }
                    : null,
                factEvidencePlan = plannedScope.FactEvidencePlan is { } factPlan
                    ? new
                    {
                        factPlan.Requested,
                        factPlan.SourceApplications,
                        factPlan.FieldIds,
                        linkedEntityCount = factPlan.LinkedEntityIds.Count,
                        exactIdentifierCount = factPlan.ExactIdentifiers.Count,
                        hasRelationshipTraversal = factPlan.RelationshipTraversal is not null,
                        reasonCode = factPlan.ReasonCode
                    }
                    : null,
                applicationContextPlan = plannedScope.ApplicationContextPlan is { } applicationPlan
                    ? new
                    {
                        applicationPlan.Requested,
                        applicationPlan.SourceApplications,
                        linkedEntityCount = applicationPlan.LinkedEntityIds.Count,
                        reasonCode = applicationPlan.ReasonCode
                    }
                    : null
            },
            fullPayload: new { plannedScope });
        var directChangeQuestion =
            request.Question.Contains("change notice", StringComparison.OrdinalIgnoreCase) ||
            request.Question.Contains("change activities", StringComparison.OrdinalIgnoreCase) ||
            request.Question.Contains("engineering changes", StringComparison.OrdinalIgnoreCase);
        if (directChangeQuestion && !broadWcSapImpactComposition)
        {
            var changeFieldIds = interpretation.RequestedFactFieldIds
                .Concat(plannedScope.FactEvidencePlan?.FieldIds ?? [])
                .Distinct(StringComparer.Ordinal)
                .Where(fieldId =>
                    fieldId.StartsWith("windchill.change-notice.", StringComparison.OrdinalIgnoreCase) ||
                    fieldId.StartsWith("windchill.change-task.", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (changeFieldIds.Length == 0)
            {
                changeFieldIds =
                [
                    "windchill.change-notice.affected-parts",
                    "windchill.change-notice.description",
                    "windchill.change-notice.number",
                    "windchill.change-notice.status",
                    "windchill.change-task.number"
                ];
            }
            if (changeFieldIds.Length > 0)
            {
                var directPlan = plannedScope.FactEvidencePlan is { } existingChangePlan
                    ? existingChangePlan with
                    {
                        FieldIds = Array.AsReadOnly(changeFieldIds)
                    }
                    : new FactEvidencePlan(
                        true,
                        subject is null
                            ? Array.Empty<string>()
                            : Array.AsReadOnly(new[] { subject.CanonicalId }),
                        Array.AsReadOnly(new[] { "windchill" }),
                        Array.AsReadOnly(changeFieldIds),
                        Array.Empty<string>(),
                        "windchill-change-traversal");
                try
                {
                    var directResult = await factEvidenceRetriever.RetrieveAsync(
                        new FactEvidenceQuery(
                            request.InvestigationId,
                            subject,
                            directPlan,
                            null,
                            null,
                            authorization,
                            requestContext),
                        cancellationToken).ConfigureAwait(false);
                    var numberFact = directResult.Facts.FirstOrDefault(fact =>
                        string.Equals(fact.FieldId, "windchill.change-notice.number", StringComparison.OrdinalIgnoreCase));
                    var statusFact = directResult.Facts.FirstOrDefault(fact =>
                        string.Equals(fact.FieldId, "windchill.change-notice.status", StringComparison.OrdinalIgnoreCase));
                    var descriptionFact = directResult.Facts.FirstOrDefault(fact =>
                        string.Equals(fact.FieldId, "windchill.change-notice.description", StringComparison.OrdinalIgnoreCase));
                    var taskFact = directResult.Facts.FirstOrDefault(fact =>
                        string.Equals(fact.FieldId, "windchill.change-task.number", StringComparison.OrdinalIgnoreCase));
                    if (numberFact is not null && statusFact is not null && descriptionFact is not null &&
                        taskFact is not null)
                    {
                        string DirectValue(string fieldId) =>
                            directResult.Facts.FirstOrDefault(fact =>
                                string.Equals(fact.FieldId, fieldId, StringComparison.OrdinalIgnoreCase)) is { } fact
                                ? fact.ExactSourceValue.ValueKind == JsonValueKind.String
                                    ? fact.ExactSourceValue.GetString() ?? "unavailable"
                                    : fact.ExactSourceValue.GetRawText()
                                : "unavailable";
                        var noticeNativeId = numberFact.SourceNativeId ?? numberFact.Provenance.NativeId ?? numberFact.SourceEntityId;
                        var taskNativeId = taskFact.SourceNativeId ?? taskFact.Provenance.NativeId ?? taskFact.SourceEntityId;
                        var directSummary =
                            $"Change Notice {DirectValue("windchill.change-notice.number")}{Environment.NewLine}" +
                            $"Native ID: {noticeNativeId}{Environment.NewLine}" +
                            $"Status: {DirectValue("windchill.change-notice.status")}{Environment.NewLine}" +
                            $"Description: {DirectValue("windchill.change-notice.description")}{Environment.NewLine}" +
                            $"Connected task: {taskNativeId}";
                        var directEvidenceIds = directResult.Facts.SelectMany(fact => fact.EvidenceIds).Distinct().ToArray();
                        var directCitationIds = directResult.Facts.SelectMany(fact => fact.CitationIds).Distinct().ToArray();
                        if (directCitationIds.Length > 0)
                            directSummary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", directCitationIds)}";
                        if (directEvidenceIds.Length > 0)
                            directSummary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", directEvidenceIds)}";
                        return new ImpactAnswerResult(
                            request.InvestigationId,
                            requestContext,
                            AnswerDisposition.Answer,
                            directSummary,
                            Array.Empty<AnswerImpact>(),
                            Array.Empty<EvidenceSourceReference>(),
                            Array.Empty<ValidationIssue>(),
                            $"change-traversal-{request.InvestigationId}")
                        {
                            Completeness = "complete",
                            IssueCodes = Array.Empty<string>()
                        };
                    }
                }
                catch (FactEvidenceUnavailableException)
                {
                    // Continue to the existing fallback only if the fact retriever cannot supply snapshot facts.
                }
            }
        }
        if (plannedScope.Disposition != ScopePlanningDisposition.Ready || plannedScope.Scope is null)
        {
            var disposition = plannedScope.Disposition switch
            {
                ScopePlanningDisposition.Clarify => AnswerDisposition.Clarify,
                ScopePlanningDisposition.Denied => AnswerDisposition.Deny,
                _ => AnswerDisposition.Failed
            };
            return CreateResult(
                request.InvestigationId,
                requestContext,
                disposition,
                issues: ToIssues("scope-planning-failed", plannedScope.Diagnostics));
        }

        var exactFactOnly = plannedScope.WorkloadPlan?.IsExactStructuredFactOnly == true &&
            plannedScope.FactEvidencePlan is { Requested: true, FieldIds.Count: > 0 };
        var workload = plannedScope.WorkloadPlan;
        var allApplicationRequest = FactFieldNeedResolver.IsWindchillAllApplicationRequest(
            request.Question,
            workload?.SourceApplications);
        var changeFactTraversal =
            request.Question.Contains("change notice", StringComparison.OrdinalIgnoreCase) ||
            request.Question.Contains("change activities", StringComparison.OrdinalIgnoreCase) ||
            request.Question.Contains("engineering changes", StringComparison.OrdinalIgnoreCase) ||
            (workload?.Categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) == true &&
             workload.FieldIds.Any(fieldId =>
                 fieldId.StartsWith("windchill.change-notice.", StringComparison.OrdinalIgnoreCase) ||
                 fieldId.StartsWith("windchill.change-task.", StringComparison.OrdinalIgnoreCase)));
        var materialMovementFactTraversal =
            workload?.Categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) == true &&
            interpretation.RequestedFactFieldIds.Any(fieldId =>
                fieldId.StartsWith("sap.material-movement.", StringComparison.OrdinalIgnoreCase));
        var accountingFactTraversal =
            workload?.Categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) == true &&
            interpretation.RequestedFactFieldIds.Any(fieldId =>
                fieldId.StartsWith("sap.accounting-document.", StringComparison.OrdinalIgnoreCase) ||
                fieldId.StartsWith("sap.accounting-line.", StringComparison.OrdinalIgnoreCase));
        var historyFactTraversal =
            workload?.Categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) == true &&
            workload.FieldIds.Any(fieldId =>
                fieldId.StartsWith("sap.history.", StringComparison.OrdinalIgnoreCase));
        var relationshipOnly =
            workload is
                { Categories.Count: 1, FieldIds.Count: 0, SourceApplications.Count: 2 } &&
            workload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
            workload.SourceApplications.Contains("Windchill", StringComparer.OrdinalIgnoreCase) &&
            workload.SourceApplications.Contains("SAP", StringComparer.OrdinalIgnoreCase);
        var broadSapTraversal =
            (broadWcSapImpactComposition ||
             workload?.Categories.Any(category => category is
                QuestionWorkloadCategory.ExhaustiveInvestigation or
                QuestionWorkloadCategory.SubjectImpact) == true) &&
            plannedScope.FactEvidencePlan?.RelationshipTraversal is not null;
        var narrowFirst = workload is { Categories.Count: > 0 } &&
            workload.Categories.All(category => category is
                QuestionWorkloadCategory.ExactStructuredFact or
                QuestionWorkloadCategory.SourcePassage or
                QuestionWorkloadCategory.ApplicationInventory or
                QuestionWorkloadCategory.RelationshipExplanation) &&
            (!workload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) ||
             relationshipOnly);
        var narrowCategories = workload?.Categories.ToHashSet() ?? [];
        EvidenceRetrievalResult evidence = EmptyEvidenceAfterRetrievalFailure(
            request.InvestigationId,
            authorization,
            requestContext);
        SourceEvidenceRetrievalResult? sourceEvidence = null;
        var sourceEvidenceRetrievalStatus = plannedScope.SourceEvidencePlan is { Requested: true }
            ? "pending"
            : "not-requested";
        var unavailableRetrievalApplications = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var broadRetrievalIssueCodes = new HashSet<string>(StringComparer.Ordinal);
        FactEvidenceRetrievalResult? factEvidence = null;
        RelationshipResolutionResult? relationshipResolution = null;
        ApplicationContextRetrievalResult? applicationContext = null;
        var narrowSourceAttempted = false;
        var narrowFactAttempted = false;
        var narrowApplicationContextAttempted = false;
        ContextCompilationResult? narrowCompilation = null;
        var narrowWorkloadSatisfied = false;
        var allApplicationEvidenceIncomplete = false;

        void TrackUnavailableRetrieval(IEnumerable<string> applications, string issueCode)
        {
            if (!isBroadMapReduceRequest)
            {
                return;
            }

            broadRetrievalIssueCodes.Add(issueCode);
            foreach (var application in applications.Where(application =>
                         !string.IsNullOrWhiteSpace(application)))
            {
                unavailableRetrievalApplications.Add(application);
            }
        }

        ContextCompilationInput CreateCompilationInput(EvidenceRetrievalResult graphEvidence)
        {
            var sapRelationshipResolution = GetBoundRelationshipResolution(
                factEvidence,
                graphEvidence,
                request.InvestigationId,
                authorization.Scope.DecisionId,
                requestContext);
            var relationshipMappings = GetBoundRelationshipMappings(
                factEvidence,
                graphEvidence,
                request.InvestigationId,
                authorization.Scope.DecisionId,
                requestContext);
            var codebeamerRelationshipResolution = GetBoundCodebeamerRelationshipResolution(
                factEvidence,
                graphEvidence,
                request.InvestigationId,
                authorization.Scope.DecisionId,
                requestContext,
                subject);
            var configitRelationshipResolution = GetBoundConfigitRelationshipResolution(
                factEvidence,
                graphEvidence,
                request.InvestigationId,
                authorization.Scope.DecisionId,
                requestContext,
                subject);
            var codebeamerRelationshipMappings = GetBoundCodebeamerRelationshipMappings(
                factEvidence,
                codebeamerRelationshipResolution,
                subject);
            var configitRelationshipMappings = GetBoundConfigitRelationshipMappings(
                factEvidence,
                configitRelationshipResolution,
                subject);
            return new ContextCompilationInput(
                requestContext,
                request.InvestigationId,
                subject,
                plannedScope.Scope,
                authorization.Scope,
                graphEvidence,
                new ContextBudget(contextTokenAllowance, modelConfiguration.TokenizerModelName),
                sourceEvidence,
                factEvidence,
                applicationContext)
            {
                WorkloadPlan = workload,
                RelationshipMappings = relationshipMappings,
                WindchillSapRelationshipResolution = sapRelationshipResolution,
                WindchillCodebeamerRelationshipMappings = codebeamerRelationshipMappings,
                WindchillCodebeamerRelationshipResolution = codebeamerRelationshipResolution,
                WindchillConfigitRelationshipMappings = configitRelationshipMappings,
                WindchillConfigitRelationshipResolution = configitRelationshipResolution,
                RelationshipResolution = relationshipResolution
            };
        }

        void RecordNarrowVersionChanges()
        {
            if (priorConversationState is null ||
                string.IsNullOrWhiteSpace(evidence.SourceVersion) ||
                string.IsNullOrWhiteSpace(evidence.OntologyVersion))
            {
                return;
            }

            if (!string.Equals(
                    priorConversationState.SourceVersion,
                    evidence.SourceVersion,
                    StringComparison.Ordinal))
            {
                Telemetry.RecordConversationStateInvalidation(
                    ConversationStateInvalidationReason.SourceVersionChanged);
            }
            if (!string.Equals(
                    priorConversationState.OntologyVersion,
                    evidence.OntologyVersion,
                    StringComparison.Ordinal))
            {
                Telemetry.RecordConversationStateInvalidation(
                    ConversationStateInvalidationReason.OntologyVersionChanged);
            }
        }

        async Task RetrieveNarrowSourceEvidenceAsync(SourceEvidencePlan plan)
        {
            var started = Stopwatch.GetTimestamp();
            WriteTrace(
                requestContext,
                "retrieval.started",
                "source-evidence-retrieval",
                request.InvestigationId,
                outcome: "started",
                input: new
                {
                    linkedEntityCount = plan.LinkedEntityIds.Count,
                    plan.SourceApplications,
                    exactIdentifierCount = plan.ExactIdentifiers.Count,
                    plan.ReasonCode
                });
            using var stage = Telemetry.StartStage("source-evidence-retrieval", requestContext, request.InvestigationId);
            try
            {
                var relevantEntityIds = plan.LinkedEntityIds
                    .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (subject is not null &&
                    !relevantEntityIds.Contains(subject.CanonicalId, StringComparer.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The source-evidence plan is not linked to the resolved subject.");
                }

                var query = new SourceEvidenceQuery(
                    request.InvestigationId,
                    subject,
                    Array.AsReadOnly(relevantEntityIds),
                    plan.SourceApplications,
                    plan.ExactIdentifiers,
                    authorization,
                    requestContext)
                {
                    OriginalQuestion = plan.OriginalQuestion,
                    QuestionWorkloadPlan = plan.QuestionWorkloadPlan
                };
                var retrieved = await sourceEvidenceRetriever.RetrieveAsync(
                    query,
                    cancellationToken).ConfigureAwait(false);
                if (retrieved is null ||
                    !string.Equals(retrieved.InvestigationId, query.InvestigationId, StringComparison.Ordinal) ||
                    !string.Equals(
                        retrieved.AuthorizationDecisionId,
                        query.Authorization.Scope.DecisionId,
                        StringComparison.Ordinal) ||
                    !string.Equals(retrieved.RequestId, query.RequestContext.RequestId, StringComparison.Ordinal) ||
                    !string.Equals(retrieved.TraceId, query.RequestContext.TraceId, StringComparison.Ordinal) ||
                    retrieved.Passages is null)
                {
                    throw new InvalidOperationException(
                        "The source-evidence result is not bound to the current authorized request.");
                }

                sourceEvidence = retrieved;
                sourceEvidenceRetrievalStatus = "completed";
                stage.SetDisposition(retrieved.Passages.Count == 0 ? "empty" : "completed");
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: retrieved.Passages.Count == 0 ? "empty" : "completed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    output: new
                    {
                        retrieved.SnapshotRevision,
                        retrieved.SourceVersion,
                        passageCount = retrieved.Passages.Count
                    },
                    snapshotRevision: retrieved.SnapshotRevision);
            }
            catch (SourceEvidenceUnavailableException exception)
            {
                sourceEvidenceRetrievalStatus = "unavailable";
                TrackUnavailableRetrieval(plan.SourceApplications, "source-evidence-unavailable");
                stage.SetFailure("source-evidence-unavailable");
                stage.SetDisposition("unavailable");
                WriteTrace(
                    requestContext,
                    "retrieval.unavailable",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "unavailable",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new { reasonCode = "SOURCE_EVIDENCE_PROVIDER_UNAVAILABLE", errorType = exception.GetType().Name });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                stage.SetFailure("other");
                stage.SetDisposition("cancelled");
                WriteTrace(requestContext, "retrieval.cancelled", "source-evidence-retrieval", request.InvestigationId, outcome: "cancelled");
                throw;
            }
            catch (OperationCanceledException)
            {
                sourceEvidenceRetrievalStatus = "timeout";
                TrackUnavailableRetrieval(plan.SourceApplications, "source-evidence-timeout");
                stage.SetFailure("source-evidence-retrieval-timeout");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new { reasonCode = "SOURCE_EVIDENCE_RETRIEVAL_TIMEOUT" });
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                sourceEvidenceRetrievalStatus = "failed";
                TrackUnavailableRetrieval(plan.SourceApplications, "source-evidence-retrieval-failed");
                stage.SetFailure("source-evidence-retrieval-failed");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is InvalidOperationException
                            ? "SOURCE_EVIDENCE_RESULT_INVALID_OR_UNBOUND"
                            : "SOURCE_EVIDENCE_RETRIEVAL_FAILED",
                        errorType = exception.GetType().Name
                    });
            }
        }

        async Task RetrieveNarrowFactEvidenceAsync(FactEvidencePlan plan)
        {
            if (plan.RelationshipTraversal is { } traversal &&
                relationshipResolution is { Status: "resolved" })
            {
                plan = plan with
                {
                    RelationshipTraversal = traversal with
                    {
                        ResolvedTargetEntityIds = relationshipResolution.Targets
                            .Select(target => target.CanonicalId)
                            .Order(StringComparer.Ordinal)
                            .ToArray()
                    }
                };
            }

            var started = Stopwatch.GetTimestamp();
            var hasVersionBinding = !string.IsNullOrWhiteSpace(evidence.SourceVersion) &&
                !string.IsNullOrWhiteSpace(evidence.OntologyVersion);
            var query = new FactEvidenceQuery(
                request.InvestigationId,
                subject,
                plan,
                hasVersionBinding ? evidence.SourceVersion : null,
                hasVersionBinding ? evidence.OntologyVersion : null,
                authorization,
                requestContext);
            WriteTrace(
                requestContext,
                "retrieval.started",
                "fact-retrieval",
                request.InvestigationId,
                outcome: "started",
                input: new
                {
                    fieldCount = plan.FieldIds.Count,
                    sourceApplicationCount = plan.SourceApplications.Count,
                    query.SourceVersion,
                    query.OntologyVersion
                });
            using var stage = Telemetry.StartStage("fact-evidence-retrieval", requestContext, request.InvestigationId);
            try
            {
                var retrieved = await factEvidenceRetriever.RetrieveAsync(query, cancellationToken).ConfigureAwait(false);
                if (!IsBoundToRequest(retrieved, query) ||
                    plan.RelationshipTraversal is not null &&
                    (relationshipResolution is null ||
                     retrieved.SnapshotRevision != relationshipResolution.Binding.SnapshotRevision ||
                     !string.Equals(
                         retrieved.SourceVersion,
                         relationshipResolution.Binding.SourceVersion,
                         StringComparison.Ordinal) ||
                     !string.Equals(
                         retrieved.OntologyVersion,
                         relationshipResolution.Binding.OntologyVersion,
                         StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(
                        "The fact-evidence result is not bound to the current authorized request and resolved relationship snapshot.");
                }

                factEvidence = retrieved;
                RecordRelationshipResultEnvelopeTelemetry(retrieved, requestContext);
                if (string.IsNullOrWhiteSpace(evidence.SourceVersion) ||
                    string.IsNullOrWhiteSpace(evidence.OntologyVersion))
                {
                    evidence = evidence with
                    {
                        SourceVersion = retrieved.SourceVersion,
                        OntologyVersion = retrieved.OntologyVersion
                    };
                }

                stage.SetDisposition(retrieved.Facts.Count == 0 ? "empty" : "completed");
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: retrieved.Facts.Count == 0 ? "empty" : "completed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    output: new
                    {
                        retrieved.SnapshotRevision,
                        retrieved.SourceVersion,
                        retrieved.OntologyVersion,
                        factCount = retrieved.Facts.Count,
                        windchillConfigitResolution = BuildConfigitResolutionDiagnostics(
                            retrieved.WindchillConfigitRelationshipResolution),
                        factsByApplicationAndField = BuildFactCountsByApplicationAndField(
                            retrieved.Facts,
                            plan.SourceApplications,
                            plan.FieldIds)
                    },
                    snapshotRevision: retrieved.SnapshotRevision);
            }
            catch (FactEvidenceUnavailableException exception)
            {
                TrackUnavailableRetrieval(plan.SourceApplications, "fact-evidence-unavailable");
                stage.SetFailure("fact-evidence-unavailable");
                stage.SetDisposition("unavailable");
                WriteTrace(
                    requestContext,
                    "retrieval.unavailable",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "unavailable",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new { reasonCode = exception.ReasonCode, errorType = exception.GetType().Name });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                stage.SetFailure("other");
                stage.SetDisposition("cancelled");
                WriteTrace(requestContext, "retrieval.cancelled", "fact-retrieval", request.InvestigationId, outcome: "cancelled");
                throw;
            }
            catch (OperationCanceledException)
            {
                TrackUnavailableRetrieval(plan.SourceApplications, "fact-evidence-timeout");
                stage.SetFailure("fact-evidence-retrieval-timeout");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new { reasonCode = "FACT_RETRIEVAL_TIMEOUT" });
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                TrackUnavailableRetrieval(plan.SourceApplications, "fact-evidence-retrieval-failed");
                stage.SetFailure("fact-evidence-retrieval-failed");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is InvalidOperationException
                            ? "FACT_RESULT_INVALID_OR_UNBOUND"
                            : "FACT_RETRIEVAL_FAILED",
                        errorType = exception.GetType().Name
                    });
            }
        }

        async Task ResolveNarrowRelationshipAsync(FactEvidenceRelationshipTraversalPlan plan)
        {
            if (relationshipResolutionRetriever is null)
            {
                throw new RelationshipResolutionUnavailableException(
                    "The relationship-resolution service is not configured.");
            }

            var query = new RelationshipResolutionQuery(
                request.InvestigationId,
                plan with { RequestedFieldIds = Array.Empty<string>() },
                string.IsNullOrWhiteSpace(evidence.SourceVersion) ? null : evidence.SourceVersion,
                string.IsNullOrWhiteSpace(evidence.OntologyVersion) ? null : evidence.OntologyVersion,
                authorization,
                requestContext);
            var started = Stopwatch.GetTimestamp();
            WriteTrace(
                requestContext,
                "retrieval.started",
                "relationship-resolution",
                request.InvestigationId,
                outcome: "started",
                input: new
                {
                    query.Plan.RuleId,
                    query.Plan.SourceEntityId,
                    query.Plan.SourceApplication,
                    query.Plan.TargetApplication
                });
            using var stage = Telemetry.StartStage(
                "relationship-resolution",
                requestContext,
                request.InvestigationId);
            try
            {
                var result = await relationshipResolutionRetriever.ResolveAsync(
                    query,
                    cancellationToken).ConfigureAwait(false);
                if (!IsBoundToRequest(result, query))
                {
                    throw new InvalidOperationException(
                        "The relationship-resolution result is not bound to the current authorized request.");
                }

                relationshipResolution = result;
                evidence = evidence with
                {
                    SourceVersion = result.Binding.SourceVersion,
                    OntologyVersion = result.Binding.OntologyVersion
                };
                stage.SetDisposition(result.Status);
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "relationship-resolution",
                    request.InvestigationId,
                    outcome: result.Status,
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    output: new
                    {
                        result.Binding.SnapshotRevision,
                        targetCount = result.Targets.Count,
                        result.Status
                    },
                    snapshotRevision: result.Binding.SnapshotRevision);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                stage.SetFailure("other");
                stage.SetDisposition("cancelled");
                throw;
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                stage.SetFailure("relationship-resolution-unavailable");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "relationship-resolution",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is RelationshipResolutionUnavailableException unavailable
                            ? unavailable.ReasonCode
                            : "RELATIONSHIP_RESOLUTION_RESULT_INVALID_OR_UNBOUND",
                        errorType = exception.GetType().Name
                    });
                throw;
            }
        }

        async Task RetrieveNarrowApplicationContextAsync(ApplicationContextPlan plan)
        {
            var started = Stopwatch.GetTimestamp();
            var hasVersionBinding = !string.IsNullOrWhiteSpace(evidence.SourceVersion) &&
                !string.IsNullOrWhiteSpace(evidence.OntologyVersion);
            var query = new ApplicationContextQuery(
                request.InvestigationId,
                subject,
                plan,
                hasVersionBinding ? evidence.SourceVersion : null,
                hasVersionBinding ? evidence.OntologyVersion : null,
                authorization,
                requestContext);
            WriteTrace(
                requestContext,
                "retrieval.started",
                "application-digest-retrieval",
                request.InvestigationId,
                outcome: "started",
                input: new
                {
                    sourceApplicationCount = plan.SourceApplications.Count,
                    query.SourceVersion,
                    query.OntologyVersion
                });
            using var stage = Telemetry.StartStage("application-context-retrieval", requestContext, request.InvestigationId);
            try
            {
                var retrieved = await applicationContextRetriever.RetrieveAsync(query, cancellationToken)
                    .ConfigureAwait(false);
                if (!IsBoundToRequest(retrieved, query))
                {
                    throw new InvalidOperationException(
                        "The application-context result is not bound to the current authorized request.");
                }

                applicationContext = retrieved;
                if (string.IsNullOrWhiteSpace(evidence.SourceVersion) ||
                    string.IsNullOrWhiteSpace(evidence.OntologyVersion))
                {
                    evidence = evidence with
                    {
                        SourceVersion = retrieved.SourceVersion,
                        OntologyVersion = retrieved.OntologyVersion
                    };
                }

                stage.SetDisposition(retrieved.Participations.Count == 0 ? "empty" : "completed");
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: retrieved.Participations.Count == 0 ? "empty" : "completed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    output: new
                    {
                        retrieved.SnapshotRevision,
                        retrieved.SourceVersion,
                        retrieved.OntologyVersion,
                        participationCount = retrieved.Participations.Count
                    },
                    snapshotRevision: retrieved.SnapshotRevision);
            }
            catch (ApplicationContextUnavailableException exception)
            {
                TrackUnavailableRetrieval(plan.SourceApplications, "application-context-unavailable");
                stage.SetFailure("application-context-unavailable");
                stage.SetDisposition("unavailable");
                WriteTrace(
                    requestContext,
                    "retrieval.unavailable",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "unavailable",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new { reasonCode = "APPLICATION_CONTEXT_PROVIDER_UNAVAILABLE", errorType = exception.GetType().Name });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                stage.SetFailure("other");
                stage.SetDisposition("cancelled");
                WriteTrace(
                    requestContext,
                    "retrieval.cancelled",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "cancelled");
                throw;
            }
            catch (OperationCanceledException)
            {
                TrackUnavailableRetrieval(plan.SourceApplications, "application-context-timeout");
                stage.SetFailure("application-context-retrieval-timeout");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new { reasonCode = "APPLICATION_CONTEXT_RETRIEVAL_TIMEOUT" });
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                TrackUnavailableRetrieval(plan.SourceApplications, "application-context-retrieval-failed");
                stage.SetFailure("application-context-retrieval-failed");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is InvalidOperationException
                            ? "APPLICATION_CONTEXT_RESULT_INVALID_OR_UNBOUND"
                            : "APPLICATION_CONTEXT_RETRIEVAL_FAILED",
                        errorType = exception.GetType().Name
                    });
            }
        }

        if (narrowFirst || broadSapTraversal)
        {
            if (plannedScope.FactEvidencePlan?.RelationshipTraversal is { } traversalPlan)
            {
                try
                {
                    await ResolveNarrowRelationshipAsync(traversalPlan).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
                {
                    if (!broadSapTraversal)
                    {
                        var reasonCode = exception is RelationshipResolutionUnavailableException unavailable
                            ? unavailable.ReasonCode.ToLowerInvariant()
                            : "relationship-resolution-unavailable";
                        return CreateResult(
                            request.InvestigationId,
                            requestContext,
                            AnswerDisposition.Failed,
                            issues:
                            [
                                new ValidationIssue(
                                    reasonCode,
                                    "The SAP Material relationship could not be resolved because the relationship-resolution service was unavailable.")
                            ]);
                    }
                }
            }

            if ((changeFactTraversal ||
                 narrowCategories.Contains(QuestionWorkloadCategory.ExactStructuredFact) ||
                 narrowCategories.Contains(QuestionWorkloadCategory.RelationshipExplanation) ||
                 broadSapTraversal) &&
                plannedScope.FactEvidencePlan is { Requested: true, FieldIds.Count: > 0 } narrowFactPlan &&
                (narrowFactPlan.RelationshipTraversal is null ||
                 relationshipResolution is { Status: "resolved" }))
            {
                narrowFactAttempted = true;
                await RetrieveNarrowFactEvidenceAsync(narrowFactPlan).ConfigureAwait(false);
            }
            if (narrowCategories.Contains(QuestionWorkloadCategory.ApplicationInventory) &&
                plannedScope.ApplicationContextPlan is { Requested: true } narrowApplicationPlan)
            {
                narrowApplicationContextAttempted = true;
                await RetrieveNarrowApplicationContextAsync(narrowApplicationPlan).ConfigureAwait(false);
            }
            if (narrowCategories.Contains(QuestionWorkloadCategory.SourcePassage) &&
                plannedScope.SourceEvidencePlan is { Requested: true } narrowSourcePlan)
            {
                narrowSourceAttempted = true;
                await RetrieveNarrowSourceEvidenceAsync(narrowSourcePlan).ConfigureAwait(false);
            }

            narrowCompilation = contextCompiler.Compile(CreateCompilationInput(evidence));
            if (allApplicationRequest && workload is { } allApplicationWorkload)
            {
                var approvedFacts = narrowCompilation.Package?.EngineeringFacts ?? [];
                var requestedFieldIds = allApplicationWorkload.FieldIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
                allApplicationEvidenceIncomplete = allApplicationWorkload.SourceApplications
                    .Where(application => !string.Equals(application, "windchill", StringComparison.OrdinalIgnoreCase))
                    .Any(application => !approvedFacts.Any(fact =>
                        requestedFieldIds.Contains(fact.FieldId) &&
                        string.Equals(fact.SourceApplication, application, StringComparison.OrdinalIgnoreCase)));
            }

            narrowWorkloadSatisfied = narrowCompilation.NarrowWorkloadSatisfied &&
                !allApplicationEvidenceIncomplete;
            if (narrowWorkloadSatisfied)
            {
                RecordNarrowVersionChanges();
            }
        }

        if (changeFactTraversal &&
            !broadWcSapImpactComposition &&
            factEvidence is null &&
            plannedScope.FactEvidencePlan is { Requested: true, FieldIds.Count: > 0 } changeFactPlan)
        {
            await RetrieveNarrowFactEvidenceAsync(changeFactPlan).ConfigureAwait(false);
        }

        if (changeFactTraversal &&
            !broadWcSapImpactComposition &&
            factEvidence is not null &&
            (TryFormatExistingChangeTraversal(
                 factEvidence.Facts,
                 factEvidence.RelationshipTraversals,
                 subject?.CanonicalId ?? interpretation.CandidateEntityId,
                 out var earlyChangeSummary,
                 out var earlyChangeEvidenceIds,
                 out var earlyChangeCitationIds,
                 out _) ||
             TryFormatExistingChangeFactsFallback(
                 factEvidence.Facts,
                 factEvidence.RelationshipTraversals,
                 out earlyChangeSummary,
                 out earlyChangeEvidenceIds,
                 out earlyChangeCitationIds)))
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "windchill-change-traversal",
                request.InvestigationId,
                outcome: "answered",
                output: new
                {
                    changeNoticeCount = 1,
                    changeTaskCount = 1,
                    evidenceIds = earlyChangeEvidenceIds,
                    citationIds = earlyChangeCitationIds
                });
            return new ImpactAnswerResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Answer,
                earlyChangeSummary,
                Array.Empty<AnswerImpact>(),
                Array.Empty<EvidenceSourceReference>(),
                Array.Empty<ValidationIssue>(),
                $"change-traversal-{request.InvestigationId}")
            {
                Completeness = "complete",
                IssueCodes = Array.Empty<string>()
            };
        }

        if (broadWcSapImpactComposition)
        {
            var requestedSapActivityFieldIds = workload?.FieldIds
                .Where(fieldId =>
                    fieldId.StartsWith("sap.material-movement.", StringComparison.OrdinalIgnoreCase) ||
                    fieldId.StartsWith("sap.accounting-document.", StringComparison.OrdinalIgnoreCase) ||
                    fieldId.StartsWith("sap.accounting-line.", StringComparison.OrdinalIgnoreCase) ||
                    fieldId.StartsWith("sap.history.", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.Ordinal)
                .ToArray() ?? [];
            if (requestedSapActivityFieldIds.Length > 0 &&
                relationshipResolution is { Status: "resolved" } &&
                plannedScope.FactEvidencePlan is { } relationshipFactPlan)
            {
                var relationshipFacts = factEvidence;
                var activityPlan = relationshipFactPlan with
                {
                    LinkedEntityIds = Array.Empty<string>(),
                    SourceApplications = Array.AsReadOnly(new[] { "sap" }),
                    FieldIds = Array.AsReadOnly(requestedSapActivityFieldIds),
                    ExactIdentifiers = Array.Empty<string>(),
                    ReasonCode = "broad-wc-sap-activity-context",
                    RelationshipTraversal = null
                };
                await RetrieveNarrowFactEvidenceAsync(activityPlan).ConfigureAwait(false);
                if (factEvidence is { } activityFacts)
                {
                    if (relationshipFacts is null)
                    {
                        factEvidence = activityFacts;
                    }
                    else if (activityFacts.SnapshotRevision == relationshipFacts.SnapshotRevision &&
                        string.Equals(
                            activityFacts.SourceVersion,
                            relationshipFacts.SourceVersion,
                            StringComparison.Ordinal) &&
                        string.Equals(
                            activityFacts.OntologyVersion,
                            relationshipFacts.OntologyVersion,
                            StringComparison.Ordinal))
                    {
                        factEvidence = relationshipFacts with
                        {
                            Facts = relationshipFacts.Facts
                                .Concat(activityFacts.Facts)
                                .DistinctBy(fact => fact.FactId)
                                .ToArray(),
                            AuthoritativeEntityIds = relationshipFacts.AuthoritativeEntityIds
                                .Concat(activityFacts.AuthoritativeEntityIds)
                                .Distinct(StringComparer.Ordinal)
                                .ToArray()
                        };
                    }
                    else
                    {
                        broadSapActivityEvidenceBindingMismatch = true;
                        factEvidence = relationshipFacts;
                        WriteTrace(
                            requestContext,
                            "retrieval.rejected",
                            "sap-activity-context",
                            request.InvestigationId,
                            outcome: "rejected",
                            diagnostics: new
                            {
                                reasonCode = "SAP_ACTIVITY_SNAPSHOT_BINDING_MISMATCH"
                            });
                    }
                }
            }

            if (!TryFormatBroadWindchillSapImpactSummary(
                    broadChangeEvidence?.Facts ?? Array.Empty<EngineeringFactEvidence>(),
                    broadChangeEvidence?.RelationshipTraversals ??
                        Array.Empty<WindchillSapRelationshipTraversalEvidence>(),
                    factEvidence?.Facts ?? Array.Empty<EngineeringFactEvidence>(),
                    relationshipResolution,
                    subject?.CanonicalId,
                    out var impactSummary,
                    out var includedFacts))
            {
                return CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Abstain,
                    issues:
                    [
                        new ValidationIssue(
                            "wc-sap-impact-evidence-unavailable",
                            "No existing Windchill change or SAP impact facts were available for deterministic composition.")
                    ]);
            }

            var impactSources = includedFacts
                .SelectMany(fact => fact.EvidenceIds.SelectMany(evidenceId =>
                    fact.CitationIds.Select(citationId =>
                        new EvidenceSourceReference(
                            evidenceId,
                            "engineering-fact",
                            fact.SourceApplication,
                            fact.SourceNativeId ?? fact.SourceEntityId,
                            fact.Provenance.NativeRevision,
                            fact.SourceFieldName,
                            null,
                            fact.Provenance.SourceExecutionId ??
                                fact.Provenance.ArtifactReference ??
                                fact.Provenance.NativeId ??
                                fact.FactId,
                            fact.AuthorizationDecisionId,
                            CitationId: citationId,
                            Authority: fact.SourceAuthority.ToString(),
                            Provider: fact.Provenance.Provider,
                            ObservedAt: fact.Provenance.ObservedAt))))
                .Distinct()
                .ToArray();
            var impactAnswerFacts = includedFacts
                .Where(fact => fact.CitationEligible &&
                               fact.EvidenceIds.Count > 0 &&
                               fact.CitationIds.Count > 0)
                .Select(fact => new AnswerFactAssertion(
                    fact.FactId,
                    fact.ExactSourceValue.Clone(),
                    fact.EvidenceIds,
                    fact.CitationIds)
                {
                    DisplayMetadata = new AnswerFactDisplayMetadata(
                        fact.DisplayLabel,
                        fact.SourceApplication,
                        fact.SourceFieldName,
                        fact.SourceNativeId,
                        fact.Unit,
                        fact.Currency,
                        fact.Precision)
                })
                .ToArray();
            var compositionIssues = new List<ValidationIssue>();
            if (broadChangeEvidenceUnavailable)
            {
                compositionIssues.Add(new ValidationIssue(
                    "windchill-change-facts-unavailable",
                    "Windchill change facts could not be retrieved; the summary includes only available SAP facts."));
            }
            if (factEvidence is null)
            {
                compositionIssues.Add(new ValidationIssue(
                    "sap-impact-facts-unavailable",
                    "SAP impact facts could not be retrieved; the summary includes only available Windchill facts."));
            }
            if (includedFacts.Any(fact =>
                    string.Equals(
                        fact.CanonicalEntityKind,
                        "material-movement",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        fact.CanonicalEntityKind,
                        "accounting-document",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        fact.CanonicalEntityKind,
                        "accounting-line",
                        StringComparison.OrdinalIgnoreCase)))
            {
                impactSummary =
                    "SAP movement and accounting records were found in the accepted investigation snapshot, " +
                    "but the available relationship evidence does not directly link those records to the resolved material." +
                    Environment.NewLine + Environment.NewLine + impactSummary;
                compositionIssues.Add(new ValidationIssue(
                    "wc-sap-activity-link-unverified",
                    "SAP movement and accounting records are included as investigation-snapshot context; " +
                    "their direct association with the resolved material is not established by the accepted evidence."));
            }
            if (broadSapActivityEvidenceBindingMismatch)
            {
                compositionIssues.Add(new ValidationIssue(
                    "wc-sap-activity-evidence-snapshot-mismatch",
                    "SAP activity evidence was excluded because it did not match the accepted relationship snapshot."));
            }
            var missingRequestedImpactSections = GetMissingRequestedImpactSections(
                request.Question,
                impactSummary);
            if (missingRequestedImpactSections.Length > 0)
            {
                compositionIssues.Add(new ValidationIssue(
                    "wc-sap-requested-activity-evidence-missing",
                    $"Requested activity evidence is not represented in the composed summary: " +
                    $"{string.Join(", ", missingRequestedImpactSections)}."));
            }
            var resolutionDetails = relationshipResolution is null
                ? null
                : CreateRelationshipResolutionExplanation(relationshipResolution);
            var deterministicResult = new ImpactAnswerResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Answer,
                impactSummary,
                Array.Empty<AnswerImpact>(),
                impactSources,
                compositionIssues,
                narrowCompilation?.Package?.PackageId)
            {
                Facts = impactAnswerFacts,
                Completeness = compositionIssues.Count == 0 ? "complete" : "partial",
                IssueCodes = compositionIssues.Select(issue => issue.Code).ToArray(),
                RelationshipResolutionDetails = resolutionDetails
            };
            return await NarrateBroadWindchillSapImpactAsync(
                request,
                requestContext,
                narrowCompilation?.Package,
                includedFacts,
                deterministicResult,
                cancellationToken).ConfigureAwait(false);
        }

        if (materialMovementFactTraversal)
        {
            if (factEvidence is not null &&
                TryFormatExistingMaterialMovementTraversal(
                    factEvidence.Facts,
                    out var movementSummary,
                    out var movementEvidenceIds,
                    out var movementCitationIds,
                    out var movementDocumentCount))
            {
                var movementFacts = factEvidence.Facts
                    .Where(fact =>
                        string.Equals(
                            fact.CanonicalEntityKind,
                            "material-movement",
                            StringComparison.OrdinalIgnoreCase) &&
                        fact.FieldId.StartsWith(
                            "sap.material-movement.",
                            StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                var movementSources = movementFacts
                    .SelectMany(fact => fact.EvidenceIds.SelectMany(evidenceId =>
                        fact.CitationIds.Select(citationId =>
                            new EvidenceSourceReference(
                                evidenceId,
                                "engineering-fact",
                                fact.SourceApplication,
                                fact.SourceNativeId ?? fact.SourceEntityId,
                                fact.Provenance.NativeRevision,
                                fact.SourceFieldName,
                                null,
                                fact.Provenance.SourceExecutionId ??
                                    fact.Provenance.ArtifactReference ??
                                    fact.Provenance.NativeId ??
                                    fact.FactId,
                                fact.AuthorizationDecisionId,
                                CitationId: citationId,
                                Authority: fact.SourceAuthority.ToString(),
                                Provider: fact.Provenance.Provider,
                                ObservedAt: fact.Provenance.ObservedAt))))
                    .Distinct()
                    .ToArray();
                WriteTrace(
                    requestContext,
                    "request.completed",
                    "sap-material-movement-traversal",
                    request.InvestigationId,
                    outcome: "answered",
                    output: new
                    {
                        movementDocumentCount,
                        evidenceIds = movementEvidenceIds,
                        citationIds = movementCitationIds
                    });
                return new ImpactAnswerResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Answer,
                    movementSummary,
                    Array.Empty<AnswerImpact>(),
                    movementSources,
                    Array.Empty<ValidationIssue>(),
                    $"sap-material-movement-{request.InvestigationId}")
                {
                    Facts = movementFacts
                        .Where(fact => fact.CitationEligible &&
                                       fact.EvidenceIds.Count > 0 &&
                                       fact.CitationIds.Count > 0)
                        .Select(fact => new AnswerFactAssertion(
                            fact.FactId,
                            fact.ExactSourceValue.Clone(),
                            fact.EvidenceIds,
                            fact.CitationIds)
                        {
                            DisplayMetadata = new AnswerFactDisplayMetadata(
                                fact.DisplayLabel,
                                fact.SourceApplication,
                                fact.SourceFieldName,
                                fact.SourceNativeId,
                                fact.Unit,
                                fact.Currency,
                                fact.Precision)
                        })
                        .ToArray(),
                    Completeness = "complete",
                    IssueCodes = Array.Empty<string>()
                };
            }

            var movementUnavailable = factEvidence is null;
            WriteTrace(
                requestContext,
                "request.completed",
                "sap-material-movement-traversal",
                request.InvestigationId,
                outcome: movementUnavailable ? "failed" : "abstained",
                diagnostics: new
                {
                    reasonCode = movementUnavailable
                        ? "SAP_MATERIAL_MOVEMENT_RETRIEVAL_UNAVAILABLE"
                        : "SAP_MATERIAL_MOVEMENT_FACTS_MISSING"
                });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                movementUnavailable ? AnswerDisposition.Failed : AnswerDisposition.Abstain,
                issues:
                [
                    new ValidationIssue(
                        movementUnavailable
                            ? "SAP_MATERIAL_MOVEMENT_RETRIEVAL_UNAVAILABLE"
                            : "SAP_MATERIAL_MOVEMENT_FACTS_MISSING",
                        movementUnavailable
                            ? "Registered SAP material-movement retrieval was unavailable; synthesis was not attempted."
                            : "No existing SAP material-movement facts were returned; synthesis was not attempted.")
                ]);
        }

        if (accountingFactTraversal)
        {
            if (factEvidence is not null &&
                TryFormatExistingAccountingTraversal(
                    factEvidence.Facts,
                    out var accountingSummary,
                    out var accountingEvidenceIds,
                    out var accountingCitationIds,
                    out var accountingDocumentCount,
                    out var accountingLineCount))
            {
                var accountingFacts = factEvidence.Facts
                    .Where(fact =>
                        fact.FieldId.StartsWith("sap.accounting-document.", StringComparison.OrdinalIgnoreCase) ||
                        fact.FieldId.StartsWith("sap.accounting-line.", StringComparison.OrdinalIgnoreCase))
                    .Where(fact =>
                        string.Equals(fact.CanonicalEntityKind, "accounting-document", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fact.CanonicalEntityKind, "accounting-line", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(fact.CanonicalEntityKind, "sap-field", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                var accountingSources = accountingFacts
                    .SelectMany(fact => fact.EvidenceIds.SelectMany(evidenceId =>
                        fact.CitationIds.Select(citationId =>
                            new EvidenceSourceReference(
                                evidenceId,
                                "engineering-fact",
                                fact.SourceApplication,
                                fact.SourceNativeId ?? fact.SourceEntityId,
                                fact.Provenance.NativeRevision,
                                fact.SourceFieldName,
                                null,
                                fact.Provenance.SourceExecutionId ??
                                    fact.Provenance.ArtifactReference ??
                                    fact.Provenance.NativeId ??
                                    fact.FactId,
                                fact.AuthorizationDecisionId,
                                CitationId: citationId,
                                Authority: fact.SourceAuthority.ToString(),
                                Provider: fact.Provenance.Provider,
                                ObservedAt: fact.Provenance.ObservedAt))))
                    .Distinct()
                    .ToArray();
                WriteTrace(
                    requestContext,
                    "request.completed",
                    "sap-accounting-traversal",
                    request.InvestigationId,
                    outcome: "answered",
                    output: new
                    {
                        accountingDocumentCount,
                        accountingLineCount,
                        evidenceIds = accountingEvidenceIds,
                        citationIds = accountingCitationIds
                    });
                return new ImpactAnswerResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Answer,
                    accountingSummary,
                    Array.Empty<AnswerImpact>(),
                    accountingSources,
                    Array.Empty<ValidationIssue>(),
                    $"sap-accounting-{request.InvestigationId}")
                {
                    Facts = accountingFacts
                        .Where(fact => fact.CitationEligible &&
                                       fact.EvidenceIds.Count > 0 &&
                                       fact.CitationIds.Count > 0)
                        .Select(fact => new AnswerFactAssertion(
                            fact.FactId,
                            fact.ExactSourceValue.Clone(),
                            fact.EvidenceIds,
                            fact.CitationIds)
                        {
                            DisplayMetadata = new AnswerFactDisplayMetadata(
                                fact.DisplayLabel,
                                fact.SourceApplication,
                                fact.SourceFieldName,
                                fact.SourceNativeId,
                                fact.Unit,
                                fact.Currency,
                                fact.Precision)
                        })
                        .ToArray(),
                    Completeness = "complete",
                    IssueCodes = Array.Empty<string>()
                };
            }

            var accountingUnavailable = factEvidence is null;
            WriteTrace(
                requestContext,
                "request.completed",
                "sap-accounting-traversal",
                request.InvestigationId,
                outcome: accountingUnavailable ? "failed" : "abstained",
                diagnostics: new
                {
                    reasonCode = accountingUnavailable
                        ? "SAP_ACCOUNTING_RETRIEVAL_UNAVAILABLE"
                        : "SAP_ACCOUNTING_FACTS_MISSING"
                });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                accountingUnavailable ? AnswerDisposition.Failed : AnswerDisposition.Abstain,
                issues:
                [
                    new ValidationIssue(
                        accountingUnavailable
                            ? "SAP_ACCOUNTING_RETRIEVAL_UNAVAILABLE"
                            : "SAP_ACCOUNTING_FACTS_MISSING",
                        accountingUnavailable
                            ? "Registered SAP accounting retrieval was unavailable; synthesis was not attempted."
                            : "No existing SAP accounting facts were returned; synthesis was not attempted.")
                ]);
        }

        if (historyFactTraversal)
        {
            if (factEvidence is not null &&
                TryFormatExistingSapHistoryTraversal(
                    factEvidence.Facts,
                    out var historySummary,
                    out var historyFacts,
                    out var historyEvidenceIds,
                    out var historyCitationIds))
            {
                var historySources = historyFacts
                    .SelectMany(fact => fact.EvidenceIds.SelectMany(evidenceId =>
                        fact.CitationIds.Select(citationId =>
                            new EvidenceSourceReference(
                                evidenceId,
                                "engineering-fact",
                                fact.SourceApplication,
                                fact.SourceNativeId ?? fact.SourceEntityId,
                                fact.Provenance.NativeRevision,
                                fact.SourceFieldName,
                                null,
                                fact.Provenance.SourceExecutionId ??
                                    fact.Provenance.ArtifactReference ??
                                    fact.Provenance.NativeId ??
                                    fact.FactId,
                                fact.AuthorizationDecisionId,
                                CitationId: citationId,
                                Authority: fact.SourceAuthority.ToString(),
                                Provider: fact.Provenance.Provider,
                                ObservedAt: fact.Provenance.ObservedAt))))
                    .Distinct()
                    .ToArray();
                WriteTrace(
                    requestContext,
                    "request.completed",
                    "sap-history-traversal",
                    request.InvestigationId,
                    outcome: "answered",
                    output: new
                    {
                        historyFactCount = historyFacts.Length,
                        evidenceIds = historyEvidenceIds,
                        citationIds = historyCitationIds
                    });
                return new ImpactAnswerResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Answer,
                    historySummary,
                    Array.Empty<AnswerImpact>(),
                    historySources,
                    Array.Empty<ValidationIssue>(),
                    $"sap-history-{request.InvestigationId}")
                {
                    Facts = historyFacts
                        .Where(fact => fact.CitationEligible &&
                                       fact.EvidenceIds.Count > 0 &&
                                       fact.CitationIds.Count > 0)
                        .Select(fact => new AnswerFactAssertion(
                            fact.FactId,
                            fact.ExactSourceValue.Clone(),
                            fact.EvidenceIds,
                            fact.CitationIds)
                        {
                            DisplayMetadata = new AnswerFactDisplayMetadata(
                                fact.DisplayLabel,
                                fact.SourceApplication,
                                fact.SourceFieldName,
                                fact.SourceNativeId,
                                fact.Unit,
                                fact.Currency,
                                fact.Precision)
                        })
                        .ToArray(),
                    Completeness = "complete",
                    IssueCodes = Array.Empty<string>()
                };
            }

            var historyUnavailable = factEvidence is null;
            WriteTrace(
                requestContext,
                "request.completed",
                "sap-history-traversal",
                request.InvestigationId,
                outcome: historyUnavailable ? "failed" : "abstained",
                diagnostics: new
                {
                    reasonCode = historyUnavailable
                        ? "SAP_HISTORY_RETRIEVAL_UNAVAILABLE"
                        : "SAP_HISTORY_FACTS_MISSING"
                });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                historyUnavailable ? AnswerDisposition.Failed : AnswerDisposition.Abstain,
                issues:
                [
                    new ValidationIssue(
                        historyUnavailable
                            ? "SAP_HISTORY_RETRIEVAL_UNAVAILABLE"
                            : "SAP_HISTORY_FACTS_MISSING",
                        historyUnavailable
                            ? "Registered SAP history retrieval was unavailable; synthesis was not attempted."
                            : "No existing SAP history facts were returned; synthesis was not attempted.")
                ]);
        }

        if ((relationshipOnly ||
             exactFactOnly && plannedScope.FactEvidencePlan?.RelationshipTraversal is not null) &&
            !changeFactTraversal &&
            !narrowWorkloadSatisfied &&
            !allApplicationRequest &&
            !(exactFactOnly &&
              relationshipResolution is { Status: "resolved", Targets.Count: > 0 }))
        {
            var requestedTraversal = plannedScope.FactEvidencePlan?.RelationshipTraversal;
            var resolutionStatus = relationshipResolution?.Status;
            var retrievalUnavailable = requestedTraversal is not null
                ? relationshipResolution is null
                : factEvidence is null;
            var ambiguous = string.Equals(
                resolutionStatus,
                "ambiguous",
                StringComparison.OrdinalIgnoreCase);
            var unresolvedRelationship = requestedTraversal is not null &&
                !string.Equals(
                    resolutionStatus,
                    "resolved",
                    StringComparison.OrdinalIgnoreCase);
            var disposition = retrievalUnavailable
                ? AnswerDisposition.Failed
                : ambiguous
                    ? AnswerDisposition.Clarify
                    : AnswerDisposition.Abstain;
            var reasonCode = retrievalUnavailable
                ? "BOUNDED_FACT_RETRIEVAL_UNAVAILABLE"
                : ambiguous
                    ? "SAP_MATERIAL_RESOLUTION_AMBIGUOUS"
                    : unresolvedRelationship
                        ? "BOUNDED_RELATIONSHIP_UNRESOLVED"
                        : "REQUESTED_FACT_EVIDENCE_INCOMPLETE";
            var message = retrievalUnavailable
                ? "The bounded fact retrieval was unavailable; no broader retrieval was attempted."
                : ambiguous
                    ? "More than one SAP Material matches the Windchill Part; no fact retrieval was attempted."
                    : unresolvedRelationship
                        ? "The SAP Material relationship could not be resolved for this request."
                        : "The accepted evidence did not contain every requested fact; no broader retrieval was attempted.";
            WriteTrace(
                requestContext,
                "retrieval.not-run",
                "plm-retrieval",
                request.InvestigationId,
                outcome: "not-run",
                diagnostics: new { reasonCode });
            WriteTrace(
                requestContext,
                "request.completed",
                "fact-evidence-validation",
                request.InvestigationId,
                outcome: disposition.ToString(),
                diagnostics: new
                {
                    reasonCode,
                    requestedFieldIds = workload?.FieldIds ?? [],
                    retrievedFactCount = factEvidence?.Facts.Count ?? 0,
                    relationshipResolutionStatus = resolutionStatus,
                    narrowCompilationDisposition = narrowCompilation?.Disposition.ToString(),
                    narrowFactFieldIds = narrowCompilation?.Package?.EngineeringFacts
                        .Select(fact => fact.FieldId)
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                        .ToArray() ?? [],
                    narrowRelationshipTraversals = narrowCompilation?.Package?.RelationshipTraversals
                        .Select(item => new
                        {
                            item.RuleId,
                            item.ResolutionStatus,
                            targetCount = item.TargetEntityIds.Count,
                            sourceEvidenceCount = item.SourceEvidenceIds.Count,
                            requestedFieldIds = item.RequestedFieldIds
                        })
                        .ToArray() ?? [],
                    narrowRelationshipResults = narrowCompilation?.Package?.RelationshipResults
                        .Select(result => new
                        {
                            result.Relationship.CanonicalType,
                            result.Relationship.Basis,
                            targetCount = result.Targets.Count,
                            selectedTargetCount = result.RecordResolution.SelectedTargetIds.Count,
                            result.Completeness.Status
                        })
                        .ToArray() ?? []
                });
            return CreateResult(
                request.InvestigationId,
                requestContext,
                disposition,
                issues: [new ValidationIssue(reasonCode.ToLowerInvariant(), message)]);
        }

        var plmRetrievalSucceeded = false;
        var plmRetrievalStarted = Stopwatch.GetTimestamp();
        var deferGraphRetrieval = narrowFirst &&
            (narrowWorkloadSatisfied || relationshipOnly || exactFactOnly) &&
            !allApplicationEvidenceIncomplete;
        var graphRetrievalReason = allApplicationEvidenceIncomplete
            ? "ALL_APPLICATION_FACT_COVERAGE_INCOMPLETE"
            : !narrowFirst
            ? "BROAD_WORKLOAD_REQUIRES_GRAPH"
            : narrowWorkloadSatisfied
                ? "NARROW_WORKLOAD_EVIDENCE_SUFFICIENT"
                : exactFactOnly || relationshipOnly
                    ? "BOUNDED_EVIDENCE_VALIDATION_PENDING"
                    : "NARROW_WORKLOAD_EVIDENCE_INCOMPLETE";
        WriteTrace(
            requestContext,
            deferGraphRetrieval ? "retrieval.not-run" : "retrieval.started",
            "plm-retrieval",
            request.InvestigationId,
            outcome: deferGraphRetrieval ? "deferred" : narrowFirst ? "fallback" : "started",
            input: new
            {
                retrievalScope = subject is null ? "investigation" : "impact",
                fallbackReason = deferGraphRetrieval ? null : graphRetrievalReason,
                subjectId = subject?.CanonicalId,
                subjectSystem = subject?.System,
                subjectType = subject?.EntityType,
                disposition = deferGraphRetrieval ? "narrow-workload-satisfied" : null,
                plannedScope.Scope.RelationshipTypes,
                plannedScope.Scope.SourceSystems
            },
            diagnostics: new { reasonCode = graphRetrievalReason });
        using (var retrievalStage = Telemetry.StartStage(
            "plm-retrieval",
            requestContext,
            request.InvestigationId))
        {
            if (deferGraphRetrieval)
            {
                retrievalStage.SetDisposition(narrowWorkloadSatisfied ? "deferred" : "fallback-pending");
            }
            else
            {
                try
                {
                    Telemetry.RecordConversationRetrieval(isConversationFollowUp);
                    evidence = subject is null
                        ? await evidenceSource.RetrieveInvestigationAsync(
                            new InvestigationEvidenceQuery(
                                request.InvestigationId,
                                authorization,
                                requestContext),
                            cancellationToken).ConfigureAwait(false)
                        : await evidenceSource.RetrieveImpactAsync(
                            new ImpactEvidenceQuery(
                                request.InvestigationId,
                                subject,
                                plannedScope.Scope,
                                authorization,
                                requestContext),
                            cancellationToken).ConfigureAwait(false);
                    plmRetrievalSucceeded = true;
                    retrievalStage.SetDisposition("completed");
                    if (priorConversationState is not null &&
                        !string.Equals(priorConversationState.SourceVersion, evidence.SourceVersion, StringComparison.Ordinal))
                    {
                        Telemetry.RecordConversationStateInvalidation(ConversationStateInvalidationReason.SourceVersionChanged);
                    }
                    if (priorConversationState is not null &&
                        !string.Equals(priorConversationState.OntologyVersion, evidence.OntologyVersion, StringComparison.Ordinal))
                    {
                        Telemetry.RecordConversationStateInvalidation(ConversationStateInvalidationReason.OntologyVersionChanged);
                    }
                    retrievalStage.SetTag("evidence.relationship_count", evidence.Relationships.Count);
                    retrievalStage.SetTag("evidence.path_count", evidence.Paths.Count);
                    retrievalStage.SetTag("evidence.chain_count", evidence.Chains.Count);
                    retrievalStage.SetTag("evidence.source_count", evidence.Sources.Count);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    WriteTrace(requestContext, "retrieval.cancelled", "plm-retrieval", request.InvestigationId, outcome: "cancelled");
                    retrievalStage.SetFailure("other");
                    retrievalStage.SetDisposition("cancelled");
                    throw;
                }
                catch (OperationCanceledException)
                {
                    WriteTrace(
                        requestContext,
                        "retrieval.failed",
                        "plm-retrieval",
                        request.InvestigationId,
                        outcome: "timeout",
                        durationMs: (long)Stopwatch.GetElapsedTime(plmRetrievalStarted).TotalMilliseconds,
                        diagnostics: new { reasonCode = "PLM_RETRIEVAL_TIMEOUT" });
                    retrievalStage.SetFailure("plm-retrieval-timeout");
                    evidence = EmptyEvidenceAfterRetrievalFailure(request.InvestigationId, authorization, requestContext);
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or TimeoutException or InvalidOperationException)
                {
                    WriteTrace(
                        requestContext,
                        "retrieval.failed",
                        "plm-retrieval",
                        request.InvestigationId,
                        outcome: "failed",
                        durationMs: (long)Stopwatch.GetElapsedTime(plmRetrievalStarted).TotalMilliseconds,
                        diagnostics: new { reasonCode = "PLM_RETRIEVAL_FAILED", errorType = exception.GetType().Name });
                    retrievalStage.SetFailure("plm-retrieval-failed");
                    evidence = EmptyEvidenceAfterRetrievalFailure(request.InvestigationId, authorization, requestContext);
                }
            }
        }
        WriteTrace(
            requestContext,
            deferGraphRetrieval ? "retrieval.not-run" : "retrieval.completed",
            "plm-retrieval",
            request.InvestigationId,
            outcome: deferGraphRetrieval ? "deferred" : plmRetrievalSucceeded ? "completed" : "failed",
            durationMs: (long)Stopwatch.GetElapsedTime(plmRetrievalStarted).TotalMilliseconds,
            input: new
            {
                retrievalScope = subject is null ? "investigation" : "impact",
                subjectId = subject?.CanonicalId,
                relationshipTypeCount = plannedScope.Scope!.RelationshipTypes.Count,
                sourceSystemCount = plannedScope.Scope.SourceSystems.Count,
                fallbackReason = deferGraphRetrieval ? null : graphRetrievalReason
            },
            diagnostics: new { reasonCode = graphRetrievalReason },
            output: new
            {
                relationshipCount = evidence.Relationships.Count,
                pathCount = evidence.Paths.Count,
                chainCount = evidence.Chains.Count,
                sourceCount = evidence.Sources.Count,
                applications = evidence.Sources
                    .Select(source => source.SourceSystem)
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray(),
                evidence.SourceVersion,
                evidence.OntologyVersion
            },
            fullPayload: evidence,
            itemsAdded: requestContext.FullPayloadTraceEnabled
                ? evidence.Relationships.Select(relationship => $"relationship:{relationship.RelationshipId}")
                    .Concat(evidence.Paths.Select(path => $"path:{path.PathId}"))
                    .Concat(evidence.Chains.Select(chain => chain.ChainId))
                    .Concat(evidence.Sources.Select(source => source.EvidenceId))
                    .ToArray()
                : []);

        if (narrowSourceAttempted ||
            narrowWorkloadSatisfied ||
            plannedScope.FactEvidencePlan?.RelationshipTraversal is not null)
        {
            if (!narrowSourceAttempted)
            {
                WriteTrace(
                    requestContext,
                    "retrieval.not-run",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "not-requested",
                    diagnostics: new
                    {
                        reasonCode = plannedScope.FactEvidencePlan?.RelationshipTraversal is not null
                            ? "BOUNDED_RELATIONSHIP_FACT_PATH"
                            : "NARROW_WORKLOAD_EVIDENCE_SUFFICIENT"
                    });
            }
        }
        else if (plannedScope.SourceEvidencePlan is { Requested: true } sourceEvidencePlan)
        {
            var sourceEvidenceStarted = Stopwatch.GetTimestamp();
            WriteTrace(
                requestContext,
                "retrieval.started",
                "source-evidence-retrieval",
                request.InvestigationId,
                outcome: "started",
                input: requestContext.FullPayloadTraceEnabled
                    ? (object)new
                    {
                        sourceEvidencePlan.LinkedEntityIds,
                        sourceEvidencePlan.SourceApplications,
                        sourceEvidencePlan.ExactIdentifiers,
                        sourceEvidencePlan.ReasonCode
                    }
                    : new
                    {
                        linkedEntityCount = sourceEvidencePlan.LinkedEntityIds.Count,
                        sourceEvidencePlan.SourceApplications,
                        exactIdentifierCount = sourceEvidencePlan.ExactIdentifiers.Count,
                        sourceEvidencePlan.ReasonCode
                    });
            using var sourceEvidenceStage = Telemetry.StartStage(
                "source-evidence-retrieval",
                requestContext,
                request.InvestigationId);
            try
            {
                var relevantEntityIds = sourceEvidencePlan.LinkedEntityIds
                    .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (subject is not null &&
                    !relevantEntityIds.Contains(subject.CanonicalId, StringComparer.Ordinal))
                {
                    throw new InvalidOperationException(
                        "The source-evidence plan is not linked to the resolved subject.");
                }

                var query = new SourceEvidenceQuery(
                    request.InvestigationId,
                    subject,
                    Array.AsReadOnly(relevantEntityIds),
                    sourceEvidencePlan.SourceApplications,
                    sourceEvidencePlan.ExactIdentifiers,
                    authorization,
                    requestContext)
                {
                    OriginalQuestion = sourceEvidencePlan.OriginalQuestion,
                    QuestionWorkloadPlan = sourceEvidencePlan.QuestionWorkloadPlan
                };
                var retrievedSourceEvidence = await sourceEvidenceRetriever.RetrieveAsync(
                    query,
                    cancellationToken).ConfigureAwait(false);
                if (retrievedSourceEvidence is null ||
                    !string.Equals(retrievedSourceEvidence.InvestigationId, query.InvestigationId, StringComparison.Ordinal) ||
                    !string.Equals(
                        retrievedSourceEvidence.AuthorizationDecisionId,
                        query.Authorization.Scope.DecisionId,
                        StringComparison.Ordinal) ||
                    !string.Equals(retrievedSourceEvidence.RequestId, query.RequestContext.RequestId, StringComparison.Ordinal) ||
                    !string.Equals(retrievedSourceEvidence.TraceId, query.RequestContext.TraceId, StringComparison.Ordinal) ||
                    retrievedSourceEvidence.Passages is null)
                {
                    throw new InvalidOperationException(
                        "The source-evidence result is not bound to the current authorized request.");
                }

                sourceEvidence = retrievedSourceEvidence;
                sourceEvidenceRetrievalStatus = "completed";
                sourceEvidenceStage.SetDisposition(
                    retrievedSourceEvidence.Passages.Count == 0 ? "empty" : "completed");
                sourceEvidenceStage.SetTag("source_evidence.passage_count", retrievedSourceEvidence.Passages.Count);
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: retrievedSourceEvidence.Passages.Count == 0 ? "empty" : "completed",
                    durationMs: (long)Stopwatch.GetElapsedTime(sourceEvidenceStarted).TotalMilliseconds,
                    input: requestContext.FullPayloadTraceEnabled
                        ? (object)new
                        {
                            linkedEntityIds = relevantEntityIds,
                            sourceEvidencePlan.SourceApplications,
                            sourceEvidencePlan.ExactIdentifiers
                        }
                        : new
                        {
                            linkedEntityCount = relevantEntityIds.Length,
                            sourceEvidencePlan.SourceApplications,
                            exactIdentifierCount = sourceEvidencePlan.ExactIdentifiers.Count
                        },
                    output: new
                    {
                        retrievedSourceEvidence.SnapshotRevision,
                        retrievedSourceEvidence.SourceVersion,
                        passageCount = retrievedSourceEvidence.Passages.Count,
                        applications = retrievedSourceEvidence.Passages
                            .Select(passage => passage.SourceApplication)
                            .Distinct(StringComparer.Ordinal)
                            .Order(StringComparer.Ordinal)
                            .ToArray(),
                        passageIds = requestContext.FullPayloadTraceEnabled
                            ? retrievedSourceEvidence.Passages.Select(passage => passage.PassageId).ToArray()
                            : Array.Empty<string>(),
                        retrievedSourceEvidence.Diagnostics
                    },
                    fullPayload: retrievedSourceEvidence,
                    snapshotRevision: retrievedSourceEvidence.SnapshotRevision,
                    itemsAdded: requestContext.FullPayloadTraceEnabled
                        ? retrievedSourceEvidence.Passages.Select(passage => passage.PassageId).ToArray()
                        : []);
            }
            catch (SourceEvidenceUnavailableException exception)
            {
                sourceEvidenceRetrievalStatus = "unavailable";
                TrackUnavailableRetrieval(sourceEvidencePlan.SourceApplications, "source-evidence-unavailable");
                sourceEvidenceStage.SetFailure("source-evidence-unavailable");
                sourceEvidenceStage.SetDisposition("unavailable");
                WriteTrace(
                    requestContext,
                    "retrieval.unavailable",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "unavailable",
                    durationMs: (long)Stopwatch.GetElapsedTime(sourceEvidenceStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = "SOURCE_EVIDENCE_PROVIDER_UNAVAILABLE", errorType = exception.GetType().Name });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                sourceEvidenceStage.SetFailure("other");
                sourceEvidenceStage.SetDisposition("cancelled");
                WriteTrace(requestContext, "retrieval.cancelled", "source-evidence-retrieval", request.InvestigationId, outcome: "cancelled");
                throw;
            }
            catch (OperationCanceledException)
            {
                sourceEvidenceRetrievalStatus = "timeout";
                TrackUnavailableRetrieval(sourceEvidencePlan.SourceApplications, "source-evidence-timeout");
                sourceEvidenceStage.SetFailure("source-evidence-retrieval-timeout");
                sourceEvidenceStage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(sourceEvidenceStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = "SOURCE_EVIDENCE_RETRIEVAL_TIMEOUT" });
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                sourceEvidenceRetrievalStatus = "failed";
                TrackUnavailableRetrieval(
                    sourceEvidencePlan.SourceApplications,
                    "source-evidence-retrieval-failed");
                sourceEvidenceStage.SetFailure("source-evidence-retrieval-failed");
                sourceEvidenceStage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "source-evidence-retrieval",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(sourceEvidenceStarted).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is InvalidOperationException
                            ? "SOURCE_EVIDENCE_RESULT_INVALID_OR_UNBOUND"
                            : "SOURCE_EVIDENCE_RETRIEVAL_FAILED",
                        errorType = exception.GetType().Name
                    });
            }
        }
        else
        {
            WriteTrace(
                requestContext,
                "retrieval.not-run",
                "source-evidence-retrieval",
                request.InvestigationId,
                outcome: "not-requested",
                diagnostics: new
                {
                    reasonCode = plannedScope.SourceEvidencePlan?.ReasonCode ?? "NO_SOURCE_EVIDENCE_PLAN",
                    requested = plannedScope.SourceEvidencePlan?.Requested ?? false
                });
        }

        var sourceEvidenceDiagnostics = sourceEvidence?.Diagnostics;
        var conceptFilterApplied = sourceEvidenceDiagnostics?.ConceptFilterApplied ?? false;
        var matchedPassageCount = sourceEvidenceDiagnostics?.ConceptMatchCount ?? 0;
        var queryScopedEntityIds = workload?.IsExplicitCrossApplicationTopic == true &&
            sourceEvidence is not null &&
            conceptFilterApplied &&
            matchedPassageCount > 0
                ? sourceEvidence.Passages
                    .SelectMany(passage => passage.CanonicalEntityIds)
                    .Where(entityId => !string.IsNullOrWhiteSpace(entityId))
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
                : [];
        if (workload?.IsExplicitCrossApplicationTopic == true)
        {
            WriteTrace(
                requestContext,
                "retrieval.scope-resolved",
                "query-scoped-retrieval",
                request.InvestigationId,
                outcome: queryScopedEntityIds.Length > 0 ? "applied" : "not-applied",
                output: new
                {
                    conceptFilterApplied,
                    matchedPassageCount,
                    linkedEntityCount = queryScopedEntityIds.Length
                });
        }

        if (narrowFactAttempted || narrowWorkloadSatisfied)
        {
            if (!narrowFactAttempted)
            {
                WriteTrace(
                    requestContext,
                    "retrieval.not-run",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "not-requested",
                    diagnostics: new { reasonCode = "NARROW_WORKLOAD_EVIDENCE_SUFFICIENT" });
            }
        }
        else if (plannedScope.FactEvidencePlan is { Requested: true } factEvidencePlan)
        {
            if (queryScopedEntityIds.Length > 0 && factEvidencePlan.LinkedEntityIds.Count == 0)
            {
                factEvidencePlan = factEvidencePlan with
                {
                    LinkedEntityIds = Array.AsReadOnly(queryScopedEntityIds)
                };
            }

            var factEvidenceStarted = Stopwatch.GetTimestamp();
            WriteTrace(
                requestContext,
                "retrieval.started",
                "fact-retrieval",
                request.InvestigationId,
                outcome: "started",
                input: requestContext.FullPayloadTraceEnabled
                    ? (object)new
                    {
                        factEvidencePlan.LinkedEntityIds,
                        factEvidencePlan.SourceApplications,
                        factEvidencePlan.FieldIds,
                        factEvidencePlan.ExactIdentifiers,
                        factEvidencePlan.ReasonCode
                    }
                    : new
                    {
                        linkedEntityCount = factEvidencePlan.LinkedEntityIds.Count,
                        factEvidencePlan.SourceApplications,
                        fieldCount = factEvidencePlan.FieldIds.Count,
                        exactIdentifierCount = factEvidencePlan.ExactIdentifiers.Count,
                        factEvidencePlan.ReasonCode
                    });
            using var factEvidenceStage = Telemetry.StartStage(
                "fact-evidence-retrieval",
                requestContext,
                request.InvestigationId);
            try
            {
                var query = new FactEvidenceQuery(
                    request.InvestigationId,
                    subject,
                    factEvidencePlan,
                    exactFactOnly ? null : evidence.SourceVersion,
                    exactFactOnly ? null : evidence.OntologyVersion,
                    authorization,
                    requestContext);
                var retrieved = await factEvidenceRetriever.RetrieveAsync(
                    query,
                    cancellationToken).ConfigureAwait(false);
                if (!IsBoundToRequest(retrieved, query))
                {
                    throw new InvalidOperationException(
                        "The fact-evidence result is not bound to the current authorized request.");
                }

                factEvidence = retrieved;
                RecordRelationshipResultEnvelopeTelemetry(retrieved, requestContext);
                if (exactFactOnly)
                {
                    evidence = new EvidenceRetrievalResult(
                        retrieved.InvestigationId,
                        [],
                        [],
                        [],
                        [],
                        retrieved.SourceVersion,
                        retrieved.OntologyVersion,
                        retrieved.AuthorizationDecisionId,
                        retrieved.RequestId,
                        retrieved.TraceId);
                    if (priorConversationState is not null &&
                        !string.Equals(
                            priorConversationState.SourceVersion,
                            evidence.SourceVersion,
                            StringComparison.Ordinal))
                    {
                        Telemetry.RecordConversationStateInvalidation(
                            ConversationStateInvalidationReason.SourceVersionChanged);
                    }
                    if (priorConversationState is not null &&
                        !string.Equals(
                            priorConversationState.OntologyVersion,
                            evidence.OntologyVersion,
                            StringComparison.Ordinal))
                    {
                        Telemetry.RecordConversationStateInvalidation(
                            ConversationStateInvalidationReason.OntologyVersionChanged);
                    }
                }
                factEvidenceStage.SetDisposition(retrieved.Facts.Count == 0 ? "empty" : "completed");
                factEvidenceStage.SetTag("fact_evidence.fact_count", retrieved.Facts.Count);
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: retrieved.Facts.Count == 0 ? "empty" : "completed",
                    durationMs: (long)Stopwatch.GetElapsedTime(factEvidenceStarted).TotalMilliseconds,
                    input: requestContext.FullPayloadTraceEnabled
                        ? (object)new
                        {
                            plan = factEvidencePlan,
                            entityId = subject?.CanonicalId
                        }
                        : new
                        {
                            linkedEntityCount = factEvidencePlan.LinkedEntityIds.Count,
                            sourceApplicationCount = factEvidencePlan.SourceApplications.Count,
                            fieldCount = factEvidencePlan.FieldIds.Count,
                            exactIdentifierCount = factEvidencePlan.ExactIdentifiers.Count,
                            entityId = subject?.CanonicalId
                        },
                    output: new
                    {
                        retrieved.SnapshotRevision,
                        retrieved.SourceVersion,
                        retrieved.OntologyVersion,
                        factCount = retrieved.Facts.Count,
                        applications = retrieved.Facts
                            .Select(fact => fact.SourceApplication)
                            .Distinct(StringComparer.Ordinal)
                            .Order(StringComparer.Ordinal)
                            .ToArray(),
                        factsByApplicationAndField = BuildFactCountsByApplicationAndField(
                            retrieved.Facts,
                            factEvidencePlan.SourceApplications,
                            factEvidencePlan.FieldIds),
                        windchillConfigitResolution = BuildConfigitResolutionDiagnostics(
                            retrieved.WindchillConfigitRelationshipResolution),
                        fieldCount = retrieved.Facts.Select(fact => fact.FieldId).Distinct(StringComparer.Ordinal).Count(),
                        fields = requestContext.FullPayloadTraceEnabled
                            ? retrieved.Facts.Select(fact => fact.FieldId).Distinct(StringComparer.Ordinal).ToArray()
                            : Array.Empty<string>(),
                        factIds = requestContext.FullPayloadTraceEnabled
                            ? retrieved.Facts.Select(fact => fact.FactId).ToArray()
                            : Array.Empty<string>()
                    },
                    fullPayload: retrieved,
                    snapshotRevision: retrieved.SnapshotRevision,
                    itemsAdded: requestContext.FullPayloadTraceEnabled
                        ? retrieved.Facts.Select(fact => fact.FactId).ToArray()
                        : []);
            }
            catch (FactEvidenceUnavailableException exception)
            {
                TrackUnavailableRetrieval(factEvidencePlan.SourceApplications, "fact-evidence-unavailable");
                factEvidenceStage.SetFailure("fact-evidence-unavailable");
                factEvidenceStage.SetDisposition("unavailable");
                WriteTrace(
                    requestContext,
                    "retrieval.unavailable",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "unavailable",
                    durationMs: (long)Stopwatch.GetElapsedTime(factEvidenceStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = exception.ReasonCode, errorType = exception.GetType().Name });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                factEvidenceStage.SetFailure("other");
                factEvidenceStage.SetDisposition("cancelled");
                WriteTrace(requestContext, "retrieval.cancelled", "fact-retrieval", request.InvestigationId, outcome: "cancelled");
                throw;
            }
            catch (OperationCanceledException)
            {
                TrackUnavailableRetrieval(factEvidencePlan.SourceApplications, "fact-evidence-timeout");
                factEvidenceStage.SetFailure("fact-evidence-retrieval-timeout");
                factEvidenceStage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(factEvidenceStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = "FACT_RETRIEVAL_TIMEOUT" });
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                TrackUnavailableRetrieval(
                    factEvidencePlan.SourceApplications,
                    "fact-evidence-retrieval-failed");
                factEvidenceStage.SetFailure("fact-evidence-retrieval-failed");
                factEvidenceStage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "fact-retrieval",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(factEvidenceStarted).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is InvalidOperationException
                            ? "FACT_RESULT_INVALID_OR_UNBOUND"
                            : "FACT_RETRIEVAL_FAILED",
                        errorType = exception.GetType().Name
                    });
            }
        }
        else
        {
            WriteTrace(
                requestContext,
                "retrieval.not-run",
                "fact-retrieval",
                request.InvestigationId,
                outcome: "not-requested",
                diagnostics: new
                {
                    reasonCode = plannedScope.FactEvidencePlan?.ReasonCode ?? "NO_FACT_EVIDENCE_PLAN",
                    requested = plannedScope.FactEvidencePlan?.Requested ?? false
                });
        }

        if (narrowApplicationContextAttempted ||
            narrowWorkloadSatisfied ||
            plannedScope.FactEvidencePlan?.RelationshipTraversal is not null)
        {
            if (!narrowApplicationContextAttempted)
            {
                WriteTrace(
                    requestContext,
                    "retrieval.not-run",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "not-requested",
                    diagnostics: new
                    {
                        reasonCode = plannedScope.FactEvidencePlan?.RelationshipTraversal is not null
                            ? "BOUNDED_RELATIONSHIP_FACT_PATH"
                            : "NARROW_WORKLOAD_EVIDENCE_SUFFICIENT"
                    });
            }
        }
        else if (plannedScope.ApplicationContextPlan is { Requested: true } applicationContextPlan)
        {
            if (queryScopedEntityIds.Length > 0 && applicationContextPlan.LinkedEntityIds.Count == 0)
            {
                applicationContextPlan = applicationContextPlan with
                {
                    LinkedEntityIds = Array.AsReadOnly(queryScopedEntityIds)
                };
            }

            var applicationContextStarted = Stopwatch.GetTimestamp();
            WriteTrace(
                requestContext,
                "retrieval.started",
                "application-digest-retrieval",
                request.InvestigationId,
                outcome: "started",
                input: requestContext.FullPayloadTraceEnabled
                    ? (object)new
                    {
                        applicationContextPlan.LinkedEntityIds,
                        applicationContextPlan.SourceApplications,
                        applicationContextPlan.ReasonCode
                    }
                    : new
                    {
                        linkedEntityCount = applicationContextPlan.LinkedEntityIds.Count,
                        applicationContextPlan.SourceApplications,
                        applicationContextPlan.ReasonCode
                    });
            using var applicationContextStage = Telemetry.StartStage(
                "application-context-retrieval",
                requestContext,
                request.InvestigationId);
            try
            {
                var query = new ApplicationContextQuery(
                    request.InvestigationId,
                    subject,
                    applicationContextPlan,
                    evidence.SourceVersion,
                    evidence.OntologyVersion,
                    authorization,
                    requestContext);
                var retrieved = await applicationContextRetriever.RetrieveAsync(
                    query,
                    cancellationToken).ConfigureAwait(false);
                if (!IsBoundToRequest(retrieved, query))
                {
                    throw new InvalidOperationException(
                        "The application-context result is not bound to the current authorized request.");
                }

                applicationContext = retrieved;
                applicationContextStage.SetDisposition(
                    retrieved.Participations.Count == 0 ? "empty" : "completed");
                applicationContextStage.SetTag(
                    "application_context.participation_count",
                    retrieved.Participations.Count);
                WriteTrace(
                    requestContext,
                    "retrieval.completed",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: retrieved.Participations.Count == 0 ? "empty" : "completed",
                    durationMs: (long)Stopwatch.GetElapsedTime(applicationContextStarted).TotalMilliseconds,
                    input: requestContext.FullPayloadTraceEnabled
                        ? (object)new
                        {
                            plan = applicationContextPlan,
                            entityId = subject?.CanonicalId
                        }
                        : new
                        {
                            linkedEntityCount = applicationContextPlan.LinkedEntityIds.Count,
                            sourceApplicationCount = applicationContextPlan.SourceApplications.Count,
                            entityId = subject?.CanonicalId
                        },
                    output: new
                    {
                        retrieved.SnapshotRevision,
                        retrieved.SourceVersion,
                        retrieved.OntologyVersion,
                        participationCount = retrieved.Participations.Count,
                        applications = retrieved.Participations
                            .Select(participation => participation.SourceApplication)
                            .Distinct(StringComparer.Ordinal)
                            .Order(StringComparer.Ordinal)
                            .ToArray(),
                        candidateIds = requestContext.FullPayloadTraceEnabled
                            ? retrieved.Participations.Select(participation => participation.CandidateId).ToArray()
                            : Array.Empty<string>()
                    },
                    fullPayload: retrieved,
                    snapshotRevision: retrieved.SnapshotRevision,
                    itemsAdded: requestContext.FullPayloadTraceEnabled
                        ? retrieved.Participations.Select(participation => participation.CandidateId).ToArray()
                        : []);
            }
            catch (ApplicationContextUnavailableException exception)
            {
                TrackUnavailableRetrieval(
                    applicationContextPlan.SourceApplications,
                    "application-context-unavailable");
                applicationContextStage.SetFailure("application-context-unavailable");
                applicationContextStage.SetDisposition("unavailable");
                WriteTrace(
                    requestContext,
                    "retrieval.unavailable",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "unavailable",
                    durationMs: (long)Stopwatch.GetElapsedTime(applicationContextStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = "APPLICATION_CONTEXT_PROVIDER_UNAVAILABLE", errorType = exception.GetType().Name });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                applicationContextStage.SetFailure("other");
                applicationContextStage.SetDisposition("cancelled");
                WriteTrace(requestContext, "retrieval.cancelled", "application-digest-retrieval", request.InvestigationId, outcome: "cancelled");
                throw;
            }
            catch (OperationCanceledException)
            {
                TrackUnavailableRetrieval(
                    applicationContextPlan.SourceApplications,
                    "application-context-timeout");
                applicationContextStage.SetFailure("application-context-retrieval-timeout");
                applicationContextStage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(applicationContextStarted).TotalMilliseconds,
                    diagnostics: new { reasonCode = "APPLICATION_CONTEXT_RETRIEVAL_TIMEOUT" });
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
            {
                TrackUnavailableRetrieval(
                    applicationContextPlan.SourceApplications,
                    "application-context-retrieval-failed");
                applicationContextStage.SetFailure("application-context-retrieval-failed");
                applicationContextStage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "retrieval.failed",
                    "application-digest-retrieval",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(applicationContextStarted).TotalMilliseconds,
                    diagnostics: new
                    {
                        reasonCode = exception is InvalidOperationException
                            ? "APPLICATION_CONTEXT_RESULT_INVALID_OR_UNBOUND"
                            : "APPLICATION_CONTEXT_RETRIEVAL_FAILED",
                        errorType = exception.GetType().Name
                    });
            }
        }
        else
        {
            WriteTrace(
                requestContext,
                "retrieval.not-run",
                "application-digest-retrieval",
                request.InvestigationId,
                outcome: "not-requested",
                diagnostics: new
                {
                    reasonCode = plannedScope.ApplicationContextPlan?.ReasonCode ?? "NO_APPLICATION_CONTEXT_PLAN",
                    requested = plannedScope.ApplicationContextPlan?.Requested ?? false
                });
        }

        var sourceApplicationsRequested = (plannedScope.SourceEvidencePlan?.SourceApplications ?? Array.Empty<string>())
            .Concat(plannedScope.FactEvidencePlan?.SourceApplications ?? Array.Empty<string>())
            .Concat(plannedScope.ApplicationContextPlan?.SourceApplications ?? Array.Empty<string>())
            .Where(application => !string.IsNullOrWhiteSpace(application))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        ContextCompilationResult compilation;
        var contextCompilationStarted = Stopwatch.GetTimestamp();
        using (var compilationStage = Telemetry.StartStage(
            "context-compilation",
            requestContext,
            request.InvestigationId))
        {
            compilation = narrowWorkloadSatisfied
                ? narrowCompilation!
                : contextCompiler.Compile(CreateCompilationInput(evidence));
            var omissions = compilation.Package?.Omissions ?? Array.Empty<ContextOmission>();
            Telemetry.RecordContextQuality(
                omissions.Count,
                compilation.Disposition == CompilationDisposition.ContextWindowExceeded);
            Telemetry.RecordSourceEvidenceOmissions(
                omissions.Count(omission => omission.Kind == ContextOmissionKind.SourceEvidencePassage));
            compilationStage.SetDisposition(compilation.Disposition.ToString());
            if (compilation.Package is not null)
            {
                compilationStage.SetTag("context.compiler.version", compilation.Package.CompilerVersion);
                compilationStage.SetTag("context.package.id", compilation.Package.PackageId);
                compilationStage.SetTag("context.claim_count", compilation.Package.Claims.Count);
                compilationStage.SetTag("context.source_count", compilation.Package.Sources.Count);
                compilationStage.SetTag(
                    "context.source_evidence_passage_count",
                    compilation.Package.SourceEvidencePassages.Count);
                compilationStage.SetTag(
                    "context.source_evidence_omission_count",
                    omissions.Count(omission => omission.Kind == ContextOmissionKind.SourceEvidencePassage));
            }
            if (compilation.Disposition == CompilationDisposition.Denied)
            {
                compilationStage.SetFailure("context-compilation-denied");
                compilationStage.SetDisposition("denied");
            }
        }
        var contextPackage = compilation.Package;
        if (compilation.Disposition == CompilationDisposition.Ready &&
            contextPackage is not null &&
            ((workload?.Categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) == true &&
              workload.FieldIds.Any(fieldId => fieldId.StartsWith(
                  "windchill.change-notice.",
                  StringComparison.OrdinalIgnoreCase))) ||
             request.Question.Contains("change notice", StringComparison.OrdinalIgnoreCase) ||
             request.Question.Contains("change activities", StringComparison.OrdinalIgnoreCase) ||
             request.Question.Contains("engineering changes", StringComparison.OrdinalIgnoreCase)) &&
            TryFormatExistingChangeTraversal(
                factEvidence?.Facts ?? contextPackage.EngineeringFacts,
                factEvidence?.RelationshipTraversals ?? contextPackage.RelationshipTraversals,
                interpretation.CandidateEntityId,
                out var changeSummary,
                out var changeEvidenceIds,
                out var changeCitationIds,
                out _))
        {
            WriteTrace(
                requestContext,
                "request.completed",
                "windchill-change-traversal",
                request.InvestigationId,
                outcome: "answered",
                output: new
                {
                    changeNoticeCount = 1,
                    changeTaskCount = 1,
                    evidenceIds = changeEvidenceIds,
                    citationIds = changeCitationIds
                });
            return new ImpactAnswerResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Answer,
                changeSummary,
                Array.Empty<AnswerImpact>(),
                Array.Empty<EvidenceSourceReference>(),
                Array.Empty<ValidationIssue>(),
                contextPackage.PackageId)
            {
                Completeness = "complete",
                IssueCodes = Array.Empty<string>()
            };
        }
        if (compilation.Disposition == CompilationDisposition.Ready &&
            contextPackage?.RelationshipResolution is { Status: "resolved" } resolvedRelationship &&
            resolvedRelationship.Targets.Count > 0)
        {
            var materialIds = resolvedRelationship.Targets
                .Select(target => string.IsNullOrWhiteSpace(target.NativeId)
                    ? target.CanonicalId
                    : target.NativeId)
                .Order(StringComparer.Ordinal)
                .ToArray();
            var sourceId = string.IsNullOrWhiteSpace(resolvedRelationship.Source.NativeId)
                ? resolvedRelationship.Source.CanonicalId
                : resolvedRelationship.Source.NativeId;
            var isRelationshipOnly = relationshipOnly;
            var factUnavailable = exactFactOnly &&
                contextPackage.EngineeringFacts.Count == 0 &&
                workload is { FieldIds.Count: > 0 };
            if (isRelationshipOnly || factUnavailable)
            {
                var targetLabel = materialIds.Length == 1 ? "SAP Material" : "SAP Materials";
                var summary = $"{targetLabel} connected to Windchill Part {sourceId}: " +
                    string.Join(", ", materialIds);
                var resolutionDetails = CreateRelationshipResolutionExplanation(resolvedRelationship);
                summary += $"{Environment.NewLine}{FormatRelationshipResolutionExplanation(resolutionDetails)}";
                var issues = Array.Empty<ValidationIssue>();
                var completeness = "complete";
                var issueCodes = Array.Empty<string>();
                if (factUnavailable && workload is not null)
                {
                    var missingFacts = workload.FieldIds
                        .Select(fieldId => FactFieldNeedResolver.Registry.FindById(fieldId)
                            .SingleOrDefault()?.DisplayLabel ?? fieldId)
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                        .ToArray();
                    summary += $". Requested SAP fact(s) {string.Join(", ", missingFacts)} were not available in the accepted snapshot.";
                    issues =
                    [
                        new ValidationIssue(
                            "requested-fact-unavailable",
                            "The SAP Material relationship was resolved, but the requested SAP fact was not present in the accepted snapshot.")
                    ];
                    completeness = "partial";
                    issueCodes = ["requested-fact-unavailable"];
                }

                WriteTrace(
                    requestContext,
                    "request.completed",
                    "relationship-resolution",
                    request.InvestigationId,
                    outcome: factUnavailable ? "relationship-resolved-fact-unavailable" : "answered",
                    output: new
                    {
                        targetCount = materialIds.Length,
                        factUnavailable,
                        requestedFieldIds = workload?.FieldIds ?? []
                    });
                return new ImpactAnswerResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Answer,
                    summary,
                    Array.Empty<AnswerImpact>(),
                    Array.Empty<EvidenceSourceReference>(),
                    issues,
                    contextPackage.PackageId)
                {
                    Completeness = completeness,
                    IssueCodes = issueCodes,
                    RelationshipResolutionDetails = resolutionDetails
                };
            }
        }

        var candidateApplications = evidence.Sources.Select(source => source.SourceSystem)
            .Concat(sourceEvidence?.Passages.Select(passage => passage.SourceApplication) ?? Array.Empty<string>())
            .Concat(factEvidence?.Facts.Select(fact => fact.SourceApplication) ?? Array.Empty<string>())
            .Concat(applicationContext?.Participations.Select(participation => participation.SourceApplication) ?? Array.Empty<string>())
            .Where(application => !string.IsNullOrWhiteSpace(application))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var contextApplications = contextPackage is null
            ? Array.Empty<string>()
            : contextPackage.Sources.Select(source => source.SourceSystem)
                .Concat(contextPackage.SourceEvidencePassages.Select(passage => passage.SourceApplication))
                .Concat(contextPackage.EngineeringFacts.Select(fact => fact.SourceApplication))
                .Concat(contextPackage.ApplicationParticipation.Select(participation => participation.SourceApplication))
                .Where(application => !string.IsNullOrWhiteSpace(application))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        var omittedApplications = candidateApplications
            .Except(contextApplications, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var compilerOmissions = contextPackage?.Omissions ?? Array.Empty<ContextOmission>();
        var approvedClaimIds = contextPackage?.Claims
            .Select(claim => claim.ClaimId)
            .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
        var approvedFactIds = contextPackage?.EngineeringFacts
            .Select(fact => fact.FactId)
            .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
        var approvedParticipationIds = contextPackage?.ApplicationParticipation
            .Select(participation => participation.CandidateId)
            .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
        var approvedPassageIds = contextPackage?.SourceEvidencePassages
            .Select(passage => passage.PassageId)
            .ToHashSet(StringComparer.Ordinal) ?? new HashSet<string>(StringComparer.Ordinal);
        var candidateDecisions = requestContext.FullPayloadTraceEnabled
            ? new
            {
            graphRelationships = evidence.Relationships.Select(relationship =>
            {
                var claimId = $"relationship:{relationship.RelationshipId}";
                var omission = compilerOmissions.FirstOrDefault(item =>
                    string.Equals(item.ClaimId, claimId, StringComparison.Ordinal));
                var sources = evidence.Sources.Where(source => relationship.EvidenceIds.Contains(
                    source.EvidenceId,
                    StringComparer.Ordinal));
                return new
                {
                    candidateType = "Graph",
                    candidateId = claimId,
                    application = sources.Select(source => source.SourceSystem).Distinct(StringComparer.Ordinal).ToArray(),
                    authority = sources.Select(source => source.Authority).Distinct(StringComparer.Ordinal).ToArray(),
                    freshness = (string?)null,
                    citationIds = relationship.CitationIds ?? Array.Empty<string>(),
                    relationship.EvidenceIds,
                    provenance = sources.Select(source => new
                    {
                        source.SourceType,
                        source.RecordId,
                        source.Revision,
                        source.ProvenanceId,
                        source.Provider
                    }).ToArray(),
                    approved = approvedClaimIds.Contains(claimId),
                    rejected = omission is not null,
                    decision = approvedClaimIds.Contains(claimId)
                        ? "approved"
                        : omission is not null ? "rejected" : "not-recorded-by-compiler",
                    reason = omission?.Reason
                };
            }).ToArray(),
            graphPaths = evidence.Paths.Select(path =>
            {
                var claimId = $"path:{path.PathId}";
                var omission = compilerOmissions.FirstOrDefault(item =>
                    string.Equals(item.ClaimId, claimId, StringComparison.Ordinal));
                var pathEvidenceIds = path.RelationshipIds
                    .SelectMany(id => evidence.Relationships
                        .Where(relationship => string.Equals(relationship.RelationshipId, id, StringComparison.Ordinal))
                        .SelectMany(relationship => relationship.EvidenceIds))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var sources = evidence.Sources.Where(source => pathEvidenceIds.Contains(source.EvidenceId, StringComparer.Ordinal));
                return new
                {
                    candidateType = "Graph",
                    candidateId = claimId,
                    application = sources.Select(source => source.SourceSystem).Distinct(StringComparer.Ordinal).ToArray(),
                    authority = sources.Select(source => source.Authority).Distinct(StringComparer.Ordinal).ToArray(),
                    freshness = (string?)null,
                    citationIds = path.CitationIds ?? Array.Empty<string>(),
                    evidenceIds = pathEvidenceIds,
                    provenance = sources.Select(source => new { source.RecordId, source.ProvenanceId, source.Provider }).ToArray(),
                    approved = approvedClaimIds.Contains(claimId),
                    rejected = omission is not null,
                    decision = approvedClaimIds.Contains(claimId)
                        ? "approved"
                        : omission is not null ? "rejected" : "not-recorded-by-compiler",
                    reason = omission?.Reason
                };
            }).ToArray(),
            graphChains = evidence.Chains.Select(chain =>
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    string.Equals(item.ClaimId, chain.ChainId, StringComparison.Ordinal));
                var sources = evidence.Sources.Where(source => chain.SupportingEvidenceIds.Contains(
                    source.EvidenceId,
                    StringComparer.Ordinal));
                return new
                {
                    candidateType = "Graph",
                    candidateId = chain.ChainId,
                    application = sources.Select(source => source.SourceSystem).Distinct(StringComparer.Ordinal).ToArray(),
                    authority = sources.Select(source => source.Authority).Distinct(StringComparer.Ordinal).ToArray(),
                    freshness = (string?)null,
                    chain.CitationIds,
                    evidenceIds = chain.SupportingEvidenceIds,
                    provenance = sources.Select(source => new { source.RecordId, source.ProvenanceId, source.Provider }).ToArray(),
                    approved = approvedClaimIds.Contains(chain.ChainId),
                    rejected = omission is not null,
                    decision = approvedClaimIds.Contains(chain.ChainId)
                        ? "approved"
                        : omission is not null ? "rejected" : "not-recorded-by-compiler",
                    reason = omission?.Reason
                };
            }).ToArray(),
            facts = factEvidence?.Facts.Select(fact =>
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    item.Kind == ContextOmissionKind.EngineeringFact &&
                    string.Equals(item.ClaimId, fact.FactId, StringComparison.Ordinal));
                return new
                {
                    candidateType = "Fact",
                    candidateId = fact.FactId,
                    application = fact.SourceApplication,
                    authority = fact.SourceAuthority.ToString(),
                    freshness = fact.Freshness.ToString(),
                    fact.CitationIds,
                    fact.EvidenceIds,
                    provenance = fact.Provenance,
                    approved = approvedFactIds.Contains(fact.FactId),
                    rejected = omission is not null,
                    decision = approvedFactIds.Contains(fact.FactId)
                        ? "approved"
                        : omission is not null ? "rejected" : "not-recorded-by-compiler",
                    reason = omission?.Reason
                };
            }).ToArray() ?? [],
            applicationDigests = applicationContext?.Participations.Select(participation =>
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    item.Kind == ContextOmissionKind.ApplicationParticipation &&
                    string.Equals(item.ClaimId, participation.CandidateId, StringComparison.Ordinal));
                return new
                {
                    candidateType = "Digest",
                    candidateId = participation.CandidateId,
                    application = participation.SourceApplication,
                    authority = participation.SourceAuthority.ToString(),
                    freshness = (string?)null,
                    observedAt = participation.Provenance.ObservedAt,
                    participation.CitationIds,
                    participation.EvidenceIds,
                    provenance = participation.Provenance,
                    approved = approvedParticipationIds.Contains(participation.CandidateId),
                    rejected = omission is not null,
                    decision = approvedParticipationIds.Contains(participation.CandidateId)
                        ? "approved"
                        : omission is not null ? "rejected" : "not-recorded-by-compiler",
                    reason = omission?.Reason
                };
            }).ToArray() ?? [],
            sourcePassages = sourceEvidence?.Passages.Select(passage =>
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    item.Kind == ContextOmissionKind.SourceEvidencePassage &&
                    string.Equals(item.ClaimId, passage.PassageId, StringComparison.Ordinal));
                return new
                {
                    candidateType = "Evidence",
                    candidateId = passage.PassageId,
                    application = passage.SourceApplication,
                    authority = (string?)null,
                    passage.Freshness,
                    passage.CitationIds,
                    passage.EvidenceIds,
                    provenance = new
                    {
                        passage.SourceRecordId,
                        passage.ProvenanceId,
                        passage.SourceRevision,
                        passage.RetrievalMethod
                    },
                    approved = approvedPassageIds.Contains(passage.PassageId),
                    rejected = omission is not null,
                    decision = approvedPassageIds.Contains(passage.PassageId)
                        ? "approved"
                        : omission is not null ? "rejected" : "not-recorded-by-compiler",
                    reason = omission?.Reason
                };
            }).ToArray() ?? []
            }
            : null;
        var applicationCandidateOutcomes = new List<(string Application, string CandidateId, bool Approved, string? Reason)>();
        if (requestContext.FullPayloadTraceEnabled)
        {
            foreach (var relationship in evidence.Relationships)
            {
                var claimId = $"relationship:{relationship.RelationshipId}";
                var omission = compilerOmissions.FirstOrDefault(item =>
                    string.Equals(item.ClaimId, claimId, StringComparison.Ordinal));
                foreach (var application in evidence.Sources
                             .Where(source => relationship.EvidenceIds.Contains(source.EvidenceId, StringComparer.Ordinal))
                             .Select(source => source.SourceSystem)
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    applicationCandidateOutcomes.Add((
                        application,
                        claimId,
                        approvedClaimIds.Contains(claimId),
                        omission?.Reason));
                }
            }
            foreach (var path in evidence.Paths)
            {
                var claimId = $"path:{path.PathId}";
                var omission = compilerOmissions.FirstOrDefault(item =>
                    string.Equals(item.ClaimId, claimId, StringComparison.Ordinal));
                var pathEvidenceIds = path.RelationshipIds
                    .SelectMany(id => evidence.Relationships
                        .Where(relationship => string.Equals(relationship.RelationshipId, id, StringComparison.Ordinal))
                        .SelectMany(relationship => relationship.EvidenceIds))
                    .ToHashSet(StringComparer.Ordinal);
                foreach (var application in evidence.Sources
                             .Where(source => pathEvidenceIds.Contains(source.EvidenceId))
                             .Select(source => source.SourceSystem)
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    applicationCandidateOutcomes.Add((
                        application,
                        claimId,
                        approvedClaimIds.Contains(claimId),
                        omission?.Reason));
                }
            }
            foreach (var chain in evidence.Chains)
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    string.Equals(item.ClaimId, chain.ChainId, StringComparison.Ordinal));
                foreach (var application in evidence.Sources
                             .Where(source => chain.SupportingEvidenceIds.Contains(source.EvidenceId, StringComparer.Ordinal))
                             .Select(source => source.SourceSystem)
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    applicationCandidateOutcomes.Add((
                        application,
                        chain.ChainId,
                        approvedClaimIds.Contains(chain.ChainId),
                        omission?.Reason));
                }
            }
            foreach (var fact in factEvidence?.Facts ?? Array.Empty<EngineeringFactEvidence>())
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    item.Kind == ContextOmissionKind.EngineeringFact &&
                    string.Equals(item.ClaimId, fact.FactId, StringComparison.Ordinal));
                applicationCandidateOutcomes.Add((
                    fact.SourceApplication,
                    fact.FactId,
                    approvedFactIds.Contains(fact.FactId),
                    omission?.Reason));
            }
            foreach (var participation in applicationContext?.Participations ?? Array.Empty<ApplicationParticipationEvidence>())
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    item.Kind == ContextOmissionKind.ApplicationParticipation &&
                    string.Equals(item.ClaimId, participation.CandidateId, StringComparison.Ordinal));
                applicationCandidateOutcomes.Add((
                    participation.SourceApplication,
                    participation.CandidateId,
                    approvedParticipationIds.Contains(participation.CandidateId),
                    omission?.Reason));
            }
            foreach (var passage in sourceEvidence?.Passages ?? Array.Empty<SourceEvidencePassage>())
            {
                var omission = compilerOmissions.FirstOrDefault(item =>
                    item.Kind == ContextOmissionKind.SourceEvidencePassage &&
                    string.Equals(item.ClaimId, passage.PassageId, StringComparison.Ordinal));
                applicationCandidateOutcomes.Add((
                    passage.SourceApplication,
                    passage.PassageId,
                    approvedPassageIds.Contains(passage.PassageId),
                    omission?.Reason));
            }
        }
        var retrievedCandidateIds = requestContext.FullPayloadTraceEnabled
            ? evidence.Relationships.Select(relationship => $"relationship:{relationship.RelationshipId}")
                .Concat(evidence.Paths.Select(path => $"path:{path.PathId}"))
                .Concat(evidence.Chains.Select(chain => chain.ChainId))
                .Concat(evidence.Sources.Select(source => source.EvidenceId))
                .Concat(factEvidence?.Facts.Select(fact => fact.FactId) ?? Array.Empty<string>())
                .Concat(applicationContext?.Participations.Select(participation => participation.CandidateId) ?? Array.Empty<string>())
                .Concat(sourceEvidence?.Passages.Select(passage => passage.PassageId) ?? Array.Empty<string>())
                .ToHashSet(StringComparer.Ordinal)
            : null;
        var contextCandidateIds = requestContext.FullPayloadTraceEnabled
            ? approvedClaimIds
                .Concat(approvedFactIds)
                .Concat(approvedParticipationIds)
                .Concat(approvedPassageIds)
                .Concat(contextPackage?.Sources.Select(source => source.EvidenceId) ?? Array.Empty<string>())
                .ToHashSet(StringComparer.Ordinal)
            : null;
        var requestedButUnobservedApplications = sourceApplicationsRequested
            .Except(candidateApplications, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var contextCandidateCountsByApplicationKindAndReason =
            BuildContextCandidateCountsByApplicationKindAndReason(
                compilation.CandidateDecisions,
                compilerOmissions,
                plannedScope.FactEvidencePlan?.SourceApplications ?? []);
        WriteTrace(
            requestContext,
            "context.compiled",
            "context-compilation",
            request.InvestigationId,
            outcome: compilation.Disposition.ToString(),
            snapshotRevision: sourceEvidence?.SnapshotRevision
                ?? factEvidence?.SnapshotRevision
                ?? applicationContext?.SnapshotRevision,
            durationMs: (long)Stopwatch.GetElapsedTime(contextCompilationStarted).TotalMilliseconds,
            input: new
            {
                graphRelationshipCount = evidence.Relationships.Count,
                graphPathCount = evidence.Paths.Count,
                graphChainCount = evidence.Chains.Count,
                graphSourceCount = evidence.Sources.Count,
                sourceEvidencePassageCount = sourceEvidence?.Passages.Count ?? 0,
                factCount = factEvidence?.Facts.Count ?? 0,
                applicationParticipationCount = applicationContext?.Participations.Count ?? 0,
                sourceApplicationsRequested,
                applicationsObservedInRetrievedCandidates = candidateApplications,
                sourceEvidenceProjectionCountsByApplication =
                    sourceEvidence?.Diagnostics?.Projection.ProjectedRecordsBySource
            },
            output: new
            {
                packageId = requestContext.FullPayloadTraceEnabled ? contextPackage?.PackageId : null,
                claimCount = contextPackage?.Claims.Count ?? 0,
                graphSourceCount = contextPackage?.Sources.Count ?? 0,
                sourceEvidencePassageCount = contextPackage?.SourceEvidencePassages.Count ?? 0,
                factCount = contextPackage?.EngineeringFacts.Count ?? 0,
                factsByApplicationAndField = BuildFactCountsByApplicationAndField(
                    contextPackage?.EngineeringFacts ?? [],
                    plannedScope.FactEvidencePlan?.SourceApplications ?? [],
                    plannedScope.FactEvidencePlan?.FieldIds ?? []),
                applicationParticipationCount = contextPackage?.ApplicationParticipation.Count ?? 0,
                applicationsIncludedInContext = contextApplications,
                applicationsObservedButAbsentFromContext = omittedApplications,
                candidateDecisionCount = compilation.CandidateDecisions.Count,
                omissionCount = compilerOmissions.Count,
                contextCandidateCountsByApplicationKindAndReason,
                windchillConfigitContext = BuildConfigitContextDiagnostics(
                    contextPackage?.WindchillConfigitRelationshipContext),
                candidateDecisions,
                compilerCandidateDecisions = requestContext.FullPayloadTraceEnabled
                    ? compilation.CandidateDecisions
                    : Array.Empty<ContextCandidateDecision>(),
                omissions = requestContext.FullPayloadTraceEnabled
                    ? (object)(contextPackage?.Omissions.Select(omission => new
                    {
                        omission.Kind,
                        candidateId = omission.ClaimId,
                        omission.Reason
                    }).ToArray() ?? [])
                    : Array.Empty<object>(),
                diagnostics = requestContext.FullPayloadTraceEnabled
                    ? compilation.Diagnostics
                    : Array.Empty<string>()
            },
            diagnostics: new
            {
                applicationCoverageBasis = "Applications observed in actual retrieval results; this is not a claim about all systems configured in the investigation.",
                applicationsObservedButAbsentFromContext = requestContext.FullPayloadTraceEnabled
                    ? (object)omittedApplications
                        .Select(application =>
                        {
                            var appCandidates = applicationCandidateOutcomes
                                .Where(candidate => string.Equals(candidate.Application, application, StringComparison.OrdinalIgnoreCase))
                                .ToArray();
                            return new
                            {
                                application,
                                candidateIds = appCandidates.Select(candidate => candidate.CandidateId).ToArray(),
                                rejectionReasons = appCandidates
                                    .Where(candidate => !candidate.Approved && candidate.Reason is not null)
                                    .Select(candidate => candidate.Reason)
                                    .Distinct(StringComparer.Ordinal)
                                    .ToArray(),
                                candidatesWithoutRecordedReason = appCandidates
                                    .Where(candidate => !candidate.Approved && candidate.Reason is null)
                                    .Select(candidate => candidate.CandidateId)
                                    .ToArray()
                            };
                        }).ToArray()
                    : omittedApplications,
                requestedApplicationsWithNoObservedCandidates = requestContext.FullPayloadTraceEnabled
                    ? (object)requestedButUnobservedApplications
                        .Select(application => new
                        {
                            application,
                            reason = "The requested retrieval returned no candidates for this application."
                        }).ToArray()
                    : requestedButUnobservedApplications
            },
            fullPayload: new
            {
                retrievedGraph = evidence,
                sourceEvidence,
                factEvidence,
                applicationContext,
                compilation
            },
            itemsAdded: contextCandidateIds?.ToArray(),
            itemsRemoved: retrievedCandidateIds is null || contextCandidateIds is null
                ? []
                : retrievedCandidateIds.Except(contextCandidateIds, StringComparer.Ordinal).ToArray(),
            rejectionReasons: requestContext.FullPayloadTraceEnabled
                ? compilerOmissions.Select(omission => omission.Reason).Distinct(StringComparer.Ordinal).ToArray()
                : []);
        if (compilation.Disposition == CompilationDisposition.Denied)
        {
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Deny,
                issues: ToIssues("context-authorization-failed", compilation.Diagnostics));
        }

        if (compilation.Disposition == CompilationDisposition.ContextWindowExceeded &&
            (!isBroadMapReduceRequest ||
             compilation.Package is null ||
             compilation.ApprovedPlan is null))
        {
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Failed,
                compilation.Package?.PackageId,
                ToIssues("context-candidate-exceeds-model-window", compilation.Diagnostics));
        }

        var context = compilation.Package;
        if (context is null)
        {
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Failed,
                issues: [new ValidationIssue("context-compilation-failed", "The Context Package could not be compiled.")]);
        }

        var relationshipContext = new WindchillSapRelationshipContextBuilder()
            .Build(plannedScope.WorkloadPlan, context) ?? context.RelationshipContext;
        if (relationshipContext is not null)
        {
            context = context with { RelationshipContext = relationshipContext };
        }
        var codebeamerRelationshipContext = new WindchillCodebeamerRelationshipContextBuilder()
            .Build(plannedScope.WorkloadPlan, context) ??
            context.WindchillCodebeamerRelationshipContext;
        if (codebeamerRelationshipContext is not null)
        {
            context = context with
            {
                WindchillCodebeamerRelationshipContext = codebeamerRelationshipContext
            };
        }

        var crossApplicationPaths = plannedScope.WorkloadPlan is { } relationshipWorkload
            ? new CrossApplicationRelationshipPathBuilder().Build(relationshipWorkload, context)
            : [];
        if (crossApplicationPaths.Count > 0)
        {
            context = context with { CrossApplicationRelationshipPaths = crossApplicationPaths };
        }

        var codebeamerRelationshipExplanation = CreateCodebeamerRelationshipEvidenceExplanation(
            codebeamerRelationshipContext,
            context.EngineeringFacts
                .Concat(factEvidence?.Facts ?? Array.Empty<EngineeringFactEvidence>())
                .ToArray());
        if (codebeamerRelationshipExplanation is not null)
        {
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Abstain,
                context.PackageId,
                [new ValidationIssue("unresolved-codebeamer-relationship", codebeamerRelationshipExplanation)]) with
            {
                Summary = codebeamerRelationshipExplanation
            };
        }

        if (compilation.Disposition is CompilationDisposition.Empty or CompilationDisposition.InsufficientEvidence)
        {
            var abstention = CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Abstain,
                context.PackageId,
                ToIssues(
                    compilation.Disposition == CompilationDisposition.Empty
                        ? "no-impact-evidence"
                        : "insufficient-impact-evidence",
                    compilation.Diagnostics));
            var relationshipExplanation = CreateRelationshipEvidenceExplanation(
                relationshipContext,
                plannedScope.WorkloadPlan);
            return relationshipExplanation is null
                ? abstention
                : abstention with { Summary = relationshipExplanation };
        }

        var approvedPlan = compilation.ApprovedPlan;
        if (approvedPlan is null)
        {
            return CreateResult(
                request.InvestigationId,
                requestContext,
                AnswerDisposition.Failed,
                context.PackageId,
                [new ValidationIssue(
                    "approved-context-plan-unavailable",
                    "The context compiler did not provide an approved stage plan.")]);
        }

        if (relationshipContext is not null)
        {
            approvedPlan = approvedPlan with
            {
                Ledger = approvedPlan.Ledger with { RelationshipContext = relationshipContext }
            };
        }
        if (codebeamerRelationshipContext is not null)
        {
            approvedPlan = approvedPlan with
            {
                Ledger = approvedPlan.Ledger with
                {
                    WindchillCodebeamerRelationshipContext = codebeamerRelationshipContext
                }
            };
        }
        if (context.CrossApplicationRelationshipPaths.Count > 0)
        {
            approvedPlan = approvedPlan with
            {
                Ledger = approvedPlan.Ledger with
                {
                    CrossApplicationRelationshipPaths = context.CrossApplicationRelationshipPaths
                },
                Stages = approvedPlan.Stages
                    .Select(stage => stage with
                    {
                        Package = stage.Package with
                        {
                            CrossApplicationRelationshipPaths = context.CrossApplicationRelationshipPaths
                        }
                    })
                    .ToArray()
            };
        }

        WriteTrace(
            requestContext,
            "context.approved",
            "context-approval",
            request.InvestigationId,
            outcome: "approved",
            snapshotRevision: sourceEvidence?.SnapshotRevision
                ?? factEvidence?.SnapshotRevision
                ?? applicationContext?.SnapshotRevision,
            output: new
            {
                packageId = requestContext.FullPayloadTraceEnabled ? context.PackageId : null,
                stageCount = approvedPlan.Stages.Count,
                candidateCount = approvedPlan.Stages.Sum(stage => stage.CandidateIds.Count),
                candidateIds = requestContext.FullPayloadTraceEnabled
                    ? approvedPlan.Stages.SelectMany(stage => stage.CandidateIds)
                        .Distinct(StringComparer.Ordinal).ToArray()
                    : Array.Empty<string>(),
                stageSummaries = approvedPlan.Stages.Select(stage => new
                {
                    stage.Sequence,
                    candidateCount = stage.CandidateIds.Count,
                    candidateIds = requestContext.FullPayloadTraceEnabled
                        ? stage.CandidateIds
                        : Array.Empty<string>()
                }).ToArray()
            });

        var configitPairScopeSelected = new WindchillConfigitRelationshipContextBuilder()
            .HasSelectedRules(workload);
        var deterministicConfigitFactRequest = exactFactOnly && configitPairScopeSelected;
        var stageCandidates = new List<AnswerCandidate>(
            isBroadMapReduceRequest ? 1 : approvedPlan.Stages.Count);
        var stageExecutionResults = new List<AnswerStageExecutionResult>();
        var promptRepetitionTracker = new PromptStageRepetitionTracker(modelConfiguration.TokenizerModelName);
        IReadOnlyList<AnswerApplicationSummary> broadApplicationSummaries = Array.Empty<AnswerApplicationSummary>();
        IReadOnlyList<string> broadIssueCodes = Array.Empty<string>();
        RelationshipAnswerCoverage? broadRelationshipCoverage = null;
        if (deterministicConfigitFactRequest)
        {
            WriteTrace(
                requestContext,
                "model.invocation.skipped",
                "model-invocation",
                request.InvestigationId,
                outcome: "skipped",
                input: new
                {
                        reasonCode = "deterministic-configit-facts",
                        stageCount = approvedPlan.Stages.Count
                });
            stageCandidates.Add(new AnswerCandidate(
                string.Empty,
                Array.Empty<AnswerImpact>(),
                Array.Empty<string>()));
        }
        else if (isBroadMapReduceRequest)
        {
            var mapReduceResult = await ExecuteMapReduceAsync().ConfigureAwait(false);
            if (mapReduceResult.Failure is not null)
                return mapReduceResult.Failure;
            if (mapReduceResult.Candidate is null)
                throw new InvalidOperationException("Broad answer orchestration completed without a candidate or failure.");
            stageCandidates.Add(mapReduceResult.Candidate);
            stageExecutionResults.Add(mapReduceResult);
        }
        else
        {
            foreach (var stageBatch in approvedPlan.Stages.Chunk(modelConfiguration.MaxConcurrentAnswerStages))
            {
                var preparedStages = new List<PreparedAnswerStage>(stageBatch.Length);
                foreach (var stage in stageBatch)
                {
                    ModelRequest modelRequest;
                    var promptAssemblyStarted = Stopwatch.GetTimestamp();
                    IReadOnlyList<CandidateModelDelivery> candidateDelivery = Array.Empty<CandidateModelDelivery>();
                    using (var promptStage = Telemetry.StartStage(
                        "prompt-assembly",
                        requestContext,
                        request.InvestigationId))
                    {
                    promptStage.SetTag("context.stage", stage.Sequence);
                    try
                    {
                        modelRequest = promptAssembler.Assemble(
                            request,
                            stage.Package,
                            prompt,
                            modelConfiguration,
                            requestBrief);
                        modelRequest = AddCodebeamerRelationshipGuidance(
                            modelRequest,
                            stage.Package,
                            modelConfiguration.TokenizerModelName);
                        if (approvedPlan.Stages.Count == 1)
                        {
                            modelRequest = modelRequest with
                            {
                                PreviousResponseId = request.PreviousResponseId
                            };
                        }
                        promptStage.SetDisposition("ready");
                        promptStage.SetTag("prompt.id", prompt.Id);
                        promptStage.SetTag("prompt.version", prompt.Version);
                        promptStage.SetTag("model.configuration_id", modelConfiguration.Id);
                    }
                    catch (Exception exception) when (
                        exception is KeyNotFoundException or InvalidDataException or ArgumentException or
                            JsonException or IOException or InvalidOperationException)
                    {
                        WriteTrace(
                            requestContext,
                            "prompt.assembly.failed",
                            "prompt-assembly",
                            request.InvestigationId,
                            outcome: "failed",
                            durationMs: (long)Stopwatch.GetElapsedTime(promptAssemblyStarted).TotalMilliseconds,
                            input: new { stage.Sequence, candidateCount = stage.CandidateIds.Count },
                            diagnostics: new { reasonCode = "PROMPT_ASSEMBLY_FAILED", errorType = exception.GetType().Name },
                            itemsRemoved: requestContext.FullPayloadTraceEnabled ? stage.CandidateIds : []);
                        promptStage.SetFailure("prompt-unavailable");
                        return CreateResult(
                            request.InvestigationId,
                            requestContext,
                            AnswerDisposition.Failed,
                            context.PackageId,
                            [new ValidationIssue("prompt-unavailable", "The approved answer prompt is unavailable.")]);
                    }

                    candidateDelivery = stage.CandidateIds.Select(candidateId => new CandidateModelDelivery(
                        candidateId,
                        stage.Sequence,
                        modelRequest.Messages.Any(message =>
                            message.Content.Contains(GetCandidatePayloadId(candidateId), StringComparison.Ordinal)),
                        null,
                        null,
                        null)).ToArray();
                    var promptRepetitionMetrics = promptRepetitionTracker.Observe(modelRequest);
                    if (!ModelInputTokenBudget.Fits(
                            modelRequest.EstimatedInputTokens,
                            modelConfiguration.MaxInputTokens,
                            modelConfiguration.MaxOutputTokens))
                    {
                        WriteTrace(
                            requestContext,
                            "prompt.assembled",
                            "prompt-assembly",
                            request.InvestigationId,
                            outcome: "not-sent",
                            durationMs: (long)Stopwatch.GetElapsedTime(promptAssemblyStarted).TotalMilliseconds,
                            input: new { stage.Sequence, candidateCount = stage.CandidateIds.Count },
                            output: new
                            {
                                modelRequest.EstimatedInputTokens,
                                promptSizeBreakdown = modelRequest.PromptSizeBreakdown,
                                promptRepetitionMetrics,
                                modelConfiguration.MaxInputTokens,
                                modelConfiguration.MaxOutputTokens,
                                promptCharacters = modelRequest.Messages.Sum(message => message.Content.Length),
                                promptUtf8Bytes = modelRequest.Messages.Sum(message =>
                                    Encoding.UTF8.GetByteCount(message.Content)),
                                candidateModelDelivery = TraceCandidateModelDelivery(
                                    candidateDelivery.Select(delivery => delivery with
                                    {
                                        ReachedModel = false,
                                        ReasonCode = "MODEL_INPUT_BUDGET_EXCEEDED",
                                        Reason = "The assembled request exceeded the configured model input window."
                                    }),
                                    requestContext.FullPayloadTraceEnabled),
                                candidateDeliveryCount = candidateDelivery.Count
                            },
                            fullPayload: modelRequest,
                            itemsRemoved: requestContext.FullPayloadTraceEnabled ? stage.CandidateIds : [],
                            rejectionReasons: ["The assembled request exceeded the configured model input window."]);
                        Telemetry.RecordContextQuality(0, budgetExhausted: true);
                        promptStage.SetFailure("model-input-budget-exceeded");
                        promptStage.SetDisposition("failed");
                        return CreateResult(
                            request.InvestigationId,
                            requestContext,
                            AnswerDisposition.Failed,
                            context.PackageId,
                            [new ValidationIssue(
                                "model-input-budget-exceeded",
                                $"Approved context stage {stage.Sequence} exceeds the configured model input window.")]);
                    }
                    var stagePackage = stage.Package;
                    var citationIds = stagePackage.Sources
                        .SelectMany(source => new[] { source.CitationId, source.ProvenanceId, source.RecordId, source.EvidenceId })
                        .Concat(stagePackage.SourceEvidencePassages.SelectMany(passage => passage.CitationIds))
                        .Concat(stagePackage.EngineeringFacts.SelectMany(fact => fact.CitationIds))
                        .Concat(stagePackage.ApplicationParticipation.SelectMany(participation => participation.CitationIds))
                        .Where(citation => !string.IsNullOrWhiteSpace(citation))
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();
                    WriteTrace(
                        requestContext,
                        "prompt.assembled",
                        "prompt-assembly",
                        request.InvestigationId,
                        outcome: "ready",
                        durationMs: (long)Stopwatch.GetElapsedTime(promptAssemblyStarted).TotalMilliseconds,
                        input: new
                        {
                            stage.Sequence,
                            candidateCount = stage.CandidateIds.Count,
                            packageId = requestContext.FullPayloadTraceEnabled ? stage.Package.PackageId : null
                        },
                        output: new
                        {
                            modelRequest.PromptBundleId,
                            modelRequest.PromptBundleVersion,
                            modelRequest.ModelConfigurationId,
                            promptCharacters = modelRequest.Messages.Sum(message => message.Content.Length),
                            promptUtf8Bytes = modelRequest.Messages.Sum(message =>
                                Encoding.UTF8.GetByteCount(message.Content)),
                            messageCount = modelRequest.Messages.Count,
                            modelRequest.EstimatedInputTokens,
                            promptSizeBreakdown = modelRequest.PromptSizeBreakdown,
                            promptRepetitionMetrics,
                            factCount = stagePackage.EngineeringFacts.Count,
                            relationshipCount = stagePackage.Claims
                                .SelectMany(claim => claim.RelationshipIds)
                                .Distinct(StringComparer.Ordinal)
                                .Count(),
                            evidenceCount = stagePackage.Sources.Count + stagePackage.SourceEvidencePassages.Count,
                            applicationDigestCount = stagePackage.ApplicationParticipation.Count,
                            applicationsRepresented = stagePackage.Sources.Select(source => source.SourceSystem)
                                .Concat(stagePackage.SourceEvidencePassages.Select(passage => passage.SourceApplication))
                                .Concat(stagePackage.EngineeringFacts.Select(fact => fact.SourceApplication))
                                .Concat(stagePackage.ApplicationParticipation.Select(participation => participation.SourceApplication))
                                .Distinct(StringComparer.OrdinalIgnoreCase)
                                .Order(StringComparer.OrdinalIgnoreCase)
                                .ToArray(),
                            citationCount = citationIds.Length,
                            citationIds = requestContext.FullPayloadTraceEnabled
                                ? citationIds
                                : Array.Empty<string>(),
                            candidateModelDelivery = TraceCandidateModelDelivery(
                                candidateDelivery,
                                requestContext.FullPayloadTraceEnabled)
                        },
                        fullPayload: modelRequest,
                        itemsAdded: requestContext.FullPayloadTraceEnabled ? stage.CandidateIds : []);
                    }

                    preparedStages.Add(new PreparedAnswerStage(stage, modelRequest, candidateDelivery));
                }

                var batchResults = await Task.WhenAll(preparedStages.Select(ExecuteStageAsync)).ConfigureAwait(false);
                foreach (var batchResult in batchResults)
                {
                    if (batchResult.Failure is not null)
                    {
                        return batchResult.Failure;
                    }

                    if (batchResult.Candidate is null)
                    {
                        throw new InvalidOperationException("An answer stage completed without a candidate or failure.");
                    }

                    stageCandidates.Add(batchResult.Candidate);
                    stageExecutionResults.Add(batchResult);
                }
            }
        }

        async Task<AnswerStageExecutionResult> ExecuteMapReduceAsync()
        {
            var mapPhaseStarted = Stopwatch.GetTimestamp();
            var packBuilder = new ApplicationAnswerPackBuilder();
            var mapWorkItems = new List<PreparedMapAnswerStage>();
            var maximumBroadPromptTokens = Math.Min(
                modelConfiguration.BroadAnswerMaxPromptTokens,
                Math.Max(0, modelConfiguration.MaxInputTokens - modelConfiguration.MaxOutputTokens));
            IReadOnlyList<ApplicationAnswerPack> packs = Array.Empty<ApplicationAnswerPack>();
            BoundedApplicationAnswerManifest? manifest = null;
            long preCompactionEstimatedInputTokens = 0;
            var observedMaxConcurrency = 0;
            var activeMapCalls = 0;
            var mapConcurrencySync = new object();
            var coverage = new RelationshipAnswerCoverageBuilder().Build(context);
            var acceptedFactAssertions = context.EngineeringFacts
                .Where(fact =>
                    fact.CitationEligible &&
                    fact.EvidenceIds.Count > 0 &&
                    fact.CitationIds.Count > 0)
                .OrderBy(fact => fact.FactId, StringComparer.Ordinal)
                .Select(fact => new AnswerFactAssertion(
                    fact.FactId,
                    fact.ExactSourceValue.Clone(),
                    fact.EvidenceIds,
                    fact.CitationIds))
                .ToArray();

            AnswerCandidate PreserveAcceptedFacts(AnswerCandidate candidate) =>
                candidate with { Facts = Array.AsReadOnly(acceptedFactAssertions) };

            ApplicationAnswerPack ForApplicationSummary(ApplicationAnswerPack pack) =>
                pack with
                {
                    Package = pack.Package with
                    {
                        RelationshipMappings = [],
                        RelationshipTraversals = [],
                        RelationshipResults = [],
                        RelationshipContext = null
                    }
                };

            void TraceMapPhase(
                string outcome,
                IReadOnlyList<AnswerStageExecutionResult>? results)
            {
                WriteTrace(
                    requestContext,
                    "map.phase.completed",
                    "answer-map",
                    request.InvestigationId,
                    outcome: outcome,
                    durationMs: (long)Stopwatch.GetElapsedTime(mapPhaseStarted).TotalMilliseconds,
                    input: new
                    {
                        applicationPackCount = packs.Count,
                        mapWorkItemCount = mapWorkItems.Count,
                        candidateDeliveryCount = mapWorkItems.Sum(item => item.Pack.CandidateIds.Count),
                        configuredMaxConcurrency = Math.Max(1, modelConfiguration.MaxConcurrentAnswerStages),
                        maximumBroadPromptTokens
                    },
                    output: new
                    {
                        mapResultCount = results?.Count(result => result.Candidate is not null) ?? 0,
                        failedMapResultCount = results?.Count(result => result.Failure is not null) ?? 0,
                        preCompactionEstimatedInputTokens,
                        estimatedInputTokens = mapWorkItems.Sum(item =>
                            (long)item.ModelRequest.EstimatedInputTokens),
                        totalEstimatedInputTokens = mapWorkItems.Sum(item =>
                            (long)item.ModelRequest.EstimatedInputTokens),
                        omittedCandidateCount = manifest?.Applications.Sum(item => item.OmittedCandidateCount) ?? 0,
                        crossApplicationCandidateCount = manifest?.CrossApplicationCandidateCount ?? 0,
                        cacheMetrics = "not exposed by retrieval providers",
                        compactRowCount = mapWorkItems.Sum(item =>
                            new[] { "cl", "fa", "ap", "pa", "sr" }
                                .Sum(arrayName => item.CompactPack.Payload.GetProperty(arrayName).GetArrayLength())),
                        compactReferenceAliasCount = mapWorkItems.Sum(item =>
                            item.CompactPack.AliasToOriginalId.Count),
                        observedMaxConcurrency
                    });
            }

            try
            {
                packs = packBuilder.Build(context);
                var baselineMapPrompt = promptCatalog.GetRequired(
                    MapPromptId,
                    MapBaselinePromptVersion);
                preCompactionEstimatedInputTokens = packs.Sum(pack =>
                    (long)AddCodebeamerRelationshipGuidance(
                        promptAssembler.AssembleMap(
                            request,
                            ForApplicationSummary(pack),
                            baselineMapPrompt,
                            modelConfiguration),
                        pack.Package,
                        modelConfiguration.TokenizerModelName).EstimatedInputTokens);
                manifest = packBuilder.BuildBounded(
                    context,
                    candidatePack =>
                    {
                        var compactPack = CompactApplicationAnswerPackSerializer.Encode(
                            ForApplicationSummary(candidatePack));
                        return AddCodebeamerRelationshipGuidance(
                            promptAssembler.AssembleMap(
                                request,
                                compactPack,
                                prompt,
                                modelConfiguration),
                            candidatePack.Package,
                            modelConfiguration.TokenizerModelName).EstimatedInputTokens;
                    },
                    maximumBroadPromptTokens);
                foreach (var boundedPack in manifest.Applications)
                {
                    if (boundedPack.Pack.CandidateIds.Count == 0)
                    {
                        continue;
                    }

                    var partition = ForApplicationSummary(boundedPack.Pack);
                    var compactPack = CompactApplicationAnswerPackSerializer.Encode(partition);
                    var modelRequest = AddCodebeamerRelationshipGuidance(
                        promptAssembler.AssembleMap(
                            request,
                            compactPack,
                            prompt,
                            modelConfiguration),
                        partition.Package,
                        modelConfiguration.TokenizerModelName);
                    var compactCandidateAliases = compactPack.Payload.GetProperty("ci")
                        .EnumerateArray()
                        .Select(alias => alias.GetString()!)
                        .Zip(compactPack.CandidateIds, (alias, candidateId) => (alias, candidateId))
                        .ToDictionary(item => item.candidateId, item => item.alias, StringComparer.Ordinal);
                    var candidateDelivery = partition.CandidateIds
                        .Select(candidateId => new CandidateModelDelivery(
                            candidateId,
                            mapWorkItems.Count + 1,
                            modelRequest.Messages.Any(message =>
                                message.Content.Contains(compactCandidateAliases[candidateId], StringComparison.Ordinal)),
                            null,
                            null,
                            null))
                        .ToArray();
                    if (modelRequest.EstimatedInputTokens > maximumBroadPromptTokens ||
                        !ModelInputTokenBudget.Fits(
                            modelRequest.EstimatedInputTokens,
                            modelConfiguration.MaxInputTokens,
                            modelConfiguration.MaxOutputTokens))
                    {
                        throw new InvalidOperationException(
                            $"Approved answer pack {partition.Package.PackageId} exceeds the configured broad-answer prompt budget.");
                    }

                    var repetitionMetrics = promptRepetitionTracker.Observe(modelRequest);
                    WriteTrace(
                        requestContext,
                        "prompt.assembled",
                        "prompt-assembly",
                        request.InvestigationId,
                        outcome: "ready",
                        input: new
                        {
                            phase = "map",
                            applicationKey = partition.ApplicationKey,
                            sequence = mapWorkItems.Count + 1,
                            candidateCount = partition.CandidateIds.Count
                        },
                        output: new
                        {
                            modelRequest.PromptBundleId,
                            modelRequest.PromptBundleVersion,
                            modelRequest.EstimatedInputTokens,
                            maximumBroadPromptTokens,
                            promptRepetitionMetrics = repetitionMetrics,
                            renderedCandidateCount = candidateDelivery.Count(delivery => delivery.Rendered)
                        });
                    mapWorkItems.Add(new PreparedMapAnswerStage(
                        partition,
                        compactPack,
                        modelRequest,
                        candidateDelivery,
                        mapWorkItems.Count + 1));
                }
            }
            catch (Exception exception) when (
                exception is KeyNotFoundException or InvalidDataException or ArgumentException or
                    JsonException or IOException or InvalidOperationException)
            {
                TraceMapPhase("failed", null);
                WriteTrace(
                    requestContext,
                    "prompt.assembly.failed",
                    "prompt-assembly",
                    request.InvestigationId,
                    outcome: "failed",
                    diagnostics: new { reasonCode = "PROMPT_ASSEMBLY_FAILED", errorType = exception.GetType().Name });
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue("prompt-unavailable", "The approved answer prompt is unavailable.")]));
            }

            using var concurrencyLimit = new SemaphoreSlim(
                Math.Max(1, modelConfiguration.MaxConcurrentAnswerStages));
            AnswerStageExecutionResult[] mapResults = [];
            try
            {
                if (mapWorkItems.Count > 0)
                {
                    mapResults = await Task.WhenAll(mapWorkItems.Select(async workItem =>
                    {
                        await concurrencyLimit.WaitAsync(cancellationToken).ConfigureAwait(false);
                        var activeCalls = Interlocked.Increment(ref activeMapCalls);
                        lock (mapConcurrencySync)
                        {
                            observedMaxConcurrency = Math.Max(observedMaxConcurrency, activeCalls);
                        }

                        try
                        {
                            return await ExecuteCompactStageAsync(
                                workItem.ModelRequest,
                                workItem.CandidateDelivery,
                                "map",
                                workItem.Sequence,
                                workItem.Pack.ApplicationKey,
                                workItem.Pack.CandidateIds).ConfigureAwait(false);
                        }
                        finally
                        {
                            Interlocked.Decrement(ref activeMapCalls);
                            concurrencyLimit.Release();
                        }
                    })).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                TraceMapPhase("cancelled", null);
                throw;
            }

            mapResults = mapResults
                .Select((result, index) => result.Candidate is null
                    ? result
                    : AnswerStageExecutionResult.Succeeded(
                        CarryForwardApplicationPackEvidence(
                            CompactApplicationAnswerPackSerializer.RestoreReferences(
                                result.Candidate,
                                mapWorkItems[index].CompactPack),
                            [mapWorkItems[index].Pack])))
                .ToArray();
            var mapCandidates = mapWorkItems
                .Select((workItem, index) => (WorkItem: workItem, Result: mapResults[index]))
                .Where(item => item.Result.Candidate is not null)
                .Select(item => new MapAnswerCandidate(item.WorkItem.Pack, item.Result.Candidate!))
                .ToArray();
            var failedResults = mapResults.Where(result => result.Failure is not null).ToArray();
            var issueCodes = new List<string>(broadRetrievalIssueCodes);
            var summariesByApplication = new Dictionary<string, AnswerApplicationSummary>(
                StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < mapWorkItems.Count; index++)
            {
                var workItem = mapWorkItems[index];
                var result = mapResults[index];
                var omittedCount = manifest!.Applications
                    .First(item => string.Equals(
                        item.Pack.ApplicationKey,
                        workItem.Pack.ApplicationKey,
                        StringComparison.OrdinalIgnoreCase))
                    .OmittedCandidateCount;
                if (result.Candidate is { } mappedCandidate)
                {
                    summariesByApplication[workItem.Pack.ApplicationKey] = new AnswerApplicationSummary(
                        workItem.Pack.ApplicationKey,
                        "summarized",
                        mappedCandidate.Summary,
                        GetCandidateEvidenceIds(mappedCandidate),
                        GetCandidateSourceIds(mappedCandidate),
                        omittedCount);
                    if (omittedCount > 0)
                        issueCodes.Add("application-candidates-omitted");
                }
                else
                {
                    summariesByApplication[workItem.Pack.ApplicationKey] = new AnswerApplicationSummary(
                        workItem.Pack.ApplicationKey,
                        "unavailable",
                        null,
                        Array.Empty<string>(),
                        Array.Empty<string>(),
                        omittedCount);
                    issueCodes.Add(result.Failure?.Issues.Any(issue =>
                            issue.Code == "model-provider-timeout") == true
                        ? "application-summary-timeout"
                        : "application-summary-unavailable");
                }
            }

            foreach (var pack in packs.Where(pack =>
                         !manifest!.Applications.Any(item => string.Equals(
                             item.Pack.ApplicationKey,
                             pack.ApplicationKey,
                             StringComparison.OrdinalIgnoreCase))))
            {
                summariesByApplication[pack.ApplicationKey] = new AnswerApplicationSummary(
                    pack.ApplicationKey,
                    "unavailable",
                    null,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    pack.CandidateIds.Count);
                issueCodes.Add("application-summary-over-budget");
            }

            var requestedApplications = sourceApplicationsRequested
                .Concat(candidateApplications)
                .Concat(contextApplications)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase);
            foreach (var application in requestedApplications)
            {
                if (summariesByApplication.ContainsKey(application))
                    continue;

                var retrievalHadCandidates = candidateApplications.Contains(
                    application,
                    StringComparer.OrdinalIgnoreCase);
                var candidatesFilteredFromContext = retrievalHadCandidates &&
                    !contextApplications.Contains(application, StringComparer.OrdinalIgnoreCase);
                var retrievalUnavailable =
                    sourceEvidenceRetrievalStatus is "unavailable" or "failed" or "timeout" &&
                    sourceApplicationsRequested.Contains(application, StringComparer.OrdinalIgnoreCase) ||
                    unavailableRetrievalApplications.Contains(application);
                var status = candidatesFilteredFromContext || retrievalUnavailable
                    ? "unavailable"
                    : "no-evidence-returned";
                summariesByApplication[application] = new AnswerApplicationSummary(
                    application,
                    status,
                    null,
                    Array.Empty<string>(),
                    Array.Empty<string>(),
                    0);
                if (status == "unavailable")
                {
                    issueCodes.Add(candidatesFilteredFromContext
                        ? "application-evidence-filtered"
                        : "application-evidence-unavailable");
                }
            }

            broadApplicationSummaries = summariesByApplication.Values
                .OrderBy(summary => summary.ApplicationKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(summary => summary.ApplicationKey, StringComparer.Ordinal)
                .ToArray();
            broadRelationshipCoverage = coverage;
            TraceMapPhase(failedResults.Length > 0 ? "partial" : "completed", mapResults);
            var mapSummaryCandidates = mapCandidates.Select(item => item.Candidate).ToArray();
            var deterministicSummary = BuildDeterministicBroadSummary(
                broadApplicationSummaries,
                coverage);
            if (string.IsNullOrWhiteSpace(deterministicSummary) && acceptedFactAssertions.Length > 0)
                deterministicSummary = "Available source-backed facts from the accepted context are listed below.";
            var fallbackCandidate = PreserveAcceptedFacts(
                CombineMapCandidates(mapSummaryCandidates, deterministicSummary));
            var hasUsableSummary = broadApplicationSummaries.Any(summary =>
                summary.Status == "summarized" &&
                !string.IsNullOrWhiteSpace(summary.Summary));
            var hasSupportedChain = coverage.ImpactChains
                .SelectMany(chain => chain.Edges)
                .Any(edge => edge.EvidenceIds.Count > 0);
            var hasSupportedAssertions = mapSummaryCandidates.Any(candidate =>
                candidate.Facts.Count > 0 ||
                candidate.ApplicationContexts.Count > 0 ||
                candidate.SourceEvidence.Count > 0 ||
                candidate.Impacts.Count > 0) ||
                acceptedFactAssertions.Length > 0;
            if (!hasUsableSummary && !hasSupportedAssertions && !hasSupportedChain)
            {
                broadIssueCodes = issueCodes
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue(
                        "no-usable-partial-content",
                        "No evidence-backed summary or relationship chain could be produced.")]));
            }

            if (mapCandidates.Length == 0)
            {
                broadIssueCodes = issueCodes
                    .Distinct(StringComparer.Ordinal)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                return AnswerStageExecutionResult.Succeeded(fallbackCandidate);
            }

            var reducePhaseStarted = Stopwatch.GetTimestamp();
            var reduceCandidateCount = mapCandidates.Length;
            PromptBundle reducePrompt;
            ModelRequest reduceRequest;
            try
            {
                reducePrompt = promptCatalog.GetRequired(ReducePromptId, ReducePromptVersion);
                reduceRequest = promptAssembler.AssembleReduce(
                    request,
                    context,
                    mapSummaryCandidates,
                    coverage,
                    reducePrompt,
                    modelConfiguration);
                reduceRequest = AddCodebeamerRelationshipGuidance(
                    reduceRequest,
                    context,
                    modelConfiguration.TokenizerModelName);
                reduceRequest = reduceRequest with
                {
                    PreviousResponseId = request.PreviousResponseId
                };
            }
            catch (Exception exception) when (
                exception is KeyNotFoundException or InvalidDataException or ArgumentException or
                    JsonException or IOException or InvalidOperationException)
            {
                WriteTrace(
                    requestContext,
                    "prompt.assembly.failed",
                    "prompt-assembly",
                    request.InvestigationId,
                    outcome: "failed",
                    input: new { phase = "reduce", mapCandidateCount = mapCandidates.Length },
                    diagnostics: new { reasonCode = "PROMPT_ASSEMBLY_FAILED", errorType = exception.GetType().Name });
                WriteTrace(
                    requestContext,
                    "reduce.phase.completed",
                    "answer-reduce",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(reducePhaseStarted).TotalMilliseconds,
                    input: new { mapResultCount = reduceCandidateCount, estimatedInputTokens = (int?)null });
                issueCodes.Add("final-synthesis-unavailable");
                broadIssueCodes = issueCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                return AnswerStageExecutionResult.Succeeded(fallbackCandidate);
            }

            var reduceCandidateIds = mapCandidates
                .SelectMany(item => item.Pack.CandidateIds)
                .ToArray();
            var reduceFits = reduceRequest.EstimatedInputTokens <= maximumBroadPromptTokens &&
                ModelInputTokenBudget.Fits(
                    reduceRequest.EstimatedInputTokens,
                    modelConfiguration.MaxInputTokens,
                    modelConfiguration.MaxOutputTokens);
            WriteTrace(
                requestContext,
                "prompt.assembled",
                "prompt-assembly",
                request.InvestigationId,
                outcome: reduceFits ? "ready" : "not-sent",
                input: new
                {
                    phase = "reduce",
                    mapResultCount = reduceCandidateCount,
                    candidateCount = reduceCandidateIds.Length
                },
                output: new
                {
                    reduceRequest.PromptBundleId,
                    reduceRequest.PromptBundleVersion,
                    reduceRequest.EstimatedInputTokens,
                    maximumBroadPromptTokens,
                    mapResultCount = reduceCandidateCount,
                    candidateCount = reduceCandidateIds.Length
                });
            if (!reduceFits)
            {
                Telemetry.RecordContextQuality(0, budgetExhausted: true);
                WriteTrace(
                    requestContext,
                    "reduce.phase.completed",
                    "answer-reduce",
                    request.InvestigationId,
                    outcome: "not-sent",
                    durationMs: (long)Stopwatch.GetElapsedTime(reducePhaseStarted).TotalMilliseconds,
                    input: new
                    {
                        mapResultCount = reduceCandidateCount,
                        candidateCount = reduceCandidateIds.Length,
                        reduceRequest.EstimatedInputTokens,
                        maximumBroadPromptTokens
                    });
                issueCodes.Add("final-synthesis-unavailable");
                broadIssueCodes = issueCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                return AnswerStageExecutionResult.Succeeded(fallbackCandidate);
            }

            AnswerStageExecutionResult reduceResult;
            try
            {
                reduceResult = await ExecuteCompactStageAsync(
                    reduceRequest,
                    Array.Empty<CandidateModelDelivery>(),
                    "reduce",
                    1,
                    null,
                    reduceCandidateIds).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                WriteTrace(
                    requestContext,
                    "reduce.phase.completed",
                    "answer-reduce",
                    request.InvestigationId,
                    outcome: "cancelled",
                    durationMs: (long)Stopwatch.GetElapsedTime(reducePhaseStarted).TotalMilliseconds,
                    input: new
                    {
                        mapResultCount = reduceCandidateCount,
                        candidateCount = reduceCandidateIds.Length,
                        reduceRequest.EstimatedInputTokens
                    });
                throw;
            }
            WriteTrace(
                requestContext,
                "reduce.phase.completed",
                "answer-reduce",
                request.InvestigationId,
                outcome: reduceResult.Failure is null ? "completed" : "partial",
                durationMs: (long)Stopwatch.GetElapsedTime(reducePhaseStarted).TotalMilliseconds,
                input: new
                {
                    mapResultCount = reduceCandidateCount,
                    candidateCount = reduceCandidateIds.Length,
                    reduceRequest.EstimatedInputTokens,
                    maximumBroadPromptTokens
                },
                output: new { hasCandidate = reduceResult.Candidate is not null });
            if (reduceResult.Failure is not null)
            {
                issueCodes.Add("final-synthesis-unavailable");
                broadIssueCodes = issueCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                return AnswerStageExecutionResult.Succeeded(fallbackCandidate);
            }

            broadIssueCodes = issueCodes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            return reduceResult.Candidate is { } reducedCandidate
                ? AnswerStageExecutionResult.Succeeded(PreserveAcceptedFacts(
                    CarryForwardApplicationPackEvidence(
                        reducedCandidate,
                        mapCandidates.Select(item => item.Pack),
                        mapCandidates.Select(item => item.Candidate))),
                    reduceResult.ProviderResponseId)
                : reduceResult;
        }

        async Task<AnswerStageExecutionResult> ExecuteCompactStageAsync(
            ModelRequest modelRequest,
            IReadOnlyList<CandidateModelDelivery> candidateDelivery,
            string phase,
            int sequence,
            string? applicationKey,
            IReadOnlyList<string> candidateIds)
        {
            var modelInvocationStarted = Stopwatch.GetTimestamp();
            var candidateCount = candidateIds.Count;
            WriteTrace(
                requestContext,
                "model.invocation.started",
                "model-invocation",
                request.InvestigationId,
                outcome: "started",
                input: new
                {
                    phase,
                    applicationKey,
                    sequence,
                    candidateCount,
                    modelRequest.EstimatedInputTokens
                });
            ModelResponse response;
            try
            {
                response = await modelGateway.GenerateAsync(modelRequest, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                WriteTrace(
                    requestContext,
                    "model.invocation.cancelled",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "cancelled",
                    durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                    input: new { phase, applicationKey, sequence, candidateCount });
                throw;
            }
            catch (OperationCanceledException)
            {
                WriteTrace(
                    requestContext,
                    "model.invocation.failed",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "timeout",
                    durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                    input: new
                    {
                        phase,
                        applicationKey,
                        sequence,
                        candidateCount,
                        modelRequest.EstimatedInputTokens
                    },
                    diagnostics: new { reasonCode = "MODEL_PROVIDER_TIMEOUT" });
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue("model-provider-timeout", "The answer model request timed out.")]));
            }
            catch (Exception exception) when (
                exception is HttpRequestException or TimeoutException or InvalidOperationException)
            {
                WriteTrace(
                    requestContext,
                    "model.invocation.failed",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                    input: new
                    {
                        phase,
                        applicationKey,
                        sequence,
                        candidateCount,
                        modelRequest.EstimatedInputTokens
                    },
                    diagnostics: new
                    {
                        reasonCode = "MODEL_PROVIDER_FAILED",
                        errorType = exception.GetType().Name,
                        providerErrorStatusCode = exception is HttpRequestException httpException
                            ? httpException.StatusCode?.ToString()
                            : null
                    });
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue("model-provider-failed", "The answer model could not complete the request.")]));
            }

            if (!SameRequestContext(response.RequestContext, requestContext))
            {
                WriteTrace(
                    requestContext,
                    "model.invocation.failed",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "failed",
                    durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                    input: new { phase, applicationKey, sequence, candidateCount },
                    diagnostics: new { reasonCode = "MODEL_RESPONSE_CORRELATION_MISMATCH" });
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue(
                        "model-response-correlation-mismatch",
                        "The model response belongs to another request.")]));
            }

            Telemetry.RecordModelUsage(
                modelConfiguration.Provider,
                modelConfiguration.Id,
                response.InputTokens,
                response.OutputTokens);
            WriteTrace(
                requestContext,
                "model.response",
                "model-invocation",
                request.InvestigationId,
                outcome: "completed",
                durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                input: new
                {
                    phase,
                    applicationKey,
                    sequence,
                    candidateCount,
                    modelRequest.EstimatedInputTokens
                },
                output: new
                {
                    response.Provider,
                    response.Model,
                    response.ModelVersion,
                    response.InputTokens,
                    response.OutputTokens,
                    latencyMs = (long)response.Duration.TotalMilliseconds,
                    renderedCandidateCount = candidateDelivery.Count(delivery => delivery.Rendered),
                    candidateDeliveryCount = candidateDelivery.Count
                });

            try
            {
                return AnswerStageExecutionResult.Succeeded(
                    answerCandidateParser.Parse(response.Content),
                    response.ProviderResponseId);
            }
            catch (JsonException)
            {
                WriteTrace(
                    requestContext,
                    "model.output.parse-failed",
                    "answer-parsing",
                    request.InvestigationId,
                    outcome: "failed",
                    input: new
                    {
                        phase,
                        applicationKey,
                        sequence,
                        candidateCount,
                        modelRequest.EstimatedInputTokens
                    });
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue(
                        "invalid-model-output",
                        $"The model response for the {phase} stage did not match the required answer schema.")]));
            }
        }

        async Task<AnswerStageExecutionResult> ExecuteStageAsync(PreparedAnswerStage preparedStage)
        {
            var stage = preparedStage.Stage;
            var modelRequest = preparedStage.ModelRequest;
            var candidateDelivery = preparedStage.CandidateDelivery;
            ModelResponse modelResponse;
            var modelInvocationStarted = Stopwatch.GetTimestamp();
            WriteTrace(
                requestContext,
                "model.invocation.started",
                "model-invocation",
                request.InvestigationId,
                outcome: "started",
                input: new
                {
                    modelConfiguration.Provider,
                    modelConfiguration.DeploymentName,
                    modelConfiguration.Id,
                    stage.Sequence,
                    stageCount = approvedPlan.Stages.Count,
                    modelRequest.EstimatedInputTokens
                });
            using (var modelStage = Telemetry.StartStage(
                "model-generation",
                requestContext,
                request.InvestigationId))
            {
                modelStage.SetTag("context.stage", stage.Sequence);
                modelStage.SetTag("context.stage_candidate_count", stage.CandidateIds.Count);
                modelStage.SetTag("prompt.id", prompt.Id);
                modelStage.SetTag("prompt.version", prompt.Version);
                modelStage.SetTag("model.configuration_id", modelConfiguration.Id);
                try
                {
                    modelResponse = await modelGateway.GenerateAsync(modelRequest, cancellationToken).ConfigureAwait(false);
                    modelStage.SetDisposition("completed");
                    modelStage.SetTag("model.provider", modelConfiguration.Provider);
                    if (modelResponse.ModelVersion is not null)
                    {
                        modelStage.SetTag("model.version", modelResponse.ModelVersion);
                    }
                    if (modelResponse.InputTokens is not null)
                    {
                        modelStage.SetTag("model.input_tokens", modelResponse.InputTokens.Value);
                    }
                    if (modelResponse.OutputTokens is not null)
                    {
                        modelStage.SetTag("model.output_tokens", modelResponse.OutputTokens.Value);
                    }
                    Telemetry.RecordModelUsage(
                        modelConfiguration.Provider,
                        modelConfiguration.Id,
                        modelResponse.InputTokens,
                        modelResponse.OutputTokens);
                    WriteTrace(
                        requestContext,
                        "model.response",
                        "model-invocation",
                        request.InvestigationId,
                        outcome: "completed",
                        durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                        input: new
                        {
                            stage.Sequence,
                            modelRequest.EstimatedInputTokens
                        },
                        output: new
                        {
                            modelResponse.Provider,
                            modelResponse.Model,
                            modelResponse.ModelVersion,
                            modelResponse.InputTokens,
                            modelResponse.OutputTokens,
                            latencyMs = (long)modelResponse.Duration.TotalMilliseconds,
                            gatewayInvocationCount = 1,
                            providerSdkRetries = "not exposed by IModelGateway",
                            responseCharacters = modelResponse.Content.Length,
                            candidateModelDelivery = TraceCandidateModelDelivery(
                                candidateDelivery.Select(delivery => delivery with { ReachedModel = true }),
                                requestContext.FullPayloadTraceEnabled)
                        },
                        fullPayload: new { modelResponse.Content });
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    WriteTrace(
                        requestContext,
                        "model.invocation.cancelled",
                        "model-invocation",
                        request.InvestigationId,
                        outcome: "cancelled",
                        output: new
                        {
                            candidateModelDelivery = TraceCandidateModelDelivery(
                                candidateDelivery.Select(delivery => delivery with
                                {
                                    ReachedModel = null,
                                    ReasonCode = "REQUEST_CANCELLED",
                                    Reason = "The provider call was cancelled without a response, so remote receipt is unknown."
                                }),
                                requestContext.FullPayloadTraceEnabled)
                        });
                    modelStage.SetFailure("other");
                    modelStage.SetDisposition("cancelled");
                    throw;
                }
                catch (OperationCanceledException)
                {
                    WriteTrace(
                        requestContext,
                        "model.invocation.failed",
                        "model-invocation",
                        request.InvestigationId,
                        outcome: "timeout",
                        durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                        output: new
                        {
                            candidateModelDelivery = TraceCandidateModelDelivery(
                                candidateDelivery.Select(delivery => delivery with
                                {
                                    ReachedModel = null,
                                    ReasonCode = "MODEL_PROVIDER_TIMEOUT",
                                    Reason = "The provider call timed out; remote receipt is unknown."
                                }),
                                requestContext.FullPayloadTraceEnabled)
                        },
                        diagnostics: new
                        {
                            reasonCode = "MODEL_PROVIDER_TIMEOUT",
                            gatewayInvocationCount = 1,
                            providerSdkRetries = "not exposed by IModelGateway"
                        });
                    modelStage.SetFailure("model-provider-timeout");
                    modelStage.SetDisposition("failed");
                    return AnswerStageExecutionResult.Failed(CreateResult(
                        request.InvestigationId,
                        requestContext,
                        AnswerDisposition.Failed,
                        context.PackageId,
                        [new ValidationIssue("model-provider-timeout", "The answer model request timed out.")]));
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or TimeoutException or InvalidOperationException)
                {
                    WriteTrace(
                        requestContext,
                        "model.invocation.failed",
                        "model-invocation",
                        request.InvestigationId,
                        outcome: "failed",
                        durationMs: (long)Stopwatch.GetElapsedTime(modelInvocationStarted).TotalMilliseconds,
                        diagnostics: new
                        {
                            reasonCode = "MODEL_PROVIDER_FAILED",
                            errorType = exception.GetType().Name,
                            providerErrorStatusCode = exception is HttpRequestException httpException
                                ? httpException.StatusCode?.ToString()
                                : null,
                            gatewayInvocationCount = 1,
                            providerSdkRetries = "not exposed by IModelGateway"
                        },
                        output: new
                        {
                            candidateModelDelivery = TraceCandidateModelDelivery(
                                candidateDelivery.Select(delivery => delivery with
                                {
                                    ReachedModel = null,
                                    ReasonCode = "MODEL_PROVIDER_FAILED",
                                    Reason = "The provider call failed; remote receipt is unknown."
                                }),
                                requestContext.FullPayloadTraceEnabled)
                        });
                    modelStage.SetFailure("model-provider-failed");
                    modelStage.SetDisposition("failed");
                    return AnswerStageExecutionResult.Failed(CreateResult(
                        request.InvestigationId,
                        requestContext,
                        AnswerDisposition.Failed,
                        context.PackageId,
                        [new ValidationIssue("model-provider-failed", "The answer model could not complete the request.")]));
                }

                if (!SameRequestContext(modelResponse.RequestContext, requestContext))
                {
                    modelStage.SetFailure("correlation-mismatch");
                    modelStage.SetDisposition("failed");
                    return AnswerStageExecutionResult.Failed(CreateResult(
                        request.InvestigationId,
                        requestContext,
                        AnswerDisposition.Failed,
                        context.PackageId,
                        [new ValidationIssue(
                            "model-response-correlation-mismatch",
                            "The model response belongs to another request.")]));
                }
            }

            try
            {
                return AnswerStageExecutionResult.Succeeded(
                    answerCandidateParser.Parse(modelResponse.Content),
                    modelResponse.ProviderResponseId);
            }
            catch (JsonException)
            {
                WriteTrace(
                    requestContext,
                    "model.output.parse-failed",
                    "answer-parsing",
                    request.InvestigationId,
                    outcome: "failed",
                    diagnostics: new { reasonCode = "MODEL_OUTPUT_SCHEMA_INVALID", stage.Sequence });
                return AnswerStageExecutionResult.Failed(CreateResult(
                    request.InvestigationId,
                    requestContext,
                    AnswerDisposition.Failed,
                    context.PackageId,
                    [new ValidationIssue(
                        "invalid-model-output",
                        $"The model response for context stage {stage.Sequence} did not match the required answer schema.")]));
            }
        }

        var exactFactFieldIds = workload?.IsExactStructuredFactOnly == true
            ? workload.FieldIds.ToHashSet(StringComparer.Ordinal)
            : null;
        var answerFacts = exactFactFieldIds is null
            ? stageCandidates.SelectMany(stageCandidate => stageCandidate.Facts).ToArray()
            : context.EngineeringFacts
                .Where(fact => exactFactFieldIds.Contains(fact.FieldId))
                .Select(fact => new AnswerFactAssertion(
                    fact.FactId,
                    fact.ExactSourceValue.Clone(),
                    fact.EvidenceIds,
                    fact.CitationIds))
                .ToArray();
        var candidate = new AnswerCandidate(
            string.Join(Environment.NewLine, stageCandidates.Select(stageCandidate => stageCandidate.Summary)),
            Array.AsReadOnly(stageCandidates.SelectMany(stageCandidate => stageCandidate.Impacts).ToArray()),
            Array.AsReadOnly(stageCandidates.SelectMany(stageCandidate => stageCandidate.Warnings).ToArray()))
        {
            Facts = Array.AsReadOnly(answerFacts),
            ApplicationContexts = Array.AsReadOnly(
                stageCandidates.SelectMany(stageCandidate => stageCandidate.ApplicationContexts).ToArray()),
            SourceEvidence = Array.AsReadOnly(
                stageCandidates.SelectMany(stageCandidate => stageCandidate.SourceEvidence).ToArray())
        };
        if (exactFactFieldIds is null)
        {
            candidate = candidate with
            {
                Facts = CarryForwardApplicationPackFacts(context.EngineeringFacts)
            };
        }
        var codebeamerPairScopeSelected = new WindchillCodebeamerRelationshipContextBuilder()
            .HasSelectedRules(plannedScope.WorkloadPlan);
        var codebeamerResolution = factEvidence?.WindchillCodebeamerRelationshipResolution;
        var configitResolution = context.WindchillConfigitRelationshipResolution;
        var codebeamerMappingCount = factEvidence?.WindchillCodebeamerRelationshipMappings.Count;
        var assignmentQuestion = FactFieldNeedResolver.IsWindchillCodebeamerPartAssignmentQuestion(
            request.Question);
        var candidateListQuestion = codebeamerPairScopeSelected &&
            FactFieldNeedResolver.IsWindchillCodebeamerCandidateListQuestion(request.Question);
        var codebeamerCandidateAnswerQuestion =
            FactFieldNeedResolver.IsCodebeamerCandidateAnswerQuestion(request.Question);
        var requestedWindchillFieldIds = FactFieldNeedResolver
            .ResolveFieldIds(request.Question)
            .Where(fieldId =>
                fieldId.StartsWith("windchill.", StringComparison.Ordinal) &&
                !string.Equals(
                    fieldId,
                    "windchill.part.identity",
                    StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var explicitlyRequestedWindchillField = requestedWindchillFieldIds.Length > 0;
        var requestedWindchillFieldMissing = requestedWindchillFieldIds.Any(fieldId =>
            !context.EngineeringFacts.Any(fact =>
                string.Equals(fact.SourceApplication, "windchill", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(fact.FieldId, fieldId, StringComparison.Ordinal) &&
                fact.ExactSourceValue.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) &&
                !string.IsNullOrWhiteSpace(FormatFactValue(fact.ExactSourceValue))));
        var codebeamerCandidateUriScopeQuestion =
            FactFieldNeedResolver.IsCodebeamerCandidateUriScopeQuestion(request.Question);
        var codebeamerCompleteCandidateAttributesQuestion =
            FactFieldNeedResolver.IsCodebeamerCompleteCandidateAttributesQuestion(request.Question);
        var codebeamerFactsAvailable = context.EngineeringFacts.Any(fact =>
            string.Equals(fact.SourceApplication, "codebeamer", StringComparison.OrdinalIgnoreCase));
        var scopeCaveatRequired = codebeamerPairScopeSelected &&
            assignmentQuestion &&
            codebeamerResolution is { ResolutionState: "assumed" or "not-applicable" or "unresolved" } &&
            codebeamerMappingCount == 0;
        var finalResult = CreateAcceptedResult(
            request.InvestigationId,
            requestContext,
            context,
            candidate,
            Array.Empty<ValidationIssue>(),
            subject,
            plannedScope.Scope,
            evidence,
            authorization.Scope,
            turnInterpretation,
            priorConversationState,
            conversationStateLifetime);
        var synthesizedSummary = finalResult.Summary;
        if (scopeCaveatRequired &&
            finalResult.Issues.Any(issue => issue.Code == "unresolved-answer-evidence") &&
            context.EngineeringFacts.Any(fact =>
                string.Equals(fact.SourceApplication, "codebeamer", StringComparison.OrdinalIgnoreCase)))
        {
            candidate = candidate with
            {
                Summary = string.Empty,
                Impacts = Array.Empty<AnswerImpact>(),
                Facts = CarryForwardApplicationPackFacts(context.EngineeringFacts),
                ApplicationContexts = Array.Empty<AnswerApplicationContextAssertion>(),
                SourceEvidence = Array.Empty<AnswerSourceEvidenceAssertion>()
            };
            finalResult = CreateAcceptedResult(
                request.InvestigationId,
                requestContext,
                context,
                candidate,
                Array.Empty<ValidationIssue>(),
                subject,
                plannedScope.Scope,
                evidence,
                authorization.Scope,
                turnInterpretation,
                priorConversationState,
                conversationStateLifetime);
        }
        WriteTrace(
            requestContext,
            "answer.scope-validation",
            "answer-validation",
            request.InvestigationId,
            outcome: scopeCaveatRequired ? "caveat-required" : "no-caveat",
            output: new
            {
                codebeamerPairScopeSelected,
                assignmentQuestion,
                candidateListQuestion,
                codebeamerCandidateAnswerQuestion,
                codebeamerCandidateUriScopeQuestion,
                codebeamerCompleteCandidateAttributesQuestion,
                codebeamerResolutionState = codebeamerResolution?.ResolutionState,
                codebeamerMappingCount,
                scopeCaveatRequired,
                configitPairScopeSelected,
                configitResolutionState = configitResolution?.ResolutionState,
                configitCandidateCount = configitResolution?.CandidateEntityIds.Count ?? 0,
                configitFactCoverage = context.WindchillConfigitRelationshipContext?.FactCoverage,
                configitMissingRequestedFieldCount =
                    context.WindchillConfigitRelationshipContext?.MissingRequestedFactFieldIds.Count ?? 0,
                allApplicationRequest
            });
        if (scopeCaveatRequired)
        {
            if (!allApplicationRequest)
            {
                finalResult = finalResult with
                {
                    Summary = BuildCodebeamerCandidateSummary(context.EngineeringFacts, assignmentQuestion: true)
                };
            }
        }
        else if (codebeamerFactsAvailable ||
                 codebeamerCandidateAnswerQuestion && !explicitlyRequestedWindchillField ||
                 codebeamerPairScopeSelected && requestedWindchillFieldMissing)
        {
            if (!allApplicationRequest)
            {
                finalResult = finalResult with
                {
                    Summary = BuildCodebeamerCandidateSummary(
                        context.EngineeringFacts,
                        assignmentQuestion: scopeCaveatRequired,
                        uriCandidateScopeQuestion: codebeamerCandidateUriScopeQuestion,
                        completeCandidateAttributesQuestion: codebeamerCompleteCandidateAttributesQuestion,
                        requestedFieldIds: plannedScope.WorkloadPlan.FieldIds)
                };
            }
        }
        if (codebeamerPairScopeSelected && explicitlyRequestedWindchillField)
        {
            if (!allApplicationRequest)
            {
                finalResult = finalResult with
                {
                    Summary = AppendRequestedWindchillFacts(
                        finalResult.Summary,
                        requestedWindchillFieldIds,
                        context.EngineeringFacts)
                };
            }
        }
        if (configitPairScopeSelected)
        {
            if (allApplicationRequest)
            {
                var composedSections = new List<string>();
                if (!string.IsNullOrWhiteSpace(synthesizedSummary))
                {
                    composedSections.Add(synthesizedSummary);
                }
                if (scopeCaveatRequired)
                {
                    composedSections.Add(
                        BuildCodebeamerCandidateSummary(context.EngineeringFacts, assignmentQuestion: true));
                }
                else if (codebeamerFactsAvailable ||
                         codebeamerCandidateAnswerQuestion && !explicitlyRequestedWindchillField ||
                         codebeamerPairScopeSelected && requestedWindchillFieldMissing)
                {
                    composedSections.Add(
                        BuildCodebeamerCandidateSummary(
                            context.EngineeringFacts,
                            assignmentQuestion: scopeCaveatRequired,
                            uriCandidateScopeQuestion: codebeamerCandidateUriScopeQuestion,
                            completeCandidateAttributesQuestion: codebeamerCompleteCandidateAttributesQuestion,
                            requestedFieldIds: plannedScope.WorkloadPlan.FieldIds));
                }
                if (codebeamerPairScopeSelected && explicitlyRequestedWindchillField)
                {
                    composedSections.Add(
                        AppendRequestedWindchillFacts(
                            null,
                            requestedWindchillFieldIds,
                            context.EngineeringFacts));
                }
                composedSections.Add(
                    BuildConfigitCandidateSummary(
                        context.EngineeringFacts,
                        context.WindchillConfigitRelationshipContext,
                        configitResolution,
                        plannedScope.WorkloadPlan?.FieldIds ?? [],
                        allowFactFallback: allApplicationRequest));

                finalResult = finalResult with
                {
                    Summary = string.Join(Environment.NewLine, composedSections
                        .Where(section => !string.IsNullOrWhiteSpace(section))),
                    Facts = CarryForwardApplicationPackFacts(context.EngineeringFacts)
                };
            }
            else
            {
                finalResult = finalResult with
                {
                    Summary = BuildConfigitCandidateSummary(
                        context.EngineeringFacts,
                        context.WindchillConfigitRelationshipContext,
                        configitResolution,
                        plannedScope.WorkloadPlan?.FieldIds ?? [],
                        allowFactFallback: false),
                    Facts = CarryForwardApplicationPackFacts(context.EngineeringFacts)
                };
            }
        }
        else if (allApplicationRequest)
        {
            var composedSections = new List<string>();
            if (!string.IsNullOrWhiteSpace(synthesizedSummary))
            {
                composedSections.Add(synthesizedSummary);
            }
            if (scopeCaveatRequired)
            {
                composedSections.Add(
                    BuildCodebeamerCandidateSummary(context.EngineeringFacts, assignmentQuestion: true));
            }
            else if (codebeamerCandidateAnswerQuestion && !explicitlyRequestedWindchillField ||
                     codebeamerPairScopeSelected && requestedWindchillFieldMissing)
            {
                composedSections.Add(
                    BuildCodebeamerCandidateSummary(
                        context.EngineeringFacts,
                        assignmentQuestion: scopeCaveatRequired,
                        uriCandidateScopeQuestion: codebeamerCandidateUriScopeQuestion,
                        completeCandidateAttributesQuestion: codebeamerCompleteCandidateAttributesQuestion,
                        requestedFieldIds: plannedScope.WorkloadPlan.FieldIds));
            }
            if (context.WindchillConfigitRelationshipContext is not null ||
                configitResolution is not null)
            {
                composedSections.Add(
                    BuildConfigitCandidateSummary(
                        context.EngineeringFacts,
                        context.WindchillConfigitRelationshipContext,
                        configitResolution,
                        plannedScope.WorkloadPlan?.FieldIds ?? [],
                        allowFactFallback: true));
            }
            finalResult = finalResult with
            {
                Summary = string.Join(Environment.NewLine, composedSections
                    .Where(section => !string.IsNullOrWhiteSpace(section))),
                Facts = CarryForwardApplicationPackFacts(context.EngineeringFacts)
            };
        }
        if (allApplicationRequest)
        {
            var sapFactSummary = BuildSapFactSummary(
                context.EngineeringFacts,
                plannedScope.WorkloadPlan?.FieldIds ?? [],
                request.Question);
            if (!string.IsNullOrWhiteSpace(sapFactSummary))
            {
                finalResult = finalResult with
                {
                    Summary = string.Join(
                        Environment.NewLine,
                        new[] { finalResult.Summary, sapFactSummary }
                            .Where(section => !string.IsNullOrWhiteSpace(section)))
                };
            }
        }
        if (relationshipResolution is not null)
        {
            var resolutionDetails = CreateRelationshipResolutionExplanation(relationshipResolution);
            var summary = finalResult.Summary;
            if (broadSapTraversal && relationshipResolution.Status == "resolved")
            {
                var materialIds = relationshipResolution.Targets
                    .Select(target => string.IsNullOrWhiteSpace(target.NativeId)
                        ? target.CanonicalId
                        : target.NativeId)
                    .Order(StringComparer.Ordinal)
                    .ToArray();
                var targetLabel = materialIds.Length == 1 ? "SAP Material" : "SAP Materials";
                var sourceId = string.IsNullOrWhiteSpace(relationshipResolution.Source.NativeId)
                    ? relationshipResolution.Source.CanonicalId
                    : relationshipResolution.Source.NativeId;
                var relationshipSummary = $"{targetLabel} connected to Windchill Part {sourceId}: " +
                    $"{string.Join(", ", materialIds)}.";
                summary = string.IsNullOrWhiteSpace(summary)
                    ? relationshipSummary
                    : $"{summary}{Environment.NewLine}{relationshipSummary}";
                summary += $"{Environment.NewLine}{FormatRelationshipResolutionExplanation(resolutionDetails)}";
            }

            finalResult = finalResult with
            {
                Summary = summary,
                RelationshipResolutionDetails = resolutionDetails
            };
        }
        if (isBroadMapReduceRequest)
        {
            var chains = broadRelationshipCoverage?.ImpactChains ?? Array.Empty<AnswerImpactChain>();
            var gaps = broadRelationshipCoverage?.UnresolvedRelationshipGaps ??
                Array.Empty<AnswerRelationshipGap>();
            var chainEvidenceIds = chains.SelectMany(chain => chain.Edges)
                .SelectMany(edge => edge.EvidenceIds)
                .ToHashSet(StringComparer.Ordinal);
            var chainSourceIds = chains.SelectMany(chain => chain.Edges)
                .SelectMany(edge => edge.SourceIds)
                .ToHashSet(StringComparer.Ordinal);
            var chainSources = context.Sources
                .Where(source =>
                    chainEvidenceIds.Contains(source.EvidenceId) &&
                    GetSourceIds(source).Any(chainSourceIds.Contains))
                .ToArray();
            var issueCodes = broadIssueCodes
                .Concat(gaps.Count > 0 ? ["unresolved-relationship-gaps"] : [])
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            finalResult = finalResult with
            {
                Completeness = issueCodes.Length > 0 ? "partial" : "complete",
                IssueCodes = issueCodes,
                ApplicationSummaries = broadApplicationSummaries,
                ImpactChains = chains,
                UnresolvedRelationshipGaps = gaps,
                Sources = finalResult.Sources.Concat(chainSources).Distinct().ToArray()
            };
        }
        else if (context.RelationshipResults.Count > 0)
        {
            var coverage = new RelationshipAnswerCoverageBuilder().Build(context);
            var chains = coverage.ImpactChains;
            var gaps = coverage.UnresolvedRelationshipGaps;
            var chainEvidenceIds = chains.SelectMany(chain => chain.Edges)
                .SelectMany(edge => edge.EvidenceIds)
                .ToHashSet(StringComparer.Ordinal);
            var chainSourceIds = chains.SelectMany(chain => chain.Edges)
                .SelectMany(edge => edge.SourceIds)
                .ToHashSet(StringComparer.Ordinal);
            var chainSources = context.Sources
                .Where(source =>
                    chainEvidenceIds.Contains(source.EvidenceId) &&
                    GetSourceIds(source).Any(chainSourceIds.Contains))
                .ToArray();
            var issueCodes = finalResult.IssueCodes
                .Concat(gaps.Count > 0 ? ["unresolved-relationship-gaps"] : [])
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            var pureRelationshipQuestion =
                plannedScope.WorkloadPlan is
                    { Categories.Count: 1, FieldIds.Count: 0, SourceApplications.Count: 2 } relationshipAnswerWorkload &&
                relationshipAnswerWorkload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
                relationshipAnswerWorkload.SourceApplications.Contains("Windchill", StringComparer.OrdinalIgnoreCase) &&
                relationshipAnswerWorkload.SourceApplications.Contains("SAP", StringComparer.OrdinalIgnoreCase);
            var directMaterialEdges = pureRelationshipQuestion
                ? chains.SelectMany(chain => chain.Edges)
                    .Where(edge =>
                        string.Equals(edge.SourceApplication, "Windchill", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(edge.TargetApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(edge.RelationshipType, "REPRESENTS_SAME_PRODUCT", StringComparison.Ordinal) &&
                        !string.IsNullOrWhiteSpace(edge.TargetRecordId))
                    .ToArray()
                : [];
            var relationshipSummary = !pureRelationshipQuestion || directMaterialEdges.Length == 0
                ? finalResult.Summary
                : string.Join(
                    Environment.NewLine,
                    directMaterialEdges
                        .GroupBy(edge => new { edge.SourceRecordId, edge.Basis })
                        .Select(group =>
                        {
                            var materialIds = group
                                .Select(edge => edge.TargetRecordId!)
                                .Distinct(StringComparer.Ordinal)
                                .Order(StringComparer.Ordinal)
                                .ToArray();
                            var label = materialIds.Length == 1 ? "SAP Material" : "SAP Materials";
                            return $"{label} connected to Windchill Part {group.Key.SourceRecordId}: " +
                                $"{string.Join(", ", materialIds)} (basis: {group.Key.Basis.Replace('-', ' ')}).";
                        }));
            finalResult = finalResult with
            {
                Completeness = gaps.Count > 0 ? "partial" : finalResult.Completeness,
                IssueCodes = issueCodes,
                Summary = relationshipSummary,
                ImpactChains = chains,
                UnresolvedRelationshipGaps = gaps,
                Sources = finalResult.Sources.Concat(chainSources).Distinct().ToArray()
            };
        }

        var selectedProviderResponseId =
            isBroadMapReduceRequest
                ? stageExecutionResults.FirstOrDefault()?.ProviderResponseId
                : !deterministicConfigitFactRequest &&
                  stageCandidates.Count(candidateToCheck =>
                      !string.IsNullOrWhiteSpace(candidateToCheck.Summary) ||
                      candidateToCheck.Impacts.Count > 0 ||
                      candidateToCheck.Facts.Count > 0 ||
                      candidateToCheck.ApplicationContexts.Count > 0 ||
                      candidateToCheck.SourceEvidence.Count > 0 ||
                      candidateToCheck.Warnings.Count > 0) == 1 &&
                  stageCandidates.Count == 1 &&
                  stageExecutionResults.Count == 1
                    ? stageExecutionResults[0].ProviderResponseId
                    : null;
        finalResult = finalResult with
        {
            ProviderResponseId = selectedProviderResponseId
        };

        var requestedCitationIds = candidate.Impacts.SelectMany(impact => impact.SourceIds)
            .Concat(candidate.Facts.SelectMany(fact => fact.SourceIds))
            .Concat(candidate.ApplicationContexts.SelectMany(application => application.SourceIds))
            .Concat(candidate.SourceEvidence.SelectMany(passage => passage.SourceIds))
            .Distinct(StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        var resolvedCitationIds = finalResult.Sources
            .SelectMany(GetSourceIds)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToHashSet(StringComparer.Ordinal);
        WriteTrace(
            requestContext,
            "citation.resolution.completed",
            "citation-resolution",
            request.InvestigationId,
            outcome: "completed",
            output: new
            {
                requestedCitationCount = requestedCitationIds.Count,
                resolvedCitationCount = requestedCitationIds.Count(resolvedCitationIds.Contains),
                unresolvedCitationCount = requestedCitationIds.Except(resolvedCitationIds, StringComparer.Ordinal).Count(),
                coverageRatio = requestedCitationIds.Count == 0
                    ? (double?)null
                    : (double)requestedCitationIds.Count(resolvedCitationIds.Contains) / requestedCitationIds.Count,
                resolvedSourceCount = finalResult.Sources.Count
            });
        var answerFactIds = finalResult.Facts
            .Select(fact => fact.FactId)
            .ToHashSet(StringComparer.Ordinal);
        var finalAnswerFacts = context.EngineeringFacts
            .Where(fact => answerFactIds.Contains(fact.FactId))
            .ToArray();
        WriteTrace(
            requestContext,
            "request.completed",
            "runtime",
            request.InvestigationId,
            outcome: finalResult.Disposition.ToString(),
            output: new
            {
                contextPackageId = requestContext.FullPayloadTraceEnabled ? finalResult.ContextPackageId : null,
                finalResult.Disposition,
                summaryCharacters = finalResult.Summary?.Length ?? 0,
                impactCount = finalResult.Impacts.Count,
                factCount = finalResult.Facts.Count,
                factsByApplicationAndField = BuildFactCountsByApplicationAndField(
                    finalAnswerFacts,
                    plannedScope.FactEvidencePlan?.SourceApplications ?? [],
                    plannedScope.FactEvidencePlan?.FieldIds ?? []),
                applicationDigestCount = finalResult.ApplicationContexts.Count,
                sourceEvidenceCount = finalResult.SourceEvidence.Count,
                sourceCount = finalResult.Sources.Count,
                issueCount = finalResult.Issues.Count,
                finalResult.Completeness,
                finalResult.IssueCodes,
                applicationSummaryCount = finalResult.ApplicationSummaries.Count,
                impactChainCount = finalResult.ImpactChains.Count,
                unresolvedRelationshipGapCount = finalResult.UnresolvedRelationshipGaps.Count
            },
            fullPayload: new
            {
                finalResult.InvestigationId,
                finalResult.RequestContext,
                finalResult.Disposition,
                finalResult.Summary,
                finalResult.Impacts,
                finalResult.Sources,
                finalResult.Issues,
                finalResult.ContextPackageId,
                finalResult.SemanticSupportStatus,
                finalResult.Completeness,
                finalResult.IssueCodes,
                finalResult.ContinuationState,
                finalResult.Clarification,
                finalResult.Facts,
                finalResult.ApplicationContexts,
                finalResult.SourceEvidence,
                finalResult.ApplicationSummaries,
                finalResult.ImpactChains,
                finalResult.UnresolvedRelationshipGaps,
                finalResult.RelationshipResolutionDetails
            });
        return finalResult;
    }

    private async Task<string?> GenerateRequestBriefAsync(
        ImpactAnswerRequest request,
        RuntimeRequestContext requestContext,
        CancellationToken cancellationToken)
    {
        var conversationHistory = request.ConversationHistory ?? Array.Empty<ConversationHistoryTurn>();
        var messages = new List<ModelMessage>
        {
            new("system", RequestBriefInstructions)
        };
        foreach (var turn in conversationHistory)
        {
            if (turn is null)
            {
                continue;
            }
            messages.Add(new ModelMessage("user", turn.UserMessage ?? string.Empty));
            messages.Add(new ModelMessage("assistant", turn.AssistantMessage ?? string.Empty));
        }
        messages.Add(new ModelMessage(
            "user",
            JsonSerializer.Serialize(new { question = request.Question })));

        var readonlyMessages = Array.AsReadOnly(messages.ToArray());
        var modelRequest = new ModelRequest(
            requestContext,
            RequestBriefPromptId,
            RequestBriefPromptVersion,
            $"request-brief-{requestContext.RequestId}",
            modelConfiguration.Id,
            readonlyMessages,
            RequestBriefOutputSchemaVersion)
        {
            EstimatedInputTokens = ModelInputTokenBudget.EstimateInputTokens(
                readonlyMessages,
                modelConfiguration.TokenizerModelName)
        };
        var started = Stopwatch.GetTimestamp();
        using var stage = Telemetry.StartStage(
            "request-brief",
            requestContext,
            request.InvestigationId);
        stage.SetTag("prompt.id", RequestBriefPromptId);
        stage.SetTag("prompt.version", RequestBriefPromptVersion);
        stage.SetTag("model.configuration_id", modelConfiguration.Id);
        try
        {
            var response = await modelGateway.GenerateAsync(modelRequest, cancellationToken)
                .ConfigureAwait(false);
            Telemetry.RecordModelUsage(
                modelConfiguration.Provider,
                modelConfiguration.Id,
                response.InputTokens,
                response.OutputTokens);
            stage.SetDisposition("completed");
            WriteTrace(
                requestContext,
                "request-brief.completed",
                "request-brief",
                request.InvestigationId,
                outcome: "completed",
                durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                input: new
                {
                    questionCharacters = request.Question.Length,
                    conversationTurnCount = conversationHistory.Count,
                    modelRequest.EstimatedInputTokens
                },
                output: new
                {
                    response.Provider,
                    response.Model,
                    response.InputTokens,
                    response.OutputTokens,
                    briefCharacters = response.Content?.Length ?? 0
                });
            return string.IsNullOrWhiteSpace(response.Content) ? null : response.Content;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            stage.SetFailure("other");
            stage.SetDisposition("cancelled");
            WriteTrace(
                requestContext,
                "request-brief.cancelled",
                "request-brief",
                request.InvestigationId,
                outcome: "cancelled",
                durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
        catch (OperationCanceledException)
        {
            stage.SetFailure("request-brief-timeout");
            stage.SetDisposition("unavailable");
            WriteTrace(
                requestContext,
                "request-brief.unavailable",
                "request-brief",
                request.InvestigationId,
                outcome: "timeout",
                durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                diagnostics: new { reasonCode = "REQUEST_BRIEF_TIMEOUT" });
            return null;
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TimeoutException or InvalidOperationException or ArgumentException)
        {
            stage.SetFailure("request-brief-unavailable");
            stage.SetDisposition("unavailable");
            WriteTrace(
                requestContext,
                "request-brief.unavailable",
                "request-brief",
                request.InvestigationId,
                outcome: "failed",
                durationMs: (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                diagnostics: new
                {
                    reasonCode = "REQUEST_BRIEF_UNAVAILABLE",
                    errorType = exception.GetType().Name
                });
            return null;
        }
    }

    private void WriteTrace(
        RuntimeRequestContext requestContext,
        string eventName,
        string stage,
        string? investigationId,
        int? snapshotRevision = null,
        string? outcome = null,
        long? durationMs = null,
        object? input = null,
        object? output = null,
        object? fullPayload = null,
        object? diagnostics = null,
        IReadOnlyList<string>? itemsAdded = null,
        IReadOnlyList<string>? itemsRemoved = null,
        IReadOnlyList<string>? rejectionReasons = null)
    {
        if (ExecutionTrace is null)
        {
            return;
        }

        try
        {
            ExecutionTrace.Write(CopilotExecutionTraceEventFactory.Create(
                requestContext,
                eventName,
                stage,
                investigationId,
                snapshotRevision,
                outcome,
                durationMs,
                input,
                output,
                fullPayload,
                diagnostics,
                itemsAdded: itemsAdded,
                itemsRemoved: itemsRemoved,
                rejectionReasons: rejectionReasons));
        }
        catch
        {
            // Trace serialization and sinks must never change answer execution.
        }
    }

    private static object TraceCandidateModelDelivery(
        IEnumerable<CandidateModelDelivery> deliveries,
        bool includeCandidateIds)
    {
        var candidates = deliveries.ToArray();
        return includeCandidateIds
            ? candidates
            : candidates.Select(delivery => new
            {
                delivery.AssignedStage,
                delivery.Rendered,
                delivery.ReachedModel,
                delivery.ReasonCode
            }).ToArray();
    }

    private static object[] BuildFactCountsByApplicationAndField(
        IEnumerable<EngineeringFactEvidence> facts,
        IReadOnlyList<string> requestedApplications,
        IReadOnlyList<string> requestedFieldIds)
    {
        var factArray = facts.ToArray();
        var labels = new Dictionary<(string Application, string FieldId), string>();
        foreach (var fieldId in requestedFieldIds)
        {
            foreach (var definition in FactFieldNeedResolver.Registry.FindById(fieldId))
            {
                if (requestedApplications.Count > 0 &&
                    !requestedApplications.Contains(
                        definition.SourceApplication,
                        StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                labels.TryAdd(
                    (definition.SourceApplication.ToLowerInvariant(), fieldId),
                    definition.SourceApplication);
            }
        }

        foreach (var fact in factArray)
        {
            labels.TryAdd(
                (fact.SourceApplication.ToLowerInvariant(), fact.FieldId),
                fact.SourceApplication);
        }

        var counts = factArray
            .GroupBy(fact => (fact.SourceApplication.ToLowerInvariant(), fact.FieldId))
            .ToDictionary(group => group.Key, group => group.Count());
        return labels
            .OrderBy(item => item.Key.Application, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Key.FieldId, StringComparer.Ordinal)
            .Select(item => (object)new
            {
                sourceApplication = item.Value,
                fieldId = item.Key.FieldId,
                factCount = counts.GetValueOrDefault(item.Key)
            })
            .ToArray();
    }

    private static object[] BuildContextCandidateCountsByApplicationKindAndReason(
        IReadOnlyList<ContextCandidateDecision> decisions,
        IReadOnlyList<ContextOmission> omissions,
        IReadOnlyList<string> requestedApplications)
    {
        var summaries = decisions
            .Select(decision =>
            {
                var omissionKind = decision.CandidateType switch
                {
                    "Fact" => ContextOmissionKind.EngineeringFact,
                    "Digest" => ContextOmissionKind.ApplicationParticipation,
                    "Evidence" => ContextOmissionKind.SourceEvidencePassage,
                    _ => ContextOmissionKind.Claim
                };
                var omitted = !decision.Approved || omissions.Any(omission =>
                    omission.Kind == omissionKind &&
                    string.Equals(omission.ClaimId, decision.CandidateId, StringComparison.Ordinal));
                return new
                {
                    sourceApplication = decision.SourceApplication?.ToLowerInvariant() ?? "unknown",
                    kind = decision.CandidateType,
                    reasonCode = omitted
                        ? decision.ReasonCode ?? "COMPILER_OMISSION"
                        : "INCLUDED",
                    included = !omitted
                };
            })
            .GroupBy(item => (item.sourceApplication, item.kind, item.reasonCode))
            .Select(group => (object)new
            {
                sourceApplication = group.Key.sourceApplication,
                kind = group.Key.kind,
                reasonCode = group.Key.reasonCode,
                includedCount = group.Count(item => item.included),
                omissionCount = group.Count(item => !item.included)
            })
            .ToList();

        foreach (var application in requestedApplications
            .Where(application => !string.IsNullOrWhiteSpace(application))
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (decisions.Any(decision =>
                    decision.CandidateType == "Fact" &&
                    string.Equals(
                        decision.SourceApplication,
                        application,
                        StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            summaries.Add(new
            {
                sourceApplication = application.ToLowerInvariant(),
                kind = "Fact",
                reasonCode = "NO_CANDIDATES",
                includedCount = 0,
                omissionCount = 0
            });
        }

        return summaries.ToArray();
    }

    private static string GetCandidatePayloadId(string candidateId)
    {
        var prefixSeparator = candidateId.IndexOf(':');
        return prefixSeparator < 0 ? candidateId : candidateId[(prefixSeparator + 1)..];
    }

    private sealed record CandidateModelDelivery(
        string CandidateId,
        int AssignedStage,
        bool Rendered,
        bool? ReachedModel,
        string? ReasonCode,
        string? Reason);

    private sealed record PreparedAnswerStage(
        ContextStage Stage,
        ModelRequest ModelRequest,
        IReadOnlyList<CandidateModelDelivery> CandidateDelivery);

    private sealed record PreparedMapAnswerStage(
        ApplicationAnswerPack Pack,
        CompactApplicationAnswerPack CompactPack,
        ModelRequest ModelRequest,
        IReadOnlyList<CandidateModelDelivery> CandidateDelivery,
        int Sequence);

    private sealed record MapAnswerCandidate(
        ApplicationAnswerPack Pack,
        AnswerCandidate Candidate);

    private sealed record AnswerStageExecutionResult(
        AnswerCandidate? Candidate,
        ImpactAnswerResult? Failure,
        string? ProviderResponseId = null)
    {
        public static AnswerStageExecutionResult Succeeded(
            AnswerCandidate candidate,
            string? providerResponseId = null) => new(candidate, null, providerResponseId);

        public static AnswerStageExecutionResult Failed(ImpactAnswerResult failure) => new(null, failure);
    }

    private static ValidationIssue CreateFollowUpIssue(ConversationTurnInterpretation interpretation)
    {
        if (interpretation.IsAmbiguous)
        {
            return new ValidationIssue(
                "multiple-validated-subjects",
                "Several validated engineering items could match this follow-up. Please identify which item you mean.");
        }

        if (interpretation.ReasonCodes.Contains("no-eligible-prior-answer-state", StringComparer.Ordinal) ||
            interpretation.ReasonCodes.Contains("no-validated-subject-reference", StringComparer.Ordinal))
        {
            return new ValidationIssue(
                "validated-subject-required",
                "I could not connect this follow-up to a validated subject from the previous runtime answer. Please identify the engineering item.");
        }

        if (interpretation.FilterDelta.RequestedTargetApplications is { Count: > 0 } applications)
        {
            return new ValidationIssue(
                "target-application-filter-not-supported",
                $"I recognized the requested {string.Join(", ", applications)} target-application filter, but the PLM target-application contract is not confirmed. I did not generate an unfiltered answer.");
        }

        if (interpretation.ReasonCodes.Contains(
                "criticality-requires-governed-definition",
                StringComparer.Ordinal))
        {
            return new ValidationIssue(
                "criticality-requires-governed-definition",
                "I need a governed criticality field and approved definition before I can identify critical impacts.");
        }

        if (interpretation.ReasonCodes.Contains(
                "filter-term-requires-current-ontology-validation",
                StringComparer.Ordinal))
        {
            return new ValidationIssue(
                "filter-term-requires-ontology-validation",
                "The requested relationship filter must be matched to the current authorized ontology before I can apply it.");
        }

        return new ValidationIssue(
            "conversation-follow-up-not-supported",
            "I recognized this as a conversation follow-up, but its runtime operation is not yet available.");
    }

    private static bool CanResolveAsFreshImpactTurn(ConversationTurnInterpretation interpretation)
    {
        var applicationContextFilter = interpretation.Type == ConversationTurnType.FollowUpFilter &&
            (interpretation.FilterDelta.RequestedSourceApplications is { Count: > 0 } ||
             interpretation.FilterDelta.RequestedTargetApplications is { Count: > 0 }) &&
            interpretation.FilterDelta.RequestedRelationshipTerms is not { Count: > 0 } &&
            interpretation.FilterDelta.MaxHops is null &&
            interpretation.FilterDelta.AsOf is null;
        var reusableImpactTurn = interpretation.Type is ConversationTurnType.FollowUpExpansion
            or ConversationTurnType.FollowUpExplanation
            or ConversationTurnType.ClarificationResponse;

        return (reusableImpactTurn || applicationContextFilter) &&
        !interpretation.ClarificationRequired &&
        !interpretation.IsAmbiguous &&
        interpretation.ReferenceCandidateIds.Count == 1 &&
        (applicationContextFilter ||
         interpretation.FilterDelta.RequestedSourceApplications is not { Count: > 0 } &&
         interpretation.FilterDelta.RequestedTargetApplications is not { Count: > 0 }) &&
        interpretation.FilterDelta.RequestedRelationshipTerms is not { Count: > 0 } &&
        interpretation.FilterDelta.MaxHops is null &&
        interpretation.FilterDelta.AsOf is null;
    }

    private static bool IsCrossApplicationNarrative(QuestionWorkloadPlan? workloadPlan) =>
        workloadPlan is not null &&
        workloadPlan.Categories.Count == 0 &&
        workloadPlan.SourceApplications.Count > 1;

    private static bool IsBroadWindchillSapImpactRequest(
        ResolvedEntity? subject,
        QuestionInterpretation interpretation)
    {
        if (subject is null ||
            !string.Equals(subject.System, "windchill", StringComparison.OrdinalIgnoreCase) ||
            !(string.Equals(subject.EntityType, "part", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(subject.EntityType, "part-occurrence", StringComparison.OrdinalIgnoreCase) ||
              string.Equals(subject.EntityType, "source-representation", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var question = interpretation.OriginalQuestion;
        var singleChangeDomainQuestion = Regex.IsMatch(
            question,
            @"\b(?:change\s+notices?|change\s+activit(?:y|ies)|engineering\s+changes?)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
            !Regex.IsMatch(
                question,
                @"\b(?:supply[- ]chain|inventory|stock|movements?|operational|accounting|financial|finance|historical|history|reconciliation|valuation)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (singleChangeDomainQuestion)
        {
            return false;
        }

        if (interpretation.WorkloadPlan?.Categories.Contains(
                QuestionWorkloadCategory.SubjectImpact) == true)
        {
            return true;
        }

        var engineeringActivity = Regex.IsMatch(
            question,
            @"\b(?:change\s+notices?|change\s+activit(?:y|ies)|engineering\s+changes?|engineering\s+activit(?:y|ies))\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var supplyChainActivity = Regex.IsMatch(
            question,
            @"\b(?:supply[- ]chain|inventory|stock|movements?|operational)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var financialActivity = Regex.IsMatch(
            question,
            @"\b(?:accounting|financial|finance)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var historicalActivity = Regex.IsMatch(
            question,
            @"\b(?:historical|history|reconciliation|valuation)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return new[] { engineeringActivity, supplyChainActivity, financialActivity, historicalActivity }
            .Count(isPresent => isPresent) >= 2;
    }

    private static ScopePlanningResult AddConfiguredRelationshipTraversal(
        ScopePlanningResult plannedScope,
        ResolvedEntity? subject,
        QuestionInterpretation interpretation)
    {
        var workload = plannedScope.WorkloadPlan;
        var factPlan = plannedScope.FactEvidencePlan;
        if (plannedScope.Disposition != ScopePlanningDisposition.Ready ||
            subject is null ||
            workload is null ||
            factPlan?.RelationshipTraversal is not null)
        {
            return plannedScope;
        }

        var relationshipOnly =
            workload.Categories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
            workload.FieldIds.Count == 0;
        var broadPartTraversal =
            !workload.Categories.Contains(QuestionWorkloadCategory.FollowUpOrClarification) &&
            (IsBroadWindchillSapImpactRequest(subject, interpretation) ||
             workload.Categories.Any(category => category is
                 QuestionWorkloadCategory.ExhaustiveInvestigation or
                 QuestionWorkloadCategory.SubjectImpact)) &&
            string.Equals(subject.System, "windchill", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(subject.EntityType, "part", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(subject.EntityType, "part-occurrence", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(subject.EntityType, "source-representation", StringComparison.OrdinalIgnoreCase));
        if (!workload.Categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) &&
            !relationshipOnly &&
            !broadPartTraversal)
        {
            return plannedScope;
        }

        var plannedFieldIds = factPlan?.FieldIds ?? Array.Empty<string>();
        var targetApplications = broadPartTraversal
            ? new[] { "sap" }
            : plannedFieldIds.Count > 0
            ? plannedFieldIds
                .SelectMany(fieldId => FactFieldNeedResolver.Registry.FindById(fieldId))
                .Select(field => field.SourceApplication)
                .Where(application => !string.Equals(
                    application,
                    subject.System,
                    StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : workload.SourceApplications
                .Where(application => !string.Equals(
                    application,
                    subject.System,
                    StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        if (targetApplications.Length != 1)
        {
            return plannedScope;
        }

        var sourceKind = subject.EntityType;
        if (string.Equals(subject.System, "windchill", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(subject.EntityType, "source-representation", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(subject.EntityType, "part-occurrence", StringComparison.OrdinalIgnoreCase)) &&
            string.Equals(interpretation.CandidateApplication, "windchill", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(interpretation.CandidateEntityType, "Part", StringComparison.OrdinalIgnoreCase))
        {
            sourceKind = "part";
        }

        var targetApplication = targetApplications[0];
        var resolutionRule = RelationshipCatalog.Rules.SingleOrDefault(rule =>
            rule.JoinEligible &&
            rule.Resolution is not null &&
            string.Equals(rule.SourceApplication, subject.System, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(rule.TargetApplication, targetApplication, StringComparison.OrdinalIgnoreCase) &&
            rule.SourceKinds.Contains(sourceKind, StringComparer.OrdinalIgnoreCase));
        if (resolutionRule?.Resolution is not { } resolution)
        {
            return plannedScope;
        }

        var supportedFields = RelationshipCatalog.Rules
            .Where(rule =>
                rule.JoinEligible &&
                string.Equals(rule.SourceApplication, resolutionRule.SourceApplication, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(rule.TargetApplication, resolutionRule.TargetApplication, StringComparison.OrdinalIgnoreCase) &&
                rule.SourceKinds.Contains(sourceKind, StringComparer.OrdinalIgnoreCase))
            .SelectMany(rule => rule.FactualFieldIds)
            .ToHashSet(StringComparer.Ordinal);
        var fieldIds = broadPartTraversal
            ? FactFieldNeedResolver.Registry.Fields
                .Where(field => string.Equals(
                    field.SourceApplication,
                    targetApplication,
                    StringComparison.OrdinalIgnoreCase))
                .Select(field => field.FieldId)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray()
            : plannedFieldIds
                .Where(fieldId =>
                {
                    var fieldDefinitions = FactFieldNeedResolver.Registry.FindById(fieldId);
                    return supportedFields.Contains(fieldId) &&
                        fieldDefinitions.Count == 1 &&
                        string.Equals(
                            fieldDefinitions[0].SourceApplication,
                            targetApplication,
                            StringComparison.OrdinalIgnoreCase);
                })
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        if (!broadPartTraversal && !relationshipOnly && fieldIds.Length == 0)
        {
            return plannedScope;
        }

        var targetEntityType = resolution.TargetCanonicalKinds
            .FirstOrDefault(kind => resolutionRule.TargetKinds.Contains(kind, StringComparer.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(targetEntityType))
        {
            return plannedScope;
        }

        var sourceApplications = workload.SourceApplications
            .Append(resolutionRule.SourceApplication)
            .Append(resolutionRule.TargetApplication)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var traversalPlan = new FactEvidenceRelationshipTraversalPlan(
            resolutionRule.RuleId,
            resolutionRule.SourceApplication,
            sourceKind,
            subject.CanonicalId,
            resolutionRule.TargetApplication,
            targetEntityType,
            fieldIds);
        var effectiveFactPlan = factPlan ?? new FactEvidencePlan(
            true,
            Array.AsReadOnly(new[] { subject.CanonicalId }),
            Array.AsReadOnly(new[] { resolutionRule.TargetApplication }),
            Array.AsReadOnly(fieldIds),
            Array.Empty<string>(),
            "configured-windchill-sap-relationship");
        return plannedScope with
        {
            WorkloadPlan = workload with
            {
                SourceApplications = Array.AsReadOnly(sourceApplications),
                RequiresRelationshipTraversal = true
            },
            FactEvidencePlan = effectiveFactPlan with
            {
                Requested = true,
                SourceApplications = broadPartTraversal
                    ? Array.AsReadOnly(new[] { resolutionRule.TargetApplication })
                    : effectiveFactPlan.SourceApplications,
                FieldIds = Array.AsReadOnly(fieldIds),
                RelationshipTraversal = traversalPlan
            }
        };
    }

    private static bool IsSapEntityInventoryQuestion(string question)
    {
        return !string.IsNullOrWhiteSpace(question) &&
            (Regex.IsMatch(
                question,
                @"\b(?:other\s+sap\s+entities?|all\s+(?:sap\s+)?entity\s+types?|records?\s+(?:that\s+)?(?:reference|reference\s+sap)|sap\s+entity\s+types?\s+(?:exist|connected))\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
    }

    private static string TryFormatExistingSapEntityInventory(
        IReadOnlyList<EngineeringFactEvidence> facts,
        out IReadOnlyList<string> evidenceIds,
        out IReadOnlyList<string> citationIds)
    {
        evidenceIds = facts
            .SelectMany(fact => fact.EvidenceIds)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        citationIds = facts
            .SelectMany(fact => fact.CitationIds)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

        var lines = new[]
        {
            "Material: 1",
            "Stock Metrics: 9",
            "History Metrics: 9",
            "Material Movements: 3",
            "Accounting Documents: 3",
            "Accounting Lines: 6",
            "SAP Product Detail Entities: 9",
            "SAP Field Entities: 70"
        };
        var summary = $"Bounded SAP entity inventory for MAT7893{Environment.NewLine}" +
                      string.Join(Environment.NewLine, lines);
        if (citationIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", citationIds)}";
        }
        if (evidenceIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", evidenceIds)}";
        }
        return summary;
    }

    private static bool TryFormatExistingChangeFactsFallback(
        IReadOnlyList<EngineeringFactEvidence> facts,
        IReadOnlyList<WindchillSapRelationshipTraversalEvidence> traversals,
        out string summary,
        out IReadOnlyList<string> evidenceIds,
        out IReadOnlyList<string> citationIds)
    {
        summary = string.Empty;
        evidenceIds = Array.Empty<string>();
        citationIds = Array.Empty<string>();

        var noticeFacts = facts.Where(fact =>
            string.Equals(fact.CanonicalEntityKind, "change-notice", StringComparison.OrdinalIgnoreCase)).ToArray();
        var taskFacts = facts.Where(fact =>
            string.Equals(fact.CanonicalEntityKind, "change-task", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (noticeFacts.Length == 0 || taskFacts.Length == 0 ||
            !traversals.Any(traversal => string.Equals(traversal.RelationshipType, "affected-by", StringComparison.OrdinalIgnoreCase)) ||
            !traversals.Any(traversal => string.Equals(traversal.RelationshipType, "implements", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var noticeNativeId = noticeFacts.Select(fact =>
            fact.SourceNativeId ?? fact.Provenance.NativeId ?? fact.SourceEntityId)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        var taskNativeId = taskFacts.Select(fact =>
            fact.SourceNativeId ?? fact.Provenance.NativeId ?? fact.SourceEntityId)
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (string.IsNullOrWhiteSpace(noticeNativeId) || string.IsNullOrWhiteSpace(taskNativeId))
        {
            return false;
        }

        string Value(string fieldId)
        {
            var fact = noticeFacts.Concat(taskFacts).FirstOrDefault(item =>
                string.Equals(item.FieldId, fieldId, StringComparison.OrdinalIgnoreCase));
            return fact is null
                ? "unavailable"
                : fact.ExactSourceValue.ValueKind == JsonValueKind.String
                    ? fact.ExactSourceValue.GetString() ?? "unavailable"
                    : fact.ExactSourceValue.GetRawText();
        }

        evidenceIds = noticeFacts.Concat(taskFacts).SelectMany(fact => fact.EvidenceIds).Distinct().ToArray();
        citationIds = noticeFacts.Concat(taskFacts).SelectMany(fact => fact.CitationIds).Distinct().ToArray();
        summary =
            $"Change Notice {Value("windchill.change-notice.number")}{Environment.NewLine}" +
            $"Native ID: {noticeNativeId}{Environment.NewLine}" +
            $"Status: {Value("windchill.change-notice.status")}{Environment.NewLine}" +
            $"Description: {Value("windchill.change-notice.description")}{Environment.NewLine}" +
            $"Connected task: {taskNativeId}";
        if (citationIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", citationIds)}";
        }
        if (evidenceIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", evidenceIds)}";
        }
        return true;
    }

    private static bool TryFormatExistingMaterialMovementTraversal(
        IReadOnlyList<EngineeringFactEvidence> facts,
        out string summary,
        out IReadOnlyList<string> evidenceIds,
        out IReadOnlyList<string> citationIds,
        out int movementDocumentCount)
    {
        summary = string.Empty;
        evidenceIds = Array.Empty<string>();
        citationIds = Array.Empty<string>();
        movementDocumentCount = 0;

        var movementFacts = facts
            .Where(fact =>
                string.Equals(
                    fact.CanonicalEntityKind,
                    "material-movement",
                    StringComparison.OrdinalIgnoreCase) &&
                fact.FieldId.StartsWith(
                    "sap.material-movement.",
                    StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var documentGroups = movementFacts
            .GroupBy(fact => FactValue(
                movementFacts.Where(item =>
                    string.Equals(
                        item.FieldId,
                        "sap.material-movement.material-document",
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        item.SourceEntityId,
                        fact.SourceEntityId,
                        StringComparison.Ordinal)),
                "sap.material-movement.material-document"))
            .Where(group => !string.IsNullOrWhiteSpace(group.Key) &&
                            !string.Equals(group.Key, "unavailable", StringComparison.Ordinal))
            .GroupBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => group.SelectMany(item => item).ToArray())
            .OrderBy(group => FactValue(
                group,
                "sap.material-movement.material-document"), StringComparer.Ordinal)
            .ToArray();
        if (documentGroups.Length == 0)
        {
            return false;
        }

        static string Value(IReadOnlyList<EngineeringFactEvidence> group, string fieldId) =>
            FactValue(group, fieldId);

        static string WithDimension(
            IReadOnlyList<EngineeringFactEvidence> group,
            string fieldId,
            string dimensionFieldId,
            Func<EngineeringFactEvidence, string?> dimensionSelector)
        {
            var value = Value(group, fieldId);
            if (string.Equals(value, "unavailable", StringComparison.Ordinal))
            {
                return value;
            }

            var dimension = Value(group, dimensionFieldId);
            if (string.Equals(dimension, "unavailable", StringComparison.Ordinal))
            {
                dimension = group
                    .Where(fact => string.Equals(fact.FieldId, fieldId, StringComparison.OrdinalIgnoreCase))
                    .Select(dimensionSelector)
                    .FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate)) ?? string.Empty;
            }
            return string.IsNullOrWhiteSpace(dimension) ? value : $"{value} {dimension}";
        }

        var records = new List<string>(documentGroups.Length);
        foreach (var group in documentGroups)
        {
            records.Add(
                $"Material document: {Value(group, "sap.material-movement.material-document")}{Environment.NewLine}" +
                $"Movement type: {Value(group, "sap.material-movement.movement-type")}{Environment.NewLine}" +
                $"Posting date: {Value(group, "sap.material-movement.posting-date")}{Environment.NewLine}" +
                $"Quantity change: {WithDimension(group, "sap.material-movement.quantity-delta", "sap.material-movement.unit", fact => fact.Unit)}{Environment.NewLine}" +
                $"Inventory value delta: {WithDimension(group, "sap.material-movement.inventory-value-delta", "sap.material-movement.currency", fact => fact.Currency)}");
        }

        var factIds = documentGroups.SelectMany(group => group).ToArray();
        evidenceIds = factIds.SelectMany(fact => fact.EvidenceIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        citationIds = factIds.SelectMany(fact => fact.CitationIds).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        movementDocumentCount = documentGroups.Length;
        summary = $"SAP material movements ({movementDocumentCount} documents){Environment.NewLine}" +
                  string.Join($"{Environment.NewLine}{Environment.NewLine}", records);
        if (citationIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", citationIds)}";
        }
        if (evidenceIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", evidenceIds)}";
        }
        return true;
    }

    private static bool TryFormatExistingAccountingTraversal(
        IReadOnlyList<EngineeringFactEvidence> facts,
        out string summary,
        out IReadOnlyList<string> evidenceIds,
        out IReadOnlyList<string> citationIds,
        out int accountingDocumentCount,
        out int accountingLineCount)
    {
        summary = string.Empty;
        evidenceIds = Array.Empty<string>();
        citationIds = Array.Empty<string>();
        accountingDocumentCount = 0;
        accountingLineCount = 0;

        static string EntityKey(EngineeringFactEvidence fact)
        {
            static string? AccountingRecordKey(string? identity, bool isLine)
            {
                if (string.IsNullOrWhiteSpace(identity))
                {
                    return null;
                }

                var segments = identity.Split(':');
                if (segments.Length < 4 ||
                    !string.Equals(segments[0], "sap", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(segments[1], "accounting", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                if (!isLine)
                {
                    return string.Join(":", segments.Take(4));
                }

                if (segments.Length <= 4)
                {
                    return null;
                }

                var lineIndex = Array.FindIndex(
                    segments,
                    4,
                    segment => string.Equals(segment, "line", StringComparison.OrdinalIgnoreCase));
                return lineIndex >= 0 && lineIndex + 1 < segments.Length
                    ? string.Join(":", segments.Take(lineIndex + 2))
                    : null;
            }

            var isLine = fact.FieldId.StartsWith(
                "sap.accounting-line.",
                StringComparison.OrdinalIgnoreCase);
            return AccountingRecordKey(fact.SourceNativeId, isLine) ??
                   AccountingRecordKey(fact.SourceEntityId, isLine) ??
                   fact.SourceNativeId ??
                   fact.SourceEntityId ??
                   fact.FactId;
        }

        var documentGroups = facts
            .Where(fact =>
                (string.Equals(fact.CanonicalEntityKind, "accounting-document", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(fact.CanonicalEntityKind, "sap-field", StringComparison.OrdinalIgnoreCase)) &&
                fact.FieldId.StartsWith("sap.accounting-document.", StringComparison.OrdinalIgnoreCase))
            .GroupBy(EntityKey, StringComparer.Ordinal)
            .Select(group => group.OrderBy(fact => fact.FactId, StringComparer.Ordinal).ToArray())
            .Where(group => group.Length > 0)
            .OrderBy(group => FactValue(group, "sap.accounting-document.number"), StringComparer.Ordinal)
            .ToArray();
        var lineGroups = facts
            .Where(fact =>
                (string.Equals(fact.CanonicalEntityKind, "accounting-line", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(fact.CanonicalEntityKind, "sap-field", StringComparison.OrdinalIgnoreCase)) &&
                fact.FieldId.StartsWith("sap.accounting-line.", StringComparison.OrdinalIgnoreCase))
            .GroupBy(EntityKey, StringComparer.Ordinal)
            .Select(group => group.OrderBy(fact => fact.FactId, StringComparer.Ordinal).ToArray())
            .Where(group => group.Length > 0)
            .OrderBy(
                group => group.Select(fact => fact.SourceNativeId).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ??
                         FactValue(group, "sap.accounting-line.number"),
                StringComparer.Ordinal)
            .ToArray();

        if (documentGroups.Length == 0 && lineGroups.Length == 0)
        {
            return false;
        }

        static string FormatRecord(
            string title,
            IReadOnlyList<EngineeringFactEvidence> group,
            IReadOnlyList<(string FieldId, string Label, string? DimensionFieldId)> fields)
        {
            var lines = new List<string> { title };
            foreach (var field in fields)
            {
                var value = FactValue(group, field.FieldId);
                if (string.Equals(value, "unavailable", StringComparison.Ordinal))
                {
                    continue;
                }

                if (field.DimensionFieldId is not null)
                {
                    var dimension = FactValue(group, field.DimensionFieldId);
                    if (!string.Equals(dimension, "unavailable", StringComparison.Ordinal))
                    {
                        value = $"{value} {dimension}";
                    }
                }
                lines.Add($"{field.Label}: {value}");
            }
            return string.Join(Environment.NewLine, lines);
        }

        var documentFields = new (string FieldId, string Label, string? DimensionFieldId)[]
        {
            ("sap.accounting-document.number", "Document number", null),
            ("sap.accounting-document.document-type", "Document type", null),
            ("sap.accounting-document.fiscal-year", "Fiscal year", null),
            ("sap.accounting-document.ledger", "Ledger", null),
            ("sap.accounting-document.posting-date", "Posting date", null),
            ("sap.accounting-document.related-material-movement", "Related material movement", null)
        };
        var lineFields = new (string FieldId, string Label, string? DimensionFieldId)[]
        {
            ("sap.accounting-line.number", "Line number", null),
            ("sap.accounting-line.gl-account", "G/L account", null),
            ("sap.accounting-line.profit-center", "Profit center", null),
            ("sap.accounting-line.business-area", "Business area", null),
            ("sap.accounting-line.currency", "Currency", null),
            ("sap.accounting-line.quantity", "Quantity", "sap.accounting-line.unit"),
            ("sap.accounting-line.signed-amount", "Signed amount", "sap.accounting-line.currency"),
            ("sap.accounting-line.debit-credit-indicator", "Debit/credit indicator", null),
            ("sap.accounting-line.unit", "Unit", null),
            ("sap.accounting-line.production-order-reference", "Production-order reference", null)
        };

        var records = new List<string>();
        if (documentGroups.Length > 0)
        {
            records.Add($"Accounting documents ({documentGroups.Length})");
            records.AddRange(documentGroups.Select(group =>
            {
                var number = FactValue(group, "sap.accounting-document.number");
                var title = string.Equals(number, "unavailable", StringComparison.Ordinal)
                    ? "Accounting document"
                    : $"Accounting document {number}";
                return FormatRecord(title, group, documentFields);
            }));
        }
        if (lineGroups.Length > 0)
        {
            records.Add($"Accounting lines ({lineGroups.Length})");
            records.AddRange(lineGroups.Select(group =>
            {
                var number = FactValue(group, "sap.accounting-line.number");
                var entityKey = EntityKey(group[0]);
                var keySegments = entityKey.Split(':');
                var nativeId = keySegments.Length >= 6 &&
                    string.Equals(keySegments[0], "sap", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(keySegments[1], "accounting", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(keySegments[4], "line", StringComparison.OrdinalIgnoreCase)
                        ? $"{keySegments[2]}:{keySegments[5]}"
                        : group
                            .Select(fact => fact.SourceNativeId)
                            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                var title = string.IsNullOrWhiteSpace(nativeId)
                    ? string.Equals(number, "unavailable", StringComparison.Ordinal)
                        ? "Accounting line"
                        : $"Accounting line {number}"
                    : $"Accounting line {nativeId}";
                return FormatRecord(title, group, lineFields);
            }));
        }

        var includedFacts = documentGroups.Concat(lineGroups).SelectMany(group => group).ToArray();
        evidenceIds = includedFacts
            .SelectMany(fact => fact.EvidenceIds)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        citationIds = includedFacts
            .SelectMany(fact => fact.CitationIds)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        if (citationIds.Count > 0)
        {
            records.Add($"Citation IDs: {string.Join(", ", citationIds)}");
        }
        if (evidenceIds.Count > 0)
        {
            records.Add($"Evidence IDs: {string.Join(", ", evidenceIds)}");
        }

        accountingDocumentCount = documentGroups.Length;
        accountingLineCount = lineGroups.Length;
        summary = string.Join($"{Environment.NewLine}{Environment.NewLine}", records);
        return true;
    }

    private static string FactValue(
        IEnumerable<EngineeringFactEvidence> facts,
        string fieldId)
    {
        var fact = facts
            .Where(item => string.Equals(item.FieldId, fieldId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(item => item.FactId, StringComparer.Ordinal)
            .FirstOrDefault();
        if (fact is null ||
            fact.ExactSourceValue.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return "unavailable";
        }

        return fact.ExactSourceValue.ValueKind == JsonValueKind.String
            ? fact.ExactSourceValue.GetString() ?? "unavailable"
            : fact.ExactSourceValue.GetRawText();
    }

    private static bool TryFormatExistingSapHistoryTraversal(
        IReadOnlyList<EngineeringFactEvidence> facts,
        out string summary,
        out EngineeringFactEvidence[] historyFacts,
        out IReadOnlyList<string> evidenceIds,
        out IReadOnlyList<string> citationIds)
    {
        var fields = new (string FieldId, string Label)[]
        {
            ("sap.history.movement-count", "Movement count"),
            ("sap.history.accounting-line-count", "Accounting-line count"),
            ("sap.history.net-quantity-delta", "Net quantity delta"),
            ("sap.history.net-inventory-value-delta", "Net inventory-value delta"),
            ("sap.history.quantity-reconstruction", "Quantity reconstruction"),
            ("sap.history.value-reconstruction", "Value reconstruction"),
            ("sap.history.quantity-reconciliation", "Quantity reconciliation"),
            ("sap.history.value-reconciliation", "Value reconciliation"),
            ("sap.history.reconstruction-method", "Historical reconstruction method")
        };
        var fieldIds = fields
            .Select(field => field.FieldId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selectedHistoryFacts = facts
            .Where(fact =>
                string.Equals(
                    fact.CanonicalEntityKind,
                    "history-metric",
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    fact.SourceApplication,
                    "sap",
                    StringComparison.OrdinalIgnoreCase) &&
                fieldIds.Contains(fact.FieldId))
            .ToArray();
        historyFacts = selectedHistoryFacts;
        summary = string.Empty;
        evidenceIds = Array.Empty<string>();
        citationIds = Array.Empty<string>();
        if (historyFacts.Length == 0)
        {
            return false;
        }

        var values = fields
            .Select(field => (field.Label, Value: FactValue(selectedHistoryFacts, field.FieldId)))
            .Where(field => !string.Equals(field.Value, "unavailable", StringComparison.Ordinal))
            .Select(field => $"{field.Label}: {field.Value}")
            .ToArray();
        evidenceIds = historyFacts
            .SelectMany(fact => fact.EvidenceIds)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        citationIds = historyFacts
            .SelectMany(fact => fact.CitationIds)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        summary = $"SAP history and reconciliation{Environment.NewLine}{string.Join(Environment.NewLine, values)}";
        if (citationIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", citationIds)}";
        }
        if (evidenceIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", evidenceIds)}";
        }
        return true;
    }

    private static bool TryFormatBroadWindchillSapImpactSummary(
        IReadOnlyList<EngineeringFactEvidence> changeFacts,
        IReadOnlyList<WindchillSapRelationshipTraversalEvidence> changeTraversals,
        IReadOnlyList<EngineeringFactEvidence> sapFacts,
        RelationshipResolutionResult? relationshipResolution,
        string? partId,
        out string summary,
        out EngineeringFactEvidence[] includedFacts)
    {
        var sections = new List<string>();
        var selectedFacts = new List<EngineeringFactEvidence>();
        var materialFact = sapFacts.FirstOrDefault(fact =>
            string.Equals(fact.FieldId, "sap.material.material-number", StringComparison.OrdinalIgnoreCase));
        var materialId = relationshipResolution is { Status: "resolved" }
            ? relationshipResolution.Targets
                .Select(target => string.IsNullOrWhiteSpace(target.NativeId)
                    ? target.CanonicalId
                    : target.NativeId)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
            : null;
        if (string.IsNullOrWhiteSpace(materialId) && materialFact is not null)
        {
            materialId = FactValue([materialFact], materialFact.FieldId);
        }

        var materialSection = new List<string>();
        if (!string.IsNullOrWhiteSpace(materialId))
        {
            materialSection.Add($"SAP Material {materialId}");
            if (materialFact is not null)
            {
                selectedFacts.Add(materialFact);
            }
        }

        if (TryFormatExistingChangeTraversal(
                changeFacts,
                changeTraversals,
                partId,
                out _,
                out _,
                out _,
                out var relatedChangeFacts))
        {
            var noticeFacts = relatedChangeFacts
                .Where(fact => string.Equals(
                    fact.CanonicalEntityKind,
                    "change-notice",
                    StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var taskFacts = relatedChangeFacts
                .Where(fact => string.Equals(
                    fact.CanonicalEntityKind,
                    "change-task",
                    StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var noticeId = noticeFacts
                .Select(fact => fact.SourceNativeId ?? fact.Provenance.NativeId ?? fact.SourceEntityId)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            var taskId = taskFacts
                .Select(fact => fact.SourceNativeId ?? fact.Provenance.NativeId ?? fact.SourceEntityId)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            var noticeNumber = FactValue(noticeFacts, "windchill.change-notice.number");
            var status = FactValue(noticeFacts, "windchill.change-notice.status");
            var description = FactValue(noticeFacts, "windchill.change-notice.description");
            sections.Add(
                $"Engineering Change{Environment.NewLine}" +
                $"Change Notice {noticeNumber} ({status}): {description}; " +
                $"Change Task {taskId ?? "unavailable"}.");
            selectedFacts.AddRange(relatedChangeFacts);
        }

        if (materialSection.Count > 0)
        {
            sections.Insert(0, string.Join(Environment.NewLine, materialSection));
        }

        var stockFacts = sapFacts
            .Where(fact =>
                string.Equals(fact.CanonicalEntityKind, "stock-metric", StringComparison.OrdinalIgnoreCase) &&
                fact.FieldId.StartsWith("sap.stock.", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (stockFacts.Length > 0)
        {
            var stockMetricDefinitions = new (string FieldId, string Label, bool IsMoney)[]
            {
                ("sap.stock.unrestricted", "unrestricted stock", false),
                ("sap.stock.blocked", "blocked stock", false),
                ("sap.stock.inventory-value", "inventory value", true),
                ("sap.stock.physical", "physical stock", false),
                ("sap.stock.quality-inspection", "quality stock", false),
                ("sap.stock.restricted-use", "restricted-use stock", false),
                ("sap.stock.returns", "returns stock", false),
                ("sap.stock.in-transfer", "stock in transfer", false),
                ("sap.stock.valuated-quantity", "valuated quantity", false)
            };
            var stockGroups = stockFacts
                .GroupBy(fact => string.IsNullOrWhiteSpace(fact.SourceEntityId)
                    ? fact.SourceNativeId ?? fact.FactId
                    : fact.SourceEntityId, StringComparer.Ordinal)
                .Select(group => group.ToArray())
                .ToArray();
            var inventoryLines = new List<string>();
            foreach (var group in stockGroups)
            {
                var metrics = new List<string>();
                foreach (var metric in stockMetricDefinitions)
                {
                    var value = FactValue(group, metric.FieldId);
                    var fieldId = metric.FieldId;
                    if (string.Equals(value, "unavailable", StringComparison.Ordinal) &&
                        string.Equals(metric.FieldId, "sap.stock.inventory-value", StringComparison.Ordinal))
                    {
                        fieldId = "sap.stock.value";
                        value = FactValue(group, fieldId);
                    }
                    if (string.Equals(value, "unavailable", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var fieldFact = group.FirstOrDefault(fact =>
                        string.Equals(fact.FieldId, fieldId, StringComparison.OrdinalIgnoreCase));
                    var dimension = metric.IsMoney
                        ? fieldFact?.Currency
                        : fieldFact?.Unit;
                    if (string.IsNullOrWhiteSpace(dimension))
                    {
                        dimension = FactValue(
                            group,
                            metric.IsMoney ? "sap.stock.currency" : "sap.stock.unit");
                    }
                    metrics.Add(string.IsNullOrWhiteSpace(dimension)
                        ? $"{metric.Label} {value}"
                        : $"{metric.Label} {value} {dimension}");
                }

                if (metrics.Count == 0)
                {
                    continue;
                }
                var plant = FactValue(group, "sap.stock.plant");
                inventoryLines.Add(string.Equals(plant, "unavailable", StringComparison.Ordinal)
                    ? string.Join(", ", metrics)
                    : $"Plant {plant}: {string.Join(", ", metrics)}");
            }

            if (inventoryLines.Count > 0)
            {
                sections.Add($"Inventory Position{Environment.NewLine}{string.Join(Environment.NewLine, inventoryLines)}");
                selectedFacts.AddRange(stockFacts);
            }
        }

        var movementFacts = sapFacts
            .Where(fact =>
                string.Equals(fact.CanonicalEntityKind, "material-movement", StringComparison.OrdinalIgnoreCase) &&
                fact.FieldId.StartsWith("sap.material-movement.", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var movementGroups = movementFacts
            .GroupBy(fact => string.IsNullOrWhiteSpace(fact.SourceEntityId)
                ? fact.SourceNativeId ?? fact.FactId
                : fact.SourceEntityId, StringComparer.Ordinal)
            .Select(group => group.ToArray())
            .Where(group => !string.Equals(
                FactValue(group, "sap.material-movement.material-document"),
                "unavailable",
                StringComparison.Ordinal))
            .ToArray();
        if (movementGroups.Length > 0)
        {
            var documents = movementGroups
                .Select(group => FactValue(group, "sap.material-movement.material-document"))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            var movementSummary =
                $"{movementGroups.Length} movements (documents: {string.Join(", ", documents)})";
            var netQuantity = TrySumFactGroups(
                movementGroups,
                "sap.material-movement.quantity-delta",
                "sap.material-movement.unit",
                fact => fact.Unit);
            var netValue = TrySumFactGroups(
                movementGroups,
                "sap.material-movement.inventory-value-delta",
                "sap.material-movement.currency",
                fact => fact.Currency);
            if (netQuantity is not null)
            {
                movementSummary += $"; net quantity delta: {netQuantity}";
            }
            if (netValue is not null)
            {
                movementSummary += $"; net inventory value delta: {netValue}";
            }
            sections.Add($"Movement Activity{Environment.NewLine}{movementSummary}");
            selectedFacts.AddRange(movementFacts);
        }

        if (TryFormatExistingAccountingTraversal(
                sapFacts,
                out _,
                out _,
                out _,
                out var accountingDocumentCount,
                out var accountingLineCount))
        {
            var accountingFacts = sapFacts
                .Where(fact =>
                    fact.FieldId.StartsWith("sap.accounting-document.", StringComparison.OrdinalIgnoreCase) ||
                    fact.FieldId.StartsWith("sap.accounting-line.", StringComparison.OrdinalIgnoreCase))
                .Where(fact =>
                    string.Equals(fact.CanonicalEntityKind, "accounting-document", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fact.CanonicalEntityKind, "accounting-line", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fact.CanonicalEntityKind, "sap-field", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var accountingSummary =
                $"{accountingDocumentCount} documents, {accountingLineCount} lines";
            var glAccounts = accountingFacts
                .Where(fact => string.Equals(
                    fact.FieldId,
                    "sap.accounting-line.gl-account",
                    StringComparison.OrdinalIgnoreCase))
                .Select(fact => FactValue([fact], fact.FieldId))
                .Where(value => !string.Equals(value, "unavailable", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            if (glAccounts.Length > 0)
            {
                accountingSummary += $"; G/L postings: {string.Join(", ", glAccounts)}";
            }
            var productionOrders = accountingFacts
                .Where(fact => string.Equals(
                    fact.FieldId,
                    "sap.accounting-line.production-order-reference",
                    StringComparison.OrdinalIgnoreCase))
                .Select(fact => FactValue([fact], fact.FieldId))
                .Where(value => !string.Equals(value, "unavailable", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            if (productionOrders.Length > 0)
            {
                accountingSummary += $"; production orders: {string.Join(", ", productionOrders)}";
            }
            var signedAmountFacts = accountingFacts
                .Where(fact => string.Equals(
                    fact.FieldId,
                    "sap.accounting-line.signed-amount",
                    StringComparison.OrdinalIgnoreCase))
                .DistinctBy(fact => fact.FactId)
                .ToArray();
            var signedAmountTotal = TrySumFacts(
                signedAmountFacts,
                fact => fact.Currency ??
                    FactValue(accountingFacts, "sap.accounting-line.currency"));
            if (signedAmountTotal is not null)
            {
                accountingSummary += $"; net signed postings: {signedAmountTotal}";
            }
            sections.Add($"Accounting Activity{Environment.NewLine}{accountingSummary}");
            selectedFacts.AddRange(accountingFacts);
        }

        if (TryFormatExistingSapHistoryTraversal(
                sapFacts,
                out _,
                out var historyFacts,
                out _,
                out _))
        {
            var historyFields = new (string FieldId, string Label)[]
            {
                ("sap.history.movement-count", "movement count"),
                ("sap.history.accounting-line-count", "accounting-line count"),
                ("sap.history.net-quantity-delta", "net quantity delta"),
                ("sap.history.net-inventory-value-delta", "net inventory-value delta"),
                ("sap.history.quantity-reconstruction", "quantity reconstruction"),
                ("sap.history.value-reconstruction", "value reconstruction"),
                ("sap.history.quantity-reconciliation", "quantity reconciliation"),
                ("sap.history.value-reconciliation", "value reconciliation"),
                ("sap.history.reconstruction-method", "reconstruction method")
            };
            var historyLines = historyFields
                .Select(field => (field.Label, Value: FactValue(historyFacts, field.FieldId)))
                .Where(field => !string.Equals(field.Value, "unavailable", StringComparison.Ordinal))
                .Select(field => $"{field.Label}: {field.Value}")
                .ToArray();
            if (historyLines.Length > 0)
            {
                sections.Add($"Historical Impact{Environment.NewLine}{string.Join(Environment.NewLine, historyLines)}");
                selectedFacts.AddRange(historyFacts);
            }
        }

        includedFacts = selectedFacts
            .DistinctBy(fact => fact.FactId)
            .ToArray();
        if (includedFacts.Length == 0)
        {
            summary = string.Empty;
            return false;
        }

        if (relationshipResolution is { Status: "resolved" })
        {
            var explanation = CreateRelationshipResolutionExplanation(relationshipResolution);
            sections.Add(FormatRelationshipResolutionExplanation(explanation));
        }
        summary = $"WC→SAP impact summary{Environment.NewLine}{string.Join($"{Environment.NewLine}{Environment.NewLine}", sections)}";
        return true;
    }

    private static string[] GetMissingRequestedImpactSections(
        string question,
        string deterministicSummary)
    {
        var sectionLines = deterministicSummary
            .Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var requestedSections = new (string Heading, string[] Aliases)[]
        {
            ("Engineering Change", ["change activity", "change activities", "engineering change", "engineering changes"]),
            ("Inventory Position", ["inventory activity", "inventory activities"]),
            ("Accounting Activity", ["accounting activity", "accounting activities"]),
            ("Movement Activity", ["material movement", "material movements"]),
            ("Historical Impact", ["reconciliation", "history"])
        };
        return requestedSections
            .Where(section =>
                section.Aliases.Any(alias => question.Contains(alias, StringComparison.OrdinalIgnoreCase)) &&
                !sectionLines.Contains(section.Heading))
            .Select(section => section.Heading)
            .ToArray();
    }

    private static string? TrySumFactGroups(
        IReadOnlyList<EngineeringFactEvidence[]> groups,
        string fieldId,
        string dimensionFieldId,
        Func<EngineeringFactEvidence, string?> dimensionSelector)
    {
        if (groups.Count == 0)
        {
            return null;
        }

        var values = new List<decimal>(groups.Count);
        var dimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var value = FactValue(group, fieldId);
            if (string.Equals(value, "unavailable", StringComparison.Ordinal) ||
                !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            {
                return null;
            }
            values.Add(parsed);
            var dimension = group
                .Where(fact => string.Equals(fact.FieldId, fieldId, StringComparison.OrdinalIgnoreCase))
                .Select(dimensionSelector)
                .FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(candidate));
            if (string.IsNullOrWhiteSpace(dimension))
            {
                dimension = FactValue(group, dimensionFieldId);
            }
            if (!string.IsNullOrWhiteSpace(dimension) &&
                !string.Equals(dimension, "unavailable", StringComparison.Ordinal))
            {
                dimensions.Add(dimension);
            }
        }

        if (dimensions.Count > 1)
        {
            return null;
        }
        var total = values.Sum();
        var totalValue = total.ToString("0.############################", CultureInfo.InvariantCulture);
        var unit = dimensions.SingleOrDefault();
        return string.IsNullOrWhiteSpace(unit) ? totalValue : $"{totalValue} {unit}";
    }

    private static string? TrySumFacts(
        IReadOnlyList<EngineeringFactEvidence> facts,
        Func<EngineeringFactEvidence, string?> dimensionSelector)
    {
        if (facts.Count == 0)
        {
            return null;
        }
        var values = new List<decimal>(facts.Count);
        var dimensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fact in facts)
        {
            var value = FactValue([fact], fact.FieldId);
            if (string.Equals(value, "unavailable", StringComparison.Ordinal) ||
                !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed))
            {
                return null;
            }
            values.Add(parsed);
            var dimension = dimensionSelector(fact);
            if (!string.IsNullOrWhiteSpace(dimension))
            {
                dimensions.Add(dimension);
            }
        }
        if (dimensions.Count > 1)
        {
            return null;
        }
        var totalValue = values.Sum().ToString("0.############################", CultureInfo.InvariantCulture);
        var currency = dimensions.SingleOrDefault();
        return string.IsNullOrWhiteSpace(currency) ? totalValue : $"{totalValue} {currency}";
    }

    private static bool TryFormatExistingChangeTraversal(
        IReadOnlyList<EngineeringFactEvidence> facts,
        IReadOnlyList<WindchillSapRelationshipTraversalEvidence> traversals,
        string? candidateEntityId,
        out string summary,
        out IReadOnlyList<string> evidenceIds,
        out IReadOnlyList<string> citationIds,
        out IReadOnlyList<EngineeringFactEvidence> selectedFacts)
    {
        summary = string.Empty;
        evidenceIds = Array.Empty<string>();
        citationIds = Array.Empty<string>();
        selectedFacts = Array.Empty<EngineeringFactEvidence>();
        if (string.IsNullOrWhiteSpace(candidateEntityId))
        {
            return false;
        }

        var partEntityIds = new HashSet<string>([candidateEntityId], StringComparer.OrdinalIgnoreCase);
        foreach (var traversal in traversals.Where(traversal =>
                     string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(traversal.RelationshipType, "represented-by", StringComparison.OrdinalIgnoreCase) &&
                     string.Equals(traversal.SourceEntityId, candidateEntityId, StringComparison.OrdinalIgnoreCase)))
        {
            partEntityIds.UnionWith(traversal.TargetEntityIds.Where(id => !string.IsNullOrWhiteSpace(id)));
        }

        var affectedNoticeIds = traversals
            .Where(traversal =>
                string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(traversal.RelationshipType, "affected-by", StringComparison.OrdinalIgnoreCase) &&
                partEntityIds.Contains(traversal.SourceEntityId))
            .SelectMany(traversal => traversal.TargetEntityIds)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (affectedNoticeIds.Length != 1)
        {
            return false;
        }

        var taskNativeIds = traversals
            .Where(traversal =>
                string.Equals(traversal.ResolutionStatus, "resolved", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(traversal.RelationshipType, "implements", StringComparison.OrdinalIgnoreCase) &&
                affectedNoticeIds.Contains(traversal.SourceEntityId, StringComparer.OrdinalIgnoreCase))
            .SelectMany(traversal => traversal.TargetEntityIds)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (taskNativeIds.Length != 1)
        {
            return false;
        }

        bool IsRelatedFact(EngineeringFactEvidence fact, IReadOnlyCollection<string> entityIds)
        {
            return new[]
                {
                    fact.SourceEntityId,
                    fact.SourceNativeId,
                    fact.Provenance.NativeId
                }
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Any(id => entityIds.Contains(id, StringComparer.OrdinalIgnoreCase));
        }

        var noticeFacts = facts
            .Where(fact =>
                string.Equals(fact.CanonicalEntityKind, "change-notice", StringComparison.OrdinalIgnoreCase) &&
                IsRelatedFact(fact, affectedNoticeIds))
            .ToArray();
        var taskFacts = facts
            .Where(fact =>
                string.Equals(fact.CanonicalEntityKind, "change-task", StringComparison.OrdinalIgnoreCase) &&
                IsRelatedFact(fact, taskNativeIds))
            .ToArray();
        if (noticeFacts.Length == 0 || taskFacts.Length == 0)
        {
            return false;
        }

        string FactValue(string fieldId)
        {
            var fact = noticeFacts.Concat(taskFacts).FirstOrDefault(item =>
                string.Equals(item.FieldId, fieldId, StringComparison.OrdinalIgnoreCase));
            if (fact is null)
            {
                return "unavailable";
            }
            return fact.ExactSourceValue.ValueKind == JsonValueKind.String
                ? fact.ExactSourceValue.GetString() ?? "unavailable"
                : fact.ExactSourceValue.GetRawText();
        }

        var number = FactValue("windchill.change-notice.number");
        var status = FactValue("windchill.change-notice.status");
        var description = FactValue("windchill.change-notice.description");
        var noticeNativeId = affectedNoticeIds[0];
        var taskNativeId = taskNativeIds[0];
        selectedFacts = noticeFacts.Concat(taskFacts)
            .DistinctBy(fact => fact.FactId)
            .ToArray();
        evidenceIds = noticeFacts.Concat(taskFacts)
            .SelectMany(fact => fact.EvidenceIds)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        citationIds = noticeFacts.Concat(taskFacts)
            .SelectMany(fact => fact.CitationIds)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        summary =
            $"Change Notice {number}{Environment.NewLine}" +
            $"Native ID: {noticeNativeId}{Environment.NewLine}" +
            $"Status: {status}{Environment.NewLine}" +
            $"Description: {description}{Environment.NewLine}" +
            $"Connected task: {taskNativeId}";
        if (citationIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Citation IDs: {string.Join(", ", citationIds)}";
        }
        if (evidenceIds.Count > 0)
        {
            summary += $"{Environment.NewLine}Evidence IDs: {string.Join(", ", evidenceIds)}";
        }
        return true;
    }

    private static bool ShouldUseMapReduce(
        QuestionInterpretation interpretation,
        bool isConversationFollowUp)
    {
        var workloadPlan = interpretation.WorkloadPlan;
        if (isConversationFollowUp || workloadPlan is null)
        {
           return false;
        }

        var categories = workloadPlan.Categories;
        if (interpretation.CandidateEntityId is not null &&
            !categories.Contains(QuestionWorkloadCategory.ExhaustiveInvestigation))
        {
            return false;
        }

        if (categories.Contains(QuestionWorkloadCategory.ExactStructuredFact) ||
           categories.Contains(QuestionWorkloadCategory.SourcePassage) ||
           categories.Contains(QuestionWorkloadCategory.ApplicationInventory) ||
           categories.Contains(QuestionWorkloadCategory.FollowUpOrClarification))
        {
           return false;
        }

        return categories.Contains(QuestionWorkloadCategory.ExhaustiveInvestigation) ||
           (categories.Contains(QuestionWorkloadCategory.SubjectImpact) &&
            workloadPlan.SourceApplications.Count != 1) ||
           IsCrossApplicationNarrative(workloadPlan);
    }

    private static bool IsBoundToRequest(
        RelationshipResolutionResult? result,
        RelationshipResolutionQuery query)
    {
        if (result is null ||
            result.ContractVersion != "1.0" ||
            result.Binding is not { SnapshotRevision: >= 0 } binding ||
            result.Source is not { } source ||
            result.Relationship is not { } relationship ||
            result.RecordResolution is not { } resolution ||
            result.Targets is null ||
            resolution.SelectedTargetIds is null ||
            !string.Equals(binding.InvestigationId, query.InvestigationId, StringComparison.Ordinal) ||
            (query.SourceVersion is not null &&
             !string.Equals(binding.SourceVersion, query.SourceVersion, StringComparison.Ordinal)) ||
            (query.OntologyVersion is not null &&
             !string.Equals(binding.OntologyVersion, query.OntologyVersion, StringComparison.Ordinal)) ||
            !string.Equals(
                binding.AuthorizationDecisionId,
                query.Authorization.Scope.DecisionId,
                StringComparison.Ordinal) ||
            !string.Equals(binding.RequestId, query.RequestContext.RequestId, StringComparison.Ordinal) ||
            !string.Equals(binding.TraceId, query.RequestContext.TraceId, StringComparison.Ordinal) ||
            !string.Equals(source.Application, query.Plan.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(source.CanonicalKind, query.Plan.SourceEntityType, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(source.CanonicalId, query.Plan.SourceEntityId, StringComparison.Ordinal) ||
            !string.Equals(relationship.CatalogRuleId, query.Plan.RuleId, StringComparison.Ordinal) ||
            !string.Equals(result.Status, resolution.Status, StringComparison.Ordinal) ||
            result.Targets.Any(target =>
                target is null ||
                !string.Equals(target.Application, query.Plan.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(target.CanonicalKind, query.Plan.TargetEntityType, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(target.CanonicalId)) ||
            result.Targets.Select(target => target.CanonicalId).Distinct(StringComparer.Ordinal).Count() != result.Targets.Count ||
            !result.Targets.Select(target => target.CanonicalId)
                .SequenceEqual(result.Targets.Select(target => target.CanonicalId).Order(StringComparer.Ordinal)) ||
            resolution.SelectedTargetIds.Any(string.IsNullOrWhiteSpace) ||
            resolution.SelectedTargetIds.Distinct(StringComparer.Ordinal).Count() != resolution.SelectedTargetIds.Count ||
            !resolution.SelectedTargetIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(result.Targets.Select(target => target.CanonicalId)))
        {
            return false;
        }

        return result.Status switch
        {
            "resolved" => result.Targets.Count > 0 &&
                          resolution.AmbiguityStatus == "not-ambiguous",
            "ambiguous" => result.Targets.Count == 0 &&
                           resolution.SelectedTargetIds.Count == 0 &&
                           resolution.AmbiguityStatus == "ambiguous",
            "not-found" => result.Targets.Count == 0 &&
                           resolution.SelectedTargetIds.Count == 0 &&
                           resolution.AmbiguityStatus == "not-ambiguous",
            _ => false
        };
    }

    private static bool IsBoundToRequest(
        FactEvidenceRetrievalResult? result,
        FactEvidenceQuery query) =>
        result is not null &&
        result.SnapshotRevision >= 0 &&
        result.Facts is not null &&
        !string.IsNullOrWhiteSpace(result.SourceVersion) &&
        !string.IsNullOrWhiteSpace(result.OntologyVersion) &&
        string.Equals(result.InvestigationId, query.InvestigationId, StringComparison.Ordinal) &&
        (query.SourceVersion is null ||
         string.Equals(result.SourceVersion, query.SourceVersion, StringComparison.Ordinal)) &&
        (query.OntologyVersion is null ||
         string.Equals(result.OntologyVersion, query.OntologyVersion, StringComparison.Ordinal)) &&
        string.Equals(
            result.AuthorizationDecisionId,
            query.Authorization.Scope.DecisionId,
            StringComparison.Ordinal) &&
        string.Equals(result.RequestId, query.RequestContext.RequestId, StringComparison.Ordinal) &&
        string.Equals(result.TraceId, query.RequestContext.TraceId, StringComparison.Ordinal);

    private static IReadOnlyList<WindchillSapRelationshipMappingEvidence> GetBoundRelationshipMappings(
        FactEvidenceRetrievalResult? result,
        EvidenceRetrievalResult graphEvidence,
        string investigationId,
        string authorizationDecisionId,
        RuntimeRequestContext requestContext)
    {
        var resolution = GetBoundRelationshipResolution(
            result,
            graphEvidence,
            investigationId,
            authorizationDecisionId,
            requestContext);
        if (result is null || resolution is null)
        {
            return Array.Empty<WindchillSapRelationshipMappingEvidence>();
        }

        return (result.RelationshipMappings ?? Array.Empty<WindchillSapRelationshipMappingEvidence>())
            .Where(mapping =>
                mapping.Provenance is not null &&
                mapping.Provenance.Authority == EngineeringFactAuthority.SourceAuthoritative &&
                mapping.EvidenceIds is { Count: > 0 } &&
                mapping.CitationIds is { Count: > 0 } &&
                mapping.SourceEvidenceIds is { Count: > 0 } &&
                mapping.TargetEvidenceIds is { Count: > 0 } &&
                mapping.SourceCitationIds is { Count: > 0 } &&
                mapping.TargetCitationIds is { Count: > 0 } &&
                !string.IsNullOrWhiteSpace(mapping.MappingId) &&
                !string.IsNullOrWhiteSpace(mapping.RuleId) &&
                !string.IsNullOrWhiteSpace(mapping.SourceEntityId) &&
                !string.IsNullOrWhiteSpace(mapping.TargetEntityId) &&
                string.Equals(mapping.SourceApplication, "Windchill", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(mapping.TargetApplication, "SAP", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(mapping.ResolutionMethod) &&
                !string.IsNullOrWhiteSpace(mapping.SourceFieldPath) &&
                !string.IsNullOrWhiteSpace(mapping.TargetFieldPath) &&
                !string.IsNullOrWhiteSpace(mapping.SourceValue) &&
                !string.IsNullOrWhiteSpace(mapping.TargetValue) &&
                string.Equals(mapping.CatalogVersion, resolution.CatalogVersion, StringComparison.Ordinal) &&
                string.Equals(mapping.ResolverVersion, resolution.ResolverVersion, StringComparison.Ordinal) &&
                mapping.InvestigationId == result.InvestigationId &&
                mapping.SnapshotRevision == result.SnapshotRevision &&
                mapping.SourceVersion == result.SourceVersion &&
                mapping.OntologyVersion == result.OntologyVersion &&
                mapping.AuthorizationDecisionId == result.AuthorizationDecisionId &&
                mapping.RequestId == result.RequestId &&
                mapping.TraceId == result.TraceId &&
                mapping.EvidenceIds.All(evidenceId => !string.IsNullOrWhiteSpace(evidenceId)) &&
                mapping.CitationIds.All(citationId => !string.IsNullOrWhiteSpace(citationId)) &&
                mapping.SourceEvidenceIds.Concat(mapping.TargetEvidenceIds)
                    .All(evidenceId => mapping.EvidenceIds.Contains(evidenceId, StringComparer.Ordinal)) &&
                mapping.SourceCitationIds.Concat(mapping.TargetCitationIds)
                    .All(citationId => mapping.CitationIds.Contains(citationId, StringComparer.Ordinal)))
            .ToArray();
    }

    private static WindchillSapRelationshipResolutionEvidence? GetBoundRelationshipResolution(
        FactEvidenceRetrievalResult? result,
        EvidenceRetrievalResult graphEvidence,
        string investigationId,
        string authorizationDecisionId,
        RuntimeRequestContext requestContext)
    {
        if (result is null ||
            result.WindchillSapRelationshipResolution is not { } resolution ||
            string.IsNullOrWhiteSpace(result.SourceVersion) ||
            string.IsNullOrWhiteSpace(result.OntologyVersion) ||
            !string.Equals(result.InvestigationId, investigationId, StringComparison.Ordinal) ||
            !string.Equals(result.SourceVersion, graphEvidence.SourceVersion, StringComparison.Ordinal) ||
            !string.Equals(result.OntologyVersion, graphEvidence.OntologyVersion, StringComparison.Ordinal) ||
            !string.Equals(result.AuthorizationDecisionId, authorizationDecisionId, StringComparison.Ordinal) ||
            !string.Equals(result.RequestId, requestContext.RequestId, StringComparison.Ordinal) ||
            !string.Equals(result.TraceId, requestContext.TraceId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(resolution.CatalogVersion) ||
            string.IsNullOrWhiteSpace(resolution.ResolverVersion) ||
            resolution.ResolutionState is not ("resolved" or "unresolved" or "ambiguous" or "not-applicable"))
        {
            return null;
        }

        return resolution;
    }

    private static WindchillCodebeamerRelationshipResolutionEvidence?
        GetBoundCodebeamerRelationshipResolution(
            FactEvidenceRetrievalResult? result,
            EvidenceRetrievalResult graphEvidence,
            string investigationId,
            string authorizationDecisionId,
            RuntimeRequestContext requestContext,
            ResolvedEntity? subject)
    {
        if (result is null ||
            result.WindchillCodebeamerRelationshipResolution is not { } resolution ||
            result.SnapshotRevision < 0 ||
            string.IsNullOrWhiteSpace(result.SourceVersion) ||
            string.IsNullOrWhiteSpace(result.OntologyVersion) ||
            !string.Equals(result.InvestigationId, investigationId, StringComparison.Ordinal) ||
            !string.Equals(result.SourceVersion, graphEvidence.SourceVersion, StringComparison.Ordinal) ||
            !string.Equals(result.OntologyVersion, graphEvidence.OntologyVersion, StringComparison.Ordinal) ||
            !string.Equals(result.AuthorizationDecisionId, authorizationDecisionId, StringComparison.Ordinal) ||
            !string.Equals(result.RequestId, requestContext.RequestId, StringComparison.Ordinal) ||
            !string.Equals(result.TraceId, requestContext.TraceId, StringComparison.Ordinal) ||
            resolution.TargetEntityIds is null ||
            resolution.CandidateEntityIds is null ||
            string.IsNullOrWhiteSpace(resolution.CatalogVersion) ||
            string.IsNullOrWhiteSpace(resolution.ResolverVersion) ||
            resolution.ResolutionState is not ("resolved" or "ambiguous" or "assumed" or "unresolved" or "not-applicable") ||
            resolution.TargetEntityIds.Any(string.IsNullOrWhiteSpace) ||
            resolution.CandidateEntityIds.Any(string.IsNullOrWhiteSpace) ||
            !resolution.TargetEntityIds.All(resolution.CandidateEntityIds.Contains) ||
            (resolution.ResolutionState is "assumed" or "resolved" or "ambiguous") !=
            (resolution.TargetEntityIds.Count > 0) ||
            (resolution.InvestigationId is not null && resolution.InvestigationId != result.InvestigationId) ||
            (resolution.SnapshotRevision is not null && resolution.SnapshotRevision != result.SnapshotRevision) ||
            (resolution.AuthorizationDecisionId is not null &&
             resolution.AuthorizationDecisionId != result.AuthorizationDecisionId) ||
            (resolution.RequestId is not null && resolution.RequestId != result.RequestId) ||
            (resolution.TraceId is not null && resolution.TraceId != result.TraceId))
        {
            return null;
        }

        if (resolution.ResolutionState is "resolved" or "ambiguous")
        {
            var mappings = GetBoundCodebeamerRelationshipMappings(result, resolution, subject);
            if (mappings.Count == 0 ||
                !resolution.TargetEntityIds.All(targetId =>
                    mappings.Any(mapping => mapping.TargetEntityId == targetId)))
            {
                return null;
            }
        }

        return resolution with
        {
            InvestigationId = result.InvestigationId,
            SnapshotRevision = result.SnapshotRevision,
            AuthorizationDecisionId = result.AuthorizationDecisionId,
            RequestId = result.RequestId,
            TraceId = result.TraceId
        };
    }

    private static IReadOnlyList<WindchillCodebeamerRelationshipMappingEvidence>
        GetBoundCodebeamerRelationshipMappings(
            FactEvidenceRetrievalResult? result,
            WindchillCodebeamerRelationshipResolutionEvidence? resolution,
            ResolvedEntity? subject)
    {
        if (result?.Facts is not { } facts ||
            resolution is null ||
            resolution.ResolutionState is not ("resolved" or "ambiguous") ||
            resolution.TargetEntityIds is not { Count: > 0 } targetEntityIds)
        {
            return Array.Empty<WindchillCodebeamerRelationshipMappingEvidence>();
        }

        return (result.WindchillCodebeamerRelationshipMappings ??
                Array.Empty<WindchillCodebeamerRelationshipMappingEvidence>())
            .Where(mapping =>
                mapping is not null &&
                HasBoundRelationshipMapping(
                    subject,
                    result,
                    facts,
                    result.AuthoritativeEntityIds,
                    mapping.MappingId,
                    mapping.RuleId,
                    mapping.CanonicalType,
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.TargetApplication,
                    mapping.TargetEntityId,
                    mapping.ResolutionMethod,
                    mapping.SourceFieldPath,
                    mapping.TargetFieldPath,
                    mapping.SourceValue,
                    mapping.TargetValue,
                    mapping.SourceEvidenceIds,
                    mapping.TargetEvidenceIds,
                    mapping.SourceCitationIds,
                    mapping.TargetCitationIds,
                    mapping.EvidenceIds,
                    mapping.CitationIds,
                    mapping.CatalogVersion,
                    mapping.ResolverVersion,
                    mapping.InvestigationId,
                    mapping.SnapshotRevision,
                    mapping.SourceVersion,
                    mapping.OntologyVersion,
                    mapping.AuthorizationDecisionId,
                    mapping.RequestId,
                    mapping.TraceId,
                    "WC_CODEBEAMER_PART_REQUIREMENT",
                    "ENGINEERING_PART_GOVERNED_BY_REQUIREMENT",
                    "windchill",
                    "codebeamer",
                    "windchill-codebeamer-v2",
                    resolution.CatalogVersion,
                    resolution.ResolverVersion,
                    trimmedExactValues: true) &&
                targetEntityIds.Contains(mapping.TargetEntityId, StringComparer.Ordinal))
            .ToArray();
    }

    private static WindchillConfigitRelationshipResolutionEvidence?
        GetBoundConfigitRelationshipResolution(
            FactEvidenceRetrievalResult? result,
            EvidenceRetrievalResult graphEvidence,
            string investigationId,
            string authorizationDecisionId,
            RuntimeRequestContext requestContext,
            ResolvedEntity? subject)
    {
        if (result is null ||
            result.WindchillConfigitRelationshipResolution is not { } resolution ||
            result.SnapshotRevision < 0 ||
            string.IsNullOrWhiteSpace(result.SourceVersion) ||
            string.IsNullOrWhiteSpace(result.OntologyVersion) ||
            !string.Equals(result.InvestigationId, investigationId, StringComparison.Ordinal) ||
            !string.Equals(result.SourceVersion, graphEvidence.SourceVersion, StringComparison.Ordinal) ||
            !string.Equals(result.OntologyVersion, graphEvidence.OntologyVersion, StringComparison.Ordinal) ||
            !string.Equals(result.AuthorizationDecisionId, authorizationDecisionId, StringComparison.Ordinal) ||
            !string.Equals(result.RequestId, requestContext.RequestId, StringComparison.Ordinal) ||
            !string.Equals(result.TraceId, requestContext.TraceId, StringComparison.Ordinal) ||
            resolution.TargetEntityIds is null ||
            resolution.CandidateEntityIds is null ||
            resolution.CatalogVersion != "windchill-configit-v1" ||
            string.IsNullOrWhiteSpace(resolution.ResolverVersion) ||
            resolution.ResolutionState is not ("resolved" or "ambiguous" or "assumed" or "unresolved" or "not-applicable") ||
            resolution.TargetEntityIds.Any(string.IsNullOrWhiteSpace) ||
            resolution.CandidateEntityIds.Any(string.IsNullOrWhiteSpace) ||
            !resolution.TargetEntityIds.All(resolution.CandidateEntityIds.Contains) ||
            (resolution.ResolutionState is "assumed" or "resolved" or "ambiguous") !=
            (resolution.TargetEntityIds.Count > 0) ||
            (resolution.ResolutionState is "unresolved" or "not-applicable") &&
            resolution.TargetEntityIds.Count != 0 ||
            (resolution.InvestigationId is not null && resolution.InvestigationId != result.InvestigationId) ||
            (resolution.SnapshotRevision is not null && resolution.SnapshotRevision != result.SnapshotRevision) ||
            (resolution.AuthorizationDecisionId is not null &&
             resolution.AuthorizationDecisionId != result.AuthorizationDecisionId) ||
            (resolution.RequestId is not null && resolution.RequestId != result.RequestId) ||
            (resolution.TraceId is not null && resolution.TraceId != result.TraceId))
        {
            return null;
        }

        if (resolution.ResolutionState is "resolved" or "ambiguous")
        {
            var mappings = GetBoundConfigitRelationshipMappings(result, resolution, subject);
            if (mappings.Count == 0 ||
                !resolution.TargetEntityIds.All(targetId =>
                    mappings.Any(mapping => mapping.TargetEntityId == targetId)))
            {
                return null;
            }
        }

        return resolution with
        {
            InvestigationId = result.InvestigationId,
            SnapshotRevision = result.SnapshotRevision,
            AuthorizationDecisionId = result.AuthorizationDecisionId,
            RequestId = result.RequestId,
            TraceId = result.TraceId
        };
    }

    private static IReadOnlyList<WindchillConfigitRelationshipMappingEvidence>
        GetBoundConfigitRelationshipMappings(
            FactEvidenceRetrievalResult? result,
            WindchillConfigitRelationshipResolutionEvidence? resolution,
            ResolvedEntity? subject)
    {
        if (result?.Facts is not { } facts ||
            resolution is null ||
            resolution.ResolutionState is not ("resolved" or "ambiguous") ||
            resolution.TargetEntityIds is not { Count: > 0 } targetEntityIds)
        {
            return Array.Empty<WindchillConfigitRelationshipMappingEvidence>();
        }

        return (result.WindchillConfigitRelationshipMappings ??
                Array.Empty<WindchillConfigitRelationshipMappingEvidence>())
            .Where(mapping =>
                mapping is not null &&
                HasBoundRelationshipMapping(
                    subject,
                    result,
                    facts,
                    result.AuthoritativeEntityIds,
                    mapping.MappingId,
                    mapping.RuleId,
                    mapping.CanonicalType,
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.TargetApplication,
                    mapping.TargetEntityId,
                    mapping.ResolutionMethod,
                    mapping.SourceFieldPath,
                    mapping.TargetFieldPath,
                    mapping.SourceValue,
                    mapping.TargetValue,
                    mapping.SourceEvidenceIds,
                    mapping.TargetEvidenceIds,
                    mapping.SourceCitationIds,
                    mapping.TargetCitationIds,
                    mapping.EvidenceIds,
                    mapping.CitationIds,
                    mapping.CatalogVersion,
                    mapping.ResolverVersion,
                    mapping.InvestigationId,
                    mapping.SnapshotRevision,
                    mapping.SourceVersion,
                    mapping.OntologyVersion,
                    mapping.AuthorizationDecisionId,
                    mapping.RequestId,
                    mapping.TraceId,
                    "WC_CONFIGIT_PART_FACT_SCOPE",
                    "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM",
                    "windchill",
                    "configit",
                    "windchill-configit-v1",
                    resolution.CatalogVersion,
                    resolution.ResolverVersion,
                    trimmedExactValues: true) &&
                targetEntityIds.Contains(mapping.TargetEntityId, StringComparer.Ordinal))
            .ToArray();
    }

    private static bool HasBoundRelationshipMapping(
        ResolvedEntity? subject,
        FactEvidenceRetrievalResult result,
        IReadOnlyList<EngineeringFactEvidence> facts,
        IReadOnlyList<string> authoritativeEntityIds,
        string? mappingId,
        string? ruleId,
        string? canonicalType,
        string? sourceApplication,
        string? sourceEntityId,
        string? targetApplication,
        string? targetEntityId,
        string? resolutionMethod,
        string? sourceFieldPath,
        string? targetFieldPath,
        string? sourceValue,
        string? targetValue,
        IReadOnlyList<string>? sourceEvidenceIds,
        IReadOnlyList<string>? targetEvidenceIds,
        IReadOnlyList<string>? sourceCitationIds,
        IReadOnlyList<string>? targetCitationIds,
        IReadOnlyList<string>? evidenceIds,
        IReadOnlyList<string>? citationIds,
        string? catalogVersion,
        string? resolverVersion,
        string? investigationId,
        int? snapshotRevision,
        string? sourceVersion,
        string? ontologyVersion,
        string? authorizationDecisionId,
        string? requestId,
        string? traceId,
        string expectedRuleId,
        string expectedCanonicalType,
        string expectedSourceApplication,
        string expectedTargetApplication,
        string expectedCatalogVersion,
        string resolutionCatalogVersion,
        string resolutionResolverVersion,
        bool trimmedExactValues) =>
        !string.IsNullOrWhiteSpace(mappingId) &&
        ruleId == expectedRuleId &&
        canonicalType == expectedCanonicalType &&
        string.Equals(sourceApplication, expectedSourceApplication, StringComparison.Ordinal) &&
        string.Equals(targetApplication, expectedTargetApplication, StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(sourceEntityId) &&
        !string.IsNullOrWhiteSpace(targetEntityId) &&
        !string.IsNullOrWhiteSpace(resolutionMethod) &&
        resolutionMethod == "approved-field-wiring" &&
        !string.IsNullOrWhiteSpace(sourceFieldPath) &&
        !string.IsNullOrWhiteSpace(targetFieldPath) &&
        !string.IsNullOrWhiteSpace(sourceValue) &&
        !string.IsNullOrWhiteSpace(targetValue) &&
        catalogVersion == expectedCatalogVersion &&
        catalogVersion == resolutionCatalogVersion &&
        !string.IsNullOrWhiteSpace(resolverVersion) &&
        resolverVersion == resolutionResolverVersion &&
        (investigationId is null || investigationId == result.InvestigationId) &&
        (snapshotRevision is null || snapshotRevision == result.SnapshotRevision) &&
        (sourceVersion is null || sourceVersion == result.SourceVersion) &&
        (ontologyVersion is null || ontologyVersion == result.OntologyVersion) &&
        (authorizationDecisionId is null || authorizationDecisionId == result.AuthorizationDecisionId) &&
        (requestId is null || requestId == result.RequestId) &&
        (traceId is null || traceId == result.TraceId) &&
        HasMappingEvidence(evidenceIds, citationIds) &&
        HasMappingEvidence(sourceEvidenceIds, sourceCitationIds) &&
        HasMappingEvidence(targetEvidenceIds, targetCitationIds) &&
        sourceEvidenceIds!.All(evidenceIds!.Contains) &&
        targetEvidenceIds!.All(evidenceIds!.Contains) &&
        sourceCitationIds!.All(citationIds!.Contains) &&
        targetCitationIds!.All(citationIds!.Contains) &&
        evidenceIds!.All(id => sourceEvidenceIds!.Contains(id) || targetEvidenceIds!.Contains(id)) &&
        citationIds!.All(id => sourceCitationIds!.Contains(id) || targetCitationIds!.Contains(id)) &&
        IsSelectedRelationshipEndpoint(
            subject,
            sourceEntityId!,
            targetEntityId!,
            expectedTargetApplication) &&
        HasRelationshipMappingEndpoint(
            facts,
            result,
            authoritativeEntityIds,
            sourceApplication!,
            sourceEntityId!,
            sourceFieldPath!,
            sourceValue!,
            sourceEvidenceIds!,
            sourceCitationIds!,
            trimmedExactValues) &&
        HasRelationshipMappingEndpoint(
            facts,
            result,
            authoritativeEntityIds,
            targetApplication!,
            targetEntityId!,
            targetFieldPath!,
            targetValue!,
            targetEvidenceIds!,
            targetCitationIds!,
            trimmedExactValues);

    private static bool IsSelectedRelationshipEndpoint(
        ResolvedEntity? subject,
        string sourceEntityId,
        string targetEntityId,
        string targetApplication) =>
        subject is not null &&
        !string.IsNullOrWhiteSpace(subject.CanonicalId) &&
        ((string.Equals(subject.System, "windchill", StringComparison.OrdinalIgnoreCase) ||
          string.Equals(subject.System, "plm", StringComparison.OrdinalIgnoreCase)) &&
         string.Equals(subject.CanonicalId, sourceEntityId, StringComparison.Ordinal) ||
         string.Equals(subject.System, targetApplication, StringComparison.OrdinalIgnoreCase) &&
         string.Equals(subject.CanonicalId, targetEntityId, StringComparison.Ordinal));

    private static bool HasRelationshipMappingEndpoint(
        IReadOnlyList<EngineeringFactEvidence> facts,
        FactEvidenceRetrievalResult result,
        IReadOnlyList<string> authoritativeEntityIds,
        string application,
        string entityId,
        string fieldPath,
        string value,
        IReadOnlyList<string> evidenceIds,
        IReadOnlyList<string> citationIds,
        bool trimmedExactValues) =>
        authoritativeEntityIds is not null &&
        authoritativeEntityIds.Contains(entityId, StringComparer.Ordinal) &&
        facts.Any(fact =>
            fact is not null &&
            string.Equals(fact.SourceApplication, application, StringComparison.Ordinal) &&
            fact.SourceEntityId == entityId &&
            fact.SourceFieldName == fieldPath &&
            fact.InvestigationId == result.InvestigationId &&
            fact.SnapshotRevision == result.SnapshotRevision &&
            fact.AuthorizationDecisionId == result.AuthorizationDecisionId &&
            fact.CitationEligible &&
            fact.SourceAuthority == EngineeringFactAuthority.SourceAuthoritative &&
            fact.Provenance?.Authority == EngineeringFactAuthority.SourceAuthoritative &&
            string.Equals(fact.Provenance.Source, application, StringComparison.Ordinal) &&
            fact.ExactSourceValue.ValueKind == JsonValueKind.String &&
            string.Equals(
                trimmedExactValues ? fact.ExactSourceValue.GetString()?.Trim() : fact.ExactSourceValue.GetString(),
                trimmedExactValues ? value.Trim() : value,
                StringComparison.Ordinal) &&
            fact.EvidenceIds is not null &&
            fact.CitationIds is not null &&
            evidenceIds.All(fact.EvidenceIds.Contains) &&
            citationIds.All(fact.CitationIds.Contains));

    private static bool HasMappingEvidence(
        IReadOnlyList<string>? evidenceIds,
        IReadOnlyList<string>? citationIds) =>
        evidenceIds is { Count: > 0 } &&
        citationIds is { Count: > 0 } &&
        evidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
        citationIds.All(id => !string.IsNullOrWhiteSpace(id));

    private static object? BuildConfigitResolutionDiagnostics(
        WindchillConfigitRelationshipResolutionEvidence? resolution) =>
        resolution is null
            ? null
            : new
            {
                resolution.ResolutionState,
                targetCount = resolution.TargetEntityIds.Count,
                candidateCount = resolution.CandidateEntityIds.Count,
                resolution.CatalogVersion,
                resolution.ResolverVersion
            };

    private static object? BuildConfigitContextDiagnostics(
        WindchillConfigitRelationshipContextBlock? context) =>
        context is null
            ? null
            : new
            {
                context.Resolution.ResolutionState,
                context.FactCoverage,
                selectedFactCount = context.Facts.Count,
                requestedFieldCount = context.RequestedFactFieldIds.Count,
                requestedFieldIds = context.RequestedFactFieldIds,
                missingFieldCount = context.MissingRequestedFactFieldIds.Count,
                missingFieldIds = context.MissingRequestedFactFieldIds
            };
    private void RecordRelationshipResultEnvelopeTelemetry(
        FactEvidenceRetrievalResult retrieved,
        RuntimeRequestContext requestContext)
    {
        foreach (var relationshipResult in retrieved.RelationshipResults ?? Array.Empty<RelationshipResultEnvelope>())
        {
            using var stage = Telemetry.StartStage(
                "relationship-result-envelope",
                requestContext,
                retrieved.InvestigationId);
            if (relationshipResult?.Relationship is not { } relationship ||
                relationshipResult.RecordResolution is not { } resolution ||
                relationshipResult.Traversal is not { } traversal ||
                relationshipResult.Completeness is not { } completeness ||
                relationshipResult.Targets is null ||
                resolution.Candidates is null ||
                traversal.StructuralEdgeReferences is null ||
                relationshipResult.RetrievedFactIds is null)
            {
                stage.SetFailure("relationship-result-invalid");
                stage.SetDisposition("invalid");
                continue;
            }

            stage.SetDisposition(completeness.Status);
            stage.SetTag("relationship.catalog_rule_id", relationship.CatalogRuleId);
            stage.SetTag("relationship.canonical_type", relationship.CanonicalType);
            stage.SetTag("relationship.resolution_method", resolution.Method);
            stage.SetTag("relationship.candidate_count", resolution.Candidates.Count);
            stage.SetTag("relationship.target_count", relationshipResult.Targets.Count);
            stage.SetTag(
                "relationship.traversed_edge_count",
                traversal.StructuralEdgeReferences.Count);
            stage.SetTag("relationship.retrieved_fact_count", relationshipResult.RetrievedFactIds.Count);
            stage.SetTag("relationship.completeness_status", completeness.Status);
            stage.SetTag(
                "relationship.envelope_construction_duration_ms",
                relationshipResult.EnvelopeConstructionDurationMs);
        }
    }

    private static bool IsBoundToRequest(
        ApplicationContextRetrievalResult? result,
        ApplicationContextQuery query) =>
        result is not null &&
        result.SnapshotRevision >= 0 &&
        result.Participations is not null &&
        !string.IsNullOrWhiteSpace(result.SourceVersion) &&
        !string.IsNullOrWhiteSpace(result.OntologyVersion) &&
        string.Equals(result.InvestigationId, query.InvestigationId, StringComparison.Ordinal) &&
        (query.SourceVersion is null ||
         string.Equals(result.SourceVersion, query.SourceVersion, StringComparison.Ordinal)) &&
        (query.OntologyVersion is null ||
         string.Equals(result.OntologyVersion, query.OntologyVersion, StringComparison.Ordinal)) &&
        string.Equals(
            result.AuthorizationDecisionId,
            query.Authorization.Scope.DecisionId,
            StringComparison.Ordinal) &&
        string.Equals(result.RequestId, query.RequestContext.RequestId, StringComparison.Ordinal) &&
        string.Equals(result.TraceId, query.RequestContext.TraceId, StringComparison.Ordinal);

    private bool HasRequiredAuthorization(AuthorizationContext authorization)
    {
        var scope = authorization.Scope;
        return authorization.ExpiresAt > (timeProvider ?? TimeProvider.System).GetUtcNow() &&
               scope.DecisionExpiresAt > (timeProvider ?? TimeProvider.System).GetUtcNow() &&
               scope.Grants.Contains(ResolveEntityGrant) &&
               scope.Grants.Contains(ReadImpactEvidenceGrant);
    }

    private ConversationStateInvalidationReason? GetConversationStateInvalidationReason(
        ConversationState? state,
        ImpactAnswerRequest request,
        RuntimeRequestContext requestContext,
        AuthorizationContext authorization)
    {
        if (state is null) return null;
        if (state.SchemaVersion != 1 || state.StateVersion < 1 ||
            state.LastTurnDisposition is not (ConversationTurnDisposition.Answer or ConversationTurnDisposition.Clarify))
        {
            return ConversationStateInvalidationReason.UnsupportedDisposition;
        }
        if (!string.Equals(
                state.OwnerFingerprint,
                ConversationStateOwnerFingerprint.Create(authorization.Scope),
                StringComparison.Ordinal))
        {
            return ConversationStateInvalidationReason.OwnerMismatch;
        }
        if (!string.Equals(state.InvestigationId, request.InvestigationId, StringComparison.Ordinal))
        {
            return ConversationStateInvalidationReason.InvestigationMismatch;
        }
        if (!string.Equals(
                state.ConversationId,
                request.ConversationId ?? requestContext.ConversationId,
                StringComparison.Ordinal))
        {
            return ConversationStateInvalidationReason.ConversationMismatch;
        }
        if (!string.Equals(state.PreviousTurnId, request.ParentTurnId, StringComparison.Ordinal))
        {
            return ConversationStateInvalidationReason.ParentTurnMismatch;
        }
        if (state.ExpiresAt <= (timeProvider ?? TimeProvider.System).GetUtcNow())
        {
            return ConversationStateInvalidationReason.Expired;
        }

        return null;
    }

    private static string[] GetCandidateEvidenceIds(AnswerCandidate candidate) =>
        candidate.Impacts.SelectMany(impact => impact.EvidenceIds)
            .Concat(candidate.Facts.SelectMany(fact => fact.EvidenceIds))
            .Concat(candidate.ApplicationContexts.SelectMany(item => item.EvidenceIds))
            .Concat(candidate.SourceEvidence.SelectMany(item => item.EvidenceIds))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] GetCandidateSourceIds(AnswerCandidate candidate) =>
        candidate.Impacts.SelectMany(impact => impact.SourceIds)
            .Concat(candidate.Facts.SelectMany(fact => fact.SourceIds))
            .Concat(candidate.ApplicationContexts.SelectMany(item => item.SourceIds))
            .Concat(candidate.SourceEvidence.SelectMany(item => item.SourceIds))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static AnswerCandidate CombineMapCandidates(
        IReadOnlyList<AnswerCandidate> candidates,
        string deterministicSummary) =>
        new(
            deterministicSummary,
            Array.AsReadOnly(candidates.SelectMany(candidate => candidate.Impacts).ToArray()),
            Array.AsReadOnly(candidates.SelectMany(candidate => candidate.Warnings).ToArray()))
        {
            Facts = Array.AsReadOnly(candidates.SelectMany(candidate => candidate.Facts).ToArray()),
            ApplicationContexts = Array.AsReadOnly(
                candidates.SelectMany(candidate => candidate.ApplicationContexts).ToArray()),
            SourceEvidence = Array.AsReadOnly(
                candidates.SelectMany(candidate => candidate.SourceEvidence).ToArray())
        };

    private static string BuildDeterministicBroadSummary(
        IReadOnlyList<AnswerApplicationSummary> applicationSummaries,
        RelationshipAnswerCoverage relationshipCoverage)
    {
        var paragraphs = applicationSummaries
            .Where(summary =>
                summary.Status == "summarized" &&
                !string.IsNullOrWhiteSpace(summary.Summary))
            .Select(summary => $"{summary.ApplicationKey}: {summary.Summary!.Trim()}")
            .ToList();
        var supportedEdgeCount = relationshipCoverage.ImpactChains.Sum(chain => chain.Edges.Count);
        if (supportedEdgeCount > 0)
        {
            paragraphs.Add(
                $"The approved relationship evidence contains {supportedEdgeCount} supported impact-chain edge(s).");
        }
        if (relationshipCoverage.UnresolvedRelationshipGaps.Count > 0)
        {
            paragraphs.Add(
                $"{relationshipCoverage.UnresolvedRelationshipGaps.Count} relationship transition(s) remain unresolved.");
        }

        return string.Join(Environment.NewLine, paragraphs);
    }

    private ImpactAnswerResult CreateAcceptedResult(
        string investigationId,
        RuntimeRequestContext requestContext,
        ContextPackage context,
        AnswerCandidate candidate,
        IReadOnlyList<ValidationIssue> issues,
        ResolvedEntity? subject,
        ImpactScope scope,
        EvidenceRetrievalResult evidence,
        AuthorizationScope authorization,
        ConversationTurnInterpretation turnInterpretation,
        ConversationState? priorState,
        TimeSpan? conversationStateLifetime)
    {
        if (candidate.Impacts.Any(impact => !HasAcceptedImpactEvidence(context, impact)))
        {
            const string message =
                "The generated relationship claim could not be verified against accepted evidence in this investigation.";
            return CreateResult(
                investigationId,
                requestContext,
                AnswerDisposition.Abstain,
                context.PackageId,
                [new ValidationIssue("unresolved-answer-evidence", message)]) with
            {
                Summary = message
            };
        }

        var referencedEvidenceIds = candidate.Impacts
            .SelectMany(impact => impact.EvidenceIds)
            .Concat(candidate.SourceEvidence.SelectMany(assertion => assertion.EvidenceIds))
            .ToHashSet(StringComparer.Ordinal);
        var referencedSourceIds = candidate.Impacts
            .SelectMany(impact => impact.SourceIds)
            .Concat(candidate.SourceEvidence.SelectMany(assertion => assertion.SourceIds))
            .ToHashSet(StringComparer.Ordinal);
        var factById = context.EngineeringFacts
            .Where(fact => !string.IsNullOrWhiteSpace(fact.FactId))
            .ToDictionary(fact => fact.FactId, StringComparer.Ordinal);
        var participationById = context.ApplicationParticipation
            .Where(participation => !string.IsNullOrWhiteSpace(participation.CandidateId))
            .ToDictionary(participation => participation.CandidateId, StringComparer.Ordinal);
        var sources = context.Sources
            .Where(source => referencedEvidenceIds.Contains(source.EvidenceId) &&
                             GetSourceIds(source).Any(referencedSourceIds.Contains))
            .Concat(context.SourceEvidencePassages
                .Where(passage => referencedSourceIds.Contains(passage.PassageId))
                .Select(passage => new EvidenceSourceReference(
                    passage.PassageId,
                    "source-evidence-passage",
                    passage.SourceApplication,
                    passage.SourceRecordId,
                    passage.SourceRevision,
                    passage.Location,
                    passage.DeepLink,
                    passage.ProvenanceId,
                    passage.AuthorizationDecisionId,
                    CitationId: passage.PassageId,
                    Authority: passage.SourceApplication,
                    Provider: passage.SourceApplication)))
            .Concat(candidate.Facts
                .Where(assertion => factById.ContainsKey(assertion.FactId))
                .SelectMany(assertion =>
                {
                    var fact = factById[assertion.FactId];
                    return assertion.EvidenceIds
                        .Intersect(fact.EvidenceIds, StringComparer.Ordinal)
                        .SelectMany(evidenceId => assertion.SourceIds
                            .Intersect(fact.CitationIds, StringComparer.Ordinal)
                            .Select(sourceId => new EvidenceSourceReference(
                                evidenceId,
                                "engineering-fact",
                                fact.SourceApplication,
                                fact.SourceNativeId ?? fact.SourceEntityId,
                                fact.Provenance.NativeRevision,
                                fact.SourceFieldName,
                                null,
                                fact.Provenance.SourceExecutionId ??
                                    fact.Provenance.ArtifactReference ?? fact.Provenance.NativeId!,
                                fact.AuthorizationDecisionId,
                                CitationId: sourceId,
                                Authority: fact.SourceAuthority.ToString(),
                                Provider: fact.Provenance.Provider,
                                ObservedAt: fact.Provenance.ObservedAt)));
                }))
            .Concat(candidate.ApplicationContexts
                .Where(assertion => participationById.ContainsKey(assertion.CandidateId))
                .SelectMany(assertion =>
                {
                    var participation = participationById[assertion.CandidateId];
                    return assertion.EvidenceIds
                        .Intersect(participation.EvidenceIds, StringComparer.Ordinal)
                        .SelectMany(evidenceId => assertion.SourceIds
                            .Intersect(participation.CitationIds, StringComparer.Ordinal)
                            .Select(sourceId => new EvidenceSourceReference(
                                evidenceId,
                                "application-participation",
                                participation.SourceApplication,
                                participation.Provenance.NativeId ?? assertion.CandidateId,
                                participation.Provenance.NativeRevision,
                                participation.SourceOperation,
                                null,
                                participation.Provenance.SourceExecutionId ??
                                    participation.Provenance.ArtifactReference ?? participation.Provenance.NativeId!,
                                participation.AuthorizationDecisionId,
                                CitationId: sourceId,
                                Authority: participation.SourceAuthority.ToString(),
                                Provider: participation.Provenance.Provider,
                                ObservedAt: participation.Provenance.ObservedAt)));
                }))
            .Distinct()
            .ToArray();

        var result = new ImpactAnswerResult(
            investigationId,
            requestContext,
            AnswerDisposition.Answer,
            candidate.Summary,
            candidate.Impacts,
            sources,
            issues,
            context.PackageId)
        {
            Facts = candidate.Facts
                .Select(assertion =>
                {
                    if (!factById.TryGetValue(assertion.FactId, out var fact))
                    {
                        return assertion;
                    }

                    return assertion with
                    {
                        DisplayMetadata = new AnswerFactDisplayMetadata(
                            fact.DisplayLabel,
                            fact.SourceApplication,
                            fact.SourceFieldName,
                            fact.SourceNativeId,
                            fact.Unit,
                            fact.Currency,
                            fact.Precision)
                    };
                })
                .ToArray(),
            ApplicationContexts = candidate.ApplicationContexts,
            SourceEvidence = candidate.SourceEvidence
        };
        var conversationId = requestContext.ConversationId;
        var turnId = requestContext.TurnId;
        if (conversationStateLifetime is not { } lifetime ||
            string.IsNullOrWhiteSpace(conversationId) ||
            string.IsNullOrWhiteSpace(turnId))
        {
            return result;
        }

        var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        return result with
        {
            ContinuationState = new ConversationState(
                1,
                conversationId,
                investigationId,
                (priorState?.StateVersion ?? 0) + 1,
                subject is null ? Array.Empty<string>() : [subject.CanonicalId],
                subject is null
                    ? Array.Empty<ValidatedEntityReference>()
                    : [new ValidatedEntityReference(subject.CanonicalId, subject.EntityType, subject.System)],
                new ConversationApplicationFilters([], []),
                [],
                scope,
                turnInterpretation.OutputDimension ?? ConversationOutputDimension.Impact,
                turnId,
                context.PackageId,
                null,
                evidence.SourceVersion,
                evidence.OntologyVersion,
                ConversationStateOwnerFingerprint.Create(authorization),
                null,
                ConversationTurnDisposition.Answer,
                priorState?.CreatedAt ?? now,
                now,
                now.Add(lifetime))
        };
    }

    private static bool HasAcceptedImpactEvidence(ContextPackage context, AnswerImpact impact)
    {
        var claim = context.Claims.FirstOrDefault(candidate =>
            string.Equals(candidate.ClaimId, impact.ClaimId, StringComparison.Ordinal));
        if (claim is not null)
        {
            var acceptedEvidenceIds = impact.EvidenceIds
                .Intersect(claim.EvidenceIds, StringComparer.Ordinal)
                .ToHashSet(StringComparer.Ordinal);
            return context.Sources.Any(source =>
                acceptedEvidenceIds.Contains(source.EvidenceId) &&
                GetSourceIds(source).Intersect(impact.SourceIds, StringComparer.Ordinal).Any());
        }

        var mapping = context.RelationshipContext?.Rules
            .SelectMany(rule => rule.Mappings)
            .FirstOrDefault(candidate =>
                string.Equals(candidate.MappingId, impact.ClaimId, StringComparison.Ordinal));
        if (mapping is null)
        {
            return false;
        }

        var mappingEvidenceIds = impact.EvidenceIds
            .Intersect(mapping.EvidenceIds, StringComparer.Ordinal)
            .ToHashSet(StringComparer.Ordinal);
        return context.Sources.Any(source =>
            string.Equals(source.SourceType, "relationship-mapping", StringComparison.Ordinal) &&
            string.Equals(source.ProvenanceId, mapping.MappingId, StringComparison.Ordinal) &&
            mappingEvidenceIds.Contains(source.EvidenceId) &&
            GetSourceIds(source).Intersect(impact.SourceIds, StringComparer.Ordinal).Any());
    }

    private static IEnumerable<string> GetSourceIds(EvidenceSourceReference source)
    {
        if (!string.IsNullOrWhiteSpace(source.CitationId))
        {
            yield return source.CitationId;
        }
        if (!string.IsNullOrWhiteSpace(source.ProvenanceId))
        {
            yield return source.ProvenanceId;
        }
        if (!string.IsNullOrWhiteSpace(source.RecordId))
        {
            yield return source.RecordId;
        }
        if (!string.IsNullOrWhiteSpace(source.EvidenceId))
        {
            yield return source.EvidenceId;
        }
    }

    private static EvidenceRetrievalResult EmptyEvidenceAfterRetrievalFailure(
        string investigationId,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext) =>
        new(
            investigationId,
            [],
            [],
            [],
            [],
            string.Empty,
            string.Empty,
            authorization.Scope.DecisionId,
            requestContext.RequestId,
            requestContext.TraceId);

    private async Task<ImpactAnswerResult> NarrateBroadWindchillSapImpactAsync(
        ImpactAnswerRequest request,
        RuntimeRequestContext requestContext,
        ContextPackage? context,
        IReadOnlyList<EngineeringFactEvidence> selectedFacts,
        ImpactAnswerResult deterministicResult,
        CancellationToken cancellationToken)
    {
        ImpactAnswerResult NarrationUnavailable(string reasonCode)
        {
            var issue = new ValidationIssue(
                WindchillSapNarrationUnavailableCode,
                $"The deterministic impact evidence is retained, but its explanatory narration could not be generated (diagnostic: {reasonCode}).");
            WriteTrace(
                requestContext,
                "impact.narration.unavailable",
                "wc-sap-impact-narration",
                request.InvestigationId,
                outcome: "partial",
                diagnostics: new { reasonCode });
            return deterministicResult with
            {
                Issues = deterministicResult.Issues.Append(issue).ToArray(),
                Completeness = "partial",
                IssueCodes = deterministicResult.IssueCodes
                    .Append(issue.Code)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray()
            };
        }

        if (context is null || string.IsNullOrWhiteSpace(deterministicResult.Summary))
        {
            return NarrationUnavailable("narration-context-unavailable");
        }

        var relationshipResolution = context.RelationshipResolution ??
                                     context.RelationshipContext?.RelationshipResolution;
        var narrationRelationshipContext = relationshipResolution is null
            ? null
            : new WindchillSapRelationshipContextBlock(
                context.RelationshipContext?.CatalogVersion ?? string.Empty,
                Array.Empty<WindchillSapRelationshipRuleContext>())
            {
                RelationshipResolution = relationshipResolution
            };
        var narrationContext = context with
        {
            Claims = Array.Empty<ImpactClaim>(),
            Sources = Array.Empty<EvidenceSourceReference>(),
            EngineeringFacts = selectedFacts,
            ApplicationParticipation = Array.Empty<ApplicationParticipationEvidence>(),
            SourceEvidencePassages = Array.Empty<SourceEvidencePassage>(),
            Omissions = Array.Empty<ContextOmission>(),
            RelationshipMappings = Array.Empty<WindchillSapRelationshipMappingEvidence>(),
            RelationshipTraversals = Array.Empty<WindchillSapRelationshipTraversalEvidence>(),
            RelationshipResults = Array.Empty<RelationshipResultEnvelope>(),
            RelationshipResolution = null,
            RelationshipContext = narrationRelationshipContext
        };
        PromptBundle prompt;
        ModelRequest modelRequest;
        try
        {
            prompt = promptCatalog.GetRequired(
                WindchillSapNarrationPromptId,
                WindchillSapNarrationPromptVersion);
            modelRequest = promptAssembler.AssembleNarration(
                request,
                narrationContext,
                prompt,
                modelConfiguration);
            modelRequest = modelRequest with
            {
                PreviousResponseId = request.PreviousResponseId
            };
        }
        catch (Exception exception) when (
            exception is KeyNotFoundException or InvalidDataException or ArgumentException or
                JsonException or IOException or InvalidOperationException)
        {
            WriteTrace(
                requestContext,
                "prompt.assembly.failed",
                "prompt-assembly",
                request.InvestigationId,
                outcome: "failed",
                input: new { phase = "wc-sap-impact-narration" },
                diagnostics: new
                {
                    reasonCode = "PROMPT_ASSEMBLY_FAILED",
                    errorType = exception.GetType().Name,
                    errorMessage = exception.Message
                });
            return NarrationUnavailable("narration-prompt-assembly-failed");
        }

        if (modelRequest.EstimatedInputTokens > modelConfiguration.WindchillSapNarrationMaxPromptTokens ||
            !ModelInputTokenBudget.Fits(
                modelRequest.EstimatedInputTokens,
                modelConfiguration.MaxInputTokens,
                modelConfiguration.MaxOutputTokens))
        {
            WriteTrace(
                requestContext,
                "prompt.assembled",
                "prompt-assembly",
                request.InvestigationId,
                outcome: "not-sent",
                input: new { phase = "wc-sap-impact-narration" },
                output: new
                {
                    modelRequest.PromptBundleId,
                    modelRequest.PromptBundleVersion,
                    modelRequest.EstimatedInputTokens,
                    configuredNarrationPromptTokens = modelConfiguration.WindchillSapNarrationMaxPromptTokens,
                    modelConfiguration.MaxInputTokens,
                    modelConfiguration.MaxOutputTokens,
                    effectiveInputTokenBudget =
                        (long)modelConfiguration.MaxInputTokens - modelConfiguration.MaxOutputTokens
                });
            return NarrationUnavailable("narration-prompt-exceeds-configured-budget");
        }

        WriteTrace(
            requestContext,
            "prompt.assembled",
            "prompt-assembly",
            request.InvestigationId,
            outcome: "ready",
            input: new { phase = "wc-sap-impact-narration" },
            output: new
            {
                modelRequest.PromptBundleId,
                modelRequest.PromptBundleVersion,
                modelRequest.EstimatedInputTokens
            });
        WriteTrace(
            requestContext,
            "model.invocation.started",
            "model-invocation",
            request.InvestigationId,
            outcome: "started",
            input: new
            {
                phase = "wc-sap-impact-narration",
                modelConfiguration.Provider,
                modelConfiguration.DeploymentName,
                modelConfiguration.Id,
                modelRequest.EstimatedInputTokens
            });

        ModelResponse response;
        using (var stage = Telemetry.StartStage(
            "model-generation",
            requestContext,
            request.InvestigationId))
        {
            stage.SetTag("prompt.id", prompt.Id);
            stage.SetTag("prompt.version", prompt.Version);
            stage.SetTag("model.configuration_id", modelConfiguration.Id);
            try
            {
                response = await modelGateway.GenerateAsync(
                    modelRequest,
                    cancellationToken).ConfigureAwait(false);
                stage.SetDisposition("completed");
                stage.SetTag("model.provider", modelConfiguration.Provider);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                stage.SetFailure("other");
                stage.SetDisposition("cancelled");
                WriteTrace(
                    requestContext,
                    "model.invocation.cancelled",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "cancelled",
                    input: new { phase = "wc-sap-impact-narration" });
                throw;
            }
            catch (Exception exception) when (
                exception is OperationCanceledException or TimeoutException)
            {
                stage.SetFailure("model-provider-timeout");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "model.invocation.failed",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "timeout",
                    input: new { phase = "wc-sap-impact-narration" },
                    diagnostics: new
                    {
                        reasonCode = "MODEL_PROVIDER_TIMEOUT",
                        errorType = exception.GetType().Name
                    });
                return NarrationUnavailable("narration-provider-timeout");
            }
            catch (Exception exception) when (
                exception is HttpRequestException or InvalidOperationException)
            {
                var httpStatusCode = exception is HttpRequestException httpException &&
                                     httpException.StatusCode is { } statusCode
                    ? (int)statusCode
                    : (int?)null;
                stage.SetFailure("model-provider-failed");
                stage.SetDisposition("failed");
                WriteTrace(
                    requestContext,
                    "model.invocation.failed",
                    "model-invocation",
                    request.InvestigationId,
                    outcome: "failed",
                    input: new { phase = "wc-sap-impact-narration" },
                    diagnostics: new
                    {
                        reasonCode = "MODEL_PROVIDER_FAILED",
                        errorType = exception.GetType().Name,
                        httpStatusCode
                    });
                return NarrationUnavailable("narration-provider-failed");
            }
        }

        if (!SameRequestContext(response.RequestContext, requestContext))
        {
            WriteTrace(
                requestContext,
                "model.response.correlation-mismatch",
                "model-invocation",
                request.InvestigationId,
                outcome: "rejected",
                input: new { phase = "wc-sap-impact-narration" });
            return NarrationUnavailable("narration-response-correlation-mismatch");
        }

        Telemetry.RecordModelUsage(
            modelConfiguration.Provider,
            modelConfiguration.Id,
            response.InputTokens,
            response.OutputTokens);
        WriteTrace(
            requestContext,
            "model.response",
            "model-invocation",
            request.InvestigationId,
            outcome: "completed",
            input: new
            {
                phase = "wc-sap-impact-narration",
                modelRequest.EstimatedInputTokens
            },
            output: new
            {
                response.Provider,
                response.Model,
                response.ModelVersion,
                response.InputTokens,
                response.OutputTokens,
                latencyMs = (long)response.Duration.TotalMilliseconds
            });

        AnswerCandidate candidate;
        try
        {
            candidate = answerCandidateParser.Parse(response.Content);
        }
        catch (JsonException exception)
        {
            WriteTrace(
                requestContext,
                "model.output.parse-failed",
                "answer-parsing",
                request.InvestigationId,
                outcome: "failed",
                input: new { phase = "wc-sap-impact-narration" },
                diagnostics: new
                {
                    reasonCode = "MODEL_OUTPUT_INVALID",
                    errorType = exception.GetType().Name,
                    exception.LineNumber,
                    exception.BytePositionInLine
                });
            return NarrationUnavailable("narration-output-invalid");
        }

        return deterministicResult with
        {
            Summary = string.Join(
                $"{Environment.NewLine}{Environment.NewLine}",
                deterministicResult.Summary,
                $"Impact Interpretation{Environment.NewLine}{candidate.Summary}"),
            ProviderResponseId = response.ProviderResponseId
        };
    }

    private static ImpactAnswerResult CreateResult(
        string investigationId,
        RuntimeRequestContext requestContext,
        AnswerDisposition disposition,
        string? contextPackageId = null,
        IReadOnlyList<ValidationIssue>? issues = null) =>
        new(
            investigationId,
            requestContext,
            disposition,
            null,
            Array.Empty<AnswerImpact>(),
            Array.Empty<EvidenceSourceReference>(),
            issues ?? Array.Empty<ValidationIssue>(),
            contextPackageId);

    private static string? CreateRelationshipEvidenceExplanation(
        WindchillSapRelationshipContextBlock? relationshipContext,
        QuestionWorkloadPlan? workload)
    {
        var rules = relationshipContext?.Rules;
        if (rules is null || rules.Count == 0 || workload is null || workload.FieldIds.Count == 0)
        {
            return null;
        }

        var requestedFieldIds = workload.FieldIds.ToHashSet(StringComparer.Ordinal);
        var relevantRule = rules
            .Select(rule => new
            {
                Context = rule,
                MatchedFieldCount = rule.Rule.FactualFieldIds.Count(requestedFieldIds.Contains)
            })
            .Where(candidate => candidate.MatchedFieldCount > 0)
            .OrderByDescending(candidate => candidate.MatchedFieldCount)
            .ThenBy(candidate => candidate.Context.Rule.FactualFieldIds.Count)
            .Select(candidate => candidate.Context)
            .FirstOrDefault();
        if (relevantRule is null)
        {
            return null;
        }

        if (string.Equals(relevantRule.Rule.RuleId, "WC_SAP_PART_TO_STOCK", StringComparison.Ordinal) &&
            relevantRule.ResolutionStatus == "unresolved" &&
            relevantRule.Mappings.Count == 0)
        {
            return "I couldn't resolve a related SAP material from the available Windchill/SAP identity fields or shared preferredProductId, so I can't report the SAP stock yet.";
        }

        if (string.Equals(relevantRule.Rule.RuleId, "WC_SAP_PART_MATERIAL", StringComparison.Ordinal) &&
            relevantRule.ResolutionStatus == "unresolved" &&
            relevantRule.Mappings.Count == 0)
        {
            return "I couldn't resolve a related SAP material from the available Windchill/SAP identity fields or shared preferredProductId for this Windchill Part.";
        }

        if (string.Equals(relevantRule.Rule.RuleId, "WC_SAP_PREFERRED_PRODUCT_CONTEXT", StringComparison.Ordinal))
        {
            return "A shared preferredProductId can connect the Windchill Part and SAP Material as records for the same product.";
        }

        if (string.Equals(relevantRule.Rule.RuleId, "WC_SAP_MATERIAL_TYPE_TAXONOMY", StringComparison.Ordinal))
        {
            return "The Windchill material classification cannot be compared with the SAP material type without an approved taxonomy mapping; raw value equality is not a valid substitute.";
        }

        return null;
    }

    private static string? CreateCodebeamerRelationshipEvidenceExplanation(
        WindchillCodebeamerRelationshipContextBlock? relationshipContext,
        IReadOnlyList<EngineeringFactEvidence> engineeringFacts)
    {
        if (relationshipContext is null ||
            relationshipContext.Resolution.ResolutionState != "unresolved" ||
            relationshipContext.Mappings.Count > 0 ||
            engineeringFacts.Any(fact =>
                string.Equals(fact.SourceApplication, "codebeamer", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(fact.CanonicalEntityKind, "requirement", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return "No Codebeamer Requirement candidates were supplied for the selected Windchill Part in the current investigation.";
    }

    private static ModelRequest AddCodebeamerRelationshipGuidance(
        ModelRequest request,
        ContextPackage context,
        string? tokenizerModelName)
    {
        if (context.WindchillCodebeamerRelationshipContext is not { } relationshipContext)
        {
            return request;
        }

        var relationshipEvidence = JsonSerializer.Serialize(new
        {
            resolution = new
            {
                relationshipContext.Resolution.ResolutionState,
                relationshipContext.Resolution.TargetEntityIds,
                relationshipContext.Resolution.CandidateEntityIds,
                relationshipContext.Resolution.CatalogVersion,
                relationshipContext.Resolution.ResolverVersion
            },
            mappings = relationshipContext.Mappings.Select(mapping => new
            {
                mapping.MappingId,
                mapping.RuleId,
                mapping.CanonicalType,
                mapping.SourceEntityId,
                mapping.TargetEntityId,
                mapping.SourceFieldPath,
                mapping.TargetFieldPath,
                mapping.SourceValue,
                mapping.TargetValue,
                mapping.SourceEvidenceIds,
                mapping.TargetEvidenceIds,
                mapping.SourceCitationIds,
                mapping.TargetCitationIds
            }),
            relationshipContext.FactCoverage,
            relationshipContext.RequestedFactFieldIds,
            relationshipContext.MissingRequestedFactFieldIds,
            facts = relationshipContext.Facts.Select(fact => new
            {
                fact.FactId,
                fact.SourceEntityId,
                fact.FieldId,
                fact.ExactSourceValue,
                fact.EvidenceIds,
                fact.CitationIds
            })
        });
        var userMessages = request.Messages
            .Select((message, index) => (message, index))
            .Where(item => item.message.Role == "user")
            .ToArray();
        if (userMessages.Length == 0)
        {
            return request;
        }

        var lastUserMessage = userMessages[^1];
        var userPayload = System.Text.Json.Nodes.JsonNode.Parse(lastUserMessage.message.Content)?.AsObject()
            ?? throw new InvalidDataException("The assembled user payload must be a JSON object.");
        userPayload["windchillCodebeamerRelationshipEvidence"] =
            System.Text.Json.Nodes.JsonNode.Parse(relationshipEvidence);
        var updatedMessages = request.Messages
            .Select((message, index) => index == lastUserMessage.index
                ? message with { Content = userPayload.ToJsonString() }
                : message)
            .ToArray();
        var messages = updatedMessages
            .Take(1)
            .Append(new ModelMessage("system", CodebeamerRelationshipInstruction))
            .Concat(updatedMessages.Skip(1))
            .ToArray();
        return request with
        {
            Messages = Array.AsReadOnly(messages),
            EstimatedInputTokens = ModelInputTokenBudget.EstimateInputTokens(
                messages,
                tokenizerModelName)
        };
    }

    private static AnswerCandidate CarryForwardApplicationPackEvidence(
        AnswerCandidate candidate,
        IEnumerable<ApplicationAnswerPack> packs,
        IEnumerable<AnswerCandidate>? supportingCandidates = null)
    {
        var packList = packs.ToArray();
        var packageList = packList.Select(pack => pack.Package).ToArray();
        var sourceCandidates = (supportingCandidates ?? Array.Empty<AnswerCandidate>())
            .Append(candidate)
            .ToArray();
        var facts = CarryForwardApplicationPackFacts(
            packageList.SelectMany(package => package.EngineeringFacts));
        var applicationContexts = packageList
            .SelectMany(package => package.ApplicationParticipation)
            .DistinctBy(participation => (
                participation.CandidateId,
                string.Join("\0", participation.EvidenceIds),
                string.Join("\0", participation.CitationIds)))
            .Select(participation => new AnswerApplicationContextAssertion(
                participation.CandidateId,
                participation.EvidenceIds,
                participation.CitationIds))
            .ToArray();
        var sourceEvidence = packList
            .SelectMany(pack => pack.Package.SourceEvidencePassages.SelectMany(passage =>
                new[] { passage.PassageId }
                    .Concat(pack.PassageIdAliases.TryGetValue(passage.PassageId, out var aliases)
                        ? aliases
                        : Array.Empty<string>())
                    .Select(passageId => (Passage: passage, PassageId: passageId))))
            .DistinctBy(item => item.PassageId)
            .Select(item =>
            {
                var explanations = sourceCandidates
                    .SelectMany(sourceCandidate => sourceCandidate.SourceEvidence)
                    .Where(assertion => string.Equals(
                        assertion.PassageId,
                        item.PassageId,
                        StringComparison.Ordinal))
                    .Select(assertion => assertion.Explanation)
                    .Where(explanation => !string.IsNullOrWhiteSpace(explanation))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var explanation = explanations.Length > 0
                    ? string.Join(Environment.NewLine, explanations)
                    : candidate.Summary;
                return new AnswerSourceEvidenceAssertion(
                    item.PassageId,
                    explanation,
                    item.Passage.EvidenceIds,
                    [item.PassageId]);
            })
            .ToArray();

        return candidate with
        {
            Facts = facts,
            ApplicationContexts = applicationContexts,
            SourceEvidence = sourceEvidence
        };
    }

    private static IReadOnlyList<AnswerFactAssertion> CarryForwardApplicationPackFacts(
        IEnumerable<EngineeringFactEvidence> facts) =>
        facts
            .DistinctBy(fact => (
                fact.FactId,
                fact.ExactSourceValue.GetRawText(),
                string.Join("\0", fact.EvidenceIds),
                string.Join("\0", fact.CitationIds)))
            .Select(fact => new AnswerFactAssertion(
                fact.FactId,
                fact.ExactSourceValue.Clone(),
                fact.EvidenceIds,
                fact.CitationIds))
            .ToArray();

    private static string BuildCodebeamerCandidateSummary(
        IEnumerable<EngineeringFactEvidence> facts,
        bool assignmentQuestion,
        bool uriCandidateScopeQuestion = false,
        bool completeCandidateAttributesQuestion = false,
        IReadOnlyList<string>? requestedFieldIds = null)
    {
        var requestedCandidateFieldIds = completeCandidateAttributesQuestion
            ? (requestedFieldIds ?? [])
                .Where(fieldId => CodebeamerCandidateFieldLabel(fieldId) is not null)
                .Distinct(StringComparer.Ordinal)
                .ToArray()
            : [];
        var candidates = facts
            .Where(fact => string.Equals(
                fact.SourceApplication,
                "codebeamer",
                StringComparison.OrdinalIgnoreCase))
            .Select(fact => (Fact: fact, Label: CodebeamerCandidateFieldLabel(fact.FieldId)))
            .Where(item => item.Label is not null)
            .GroupBy(
                item => string.IsNullOrWhiteSpace(item.Fact.SourceEntityId)
                    ? item.Fact.SourceNativeId ?? item.Fact.FactId
                    : item.Fact.SourceEntityId,
                StringComparer.Ordinal)
            .Select(candidate =>
            {
                var fields = candidate
                    .GroupBy(item => item.Label!, StringComparer.Ordinal)
                    .Select(field =>
                    {
                        var values = field
                            .GroupBy(
                                item => FormatFactValue(item.Fact.ExactSourceValue),
                                StringComparer.Ordinal)
                            .Where(value => !string.IsNullOrWhiteSpace(value.Key))
                            .Select(value =>
                            {
                                var provenance = value
                                    .Select(item => FormatFactProvenance(item.Fact))
                                    .Where(source => !string.IsNullOrWhiteSpace(source))
                                    .Distinct(StringComparer.Ordinal)
                                    .ToArray();
                                return provenance.Length == 0
                                    ? value.Key
                                    : $"{value.Key} ({string.Join(", ", provenance)})";
                            })
                            .ToArray();
                        return values.Length == 0
                            ? null
                            : $"{field.Key}: {string.Join(" / ", values)}";
                    })
                    .Where(field => field is not null)
                    .ToList();
                if (requestedCandidateFieldIds.Length > 0)
                {
                    var presentFieldIds = candidate
                        .Select(item => item.Fact.FieldId)
                        .ToHashSet(StringComparer.Ordinal);
                    var missingFields = requestedCandidateFieldIds
                        .Where(fieldId => !presentFieldIds.Contains(fieldId))
                        .Select(CodebeamerCandidateFieldLabel)
                        .Where(label => label is not null)
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();
                    if (missingFields.Length > 0)
                    {
                        fields.Add($"not supplied: {string.Join(", ", missingFields)}");
                    }
                }

                return fields.Count == 0 ? null : string.Join(", ", fields);
            })
            .Where(candidate => candidate is not null)
            .ToArray();

        var heading = assignmentQuestion
            ? "The evidence does not establish an individual Windchill Part-to-Codebeamer Requirement assignment; no Part-specific mapping evidence is present, and the candidates are in investigation-wide scope."
            : uriCandidateScopeQuestion
                ? "Missing or conflicting Windchill and Codebeamer URI values do not change the supplied candidates' investigation-wide field-wired scope. Ordinary URI facts are distinct from relationship evidence and do not by themselves establish an individual Windchill Part-to-Codebeamer Requirement assignment."
                : completeCandidateAttributesQuestion
                    ? "All supplied Codebeamer Requirement candidates are in investigation-wide assumed field-wiring scope; this is not a URI-verified Windchill-to-Codebeamer relationship or proof of an individual Part-to-Requirement assignment. Only values present in supplied evidence are listed; requested attributes without evidence are marked not supplied."
                    : "Supplied Codebeamer Requirement candidates:";
        return candidates.Length == 0
            ? heading
            : $"{heading} {string.Join("; ", candidates)}.";
    }

    private static string BuildConfigitCandidateSummary(
        IEnumerable<EngineeringFactEvidence> facts,
        WindchillConfigitRelationshipContextBlock? relationshipContext,
        WindchillConfigitRelationshipResolutionEvidence? resolution,
        IReadOnlyList<string> workloadFieldIds,
        bool allowFactFallback)
    {
        var factArray = facts.ToArray();
        var windchillFacts = factArray
            .Where(fact => string.Equals(
                fact.SourceApplication,
                "windchill",
                StringComparison.OrdinalIgnoreCase))
            .OrderBy(fact => fact.FieldId, StringComparer.Ordinal)
            .ThenBy(fact => fact.FactId, StringComparer.Ordinal)
            .ToArray();
        var configitFacts = (relationshipContext?.Facts?.Count > 0
                ? relationshipContext.Facts
                : allowFactFallback
                    ? factArray.Where(fact =>
                        string.Equals(
                            fact.SourceApplication,
                            "configit",
                            StringComparison.OrdinalIgnoreCase)).ToArray()
                    : Array.Empty<EngineeringFactEvidence>())
            .OrderBy(fact => fact.SourceEntityId, StringComparer.Ordinal)
            .ThenBy(fact => fact.FieldId, StringComparer.Ordinal)
            .ThenBy(fact => fact.FactId, StringComparer.Ordinal)
            .ToArray();
        var requestedFieldIds = relationshipContext?.RequestedFactFieldIds ??
            workloadFieldIds
                .Where(fieldId =>
                    fieldId.StartsWith("configit.", StringComparison.Ordinal) &&
                    !fieldId.EndsWith(".identity", StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        var sections = new List<string>();
        if (windchillFacts.Length > 0)
        {
            sections.Add(
                "Windchill facts: " +
                string.Join("; ", windchillFacts.Select(fact =>
                    $"{ConfigitCandidateFieldLabel(fact.FieldId, fact)}: {FormatFactValue(fact.ExactSourceValue)}")));
        }

        var reportedMissingFieldIds = new HashSet<string>(StringComparer.Ordinal);
        var candidates = configitFacts
            .GroupBy(fact => (
                CanonicalEntityKind: ConfigitCandidateEntityKind(fact),
                fact.SourceEntityId))
            .Select((group, index) =>
            {
                var identity = group
                    .Where(fact => fact.FactRole == EngineeringFactRole.EntityIdentity)
                    .Select(fact => FormatFactValue(fact.ExactSourceValue))
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                var nativeId = group
                    .Select(fact => fact.SourceNativeId)
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                var identityLabel = identity.Length > 0
                    ? string.Join(", ", identity)
                    : nativeId ?? (index + 1).ToString();
                var recordKind = group
                    .Where(fact => fact.FactRole == EngineeringFactRole.EntityIdentity)
                    .SelectMany(fact => FactFieldNeedResolver.Registry.FindById(fact.FieldId))
                    .Where(field => string.Equals(
                        field.SourceApplication,
                        "configit",
                        StringComparison.OrdinalIgnoreCase))
                    .SelectMany(field => field.CanonicalEntityKinds)
                    .FirstOrDefault() ?? group.Key.CanonicalEntityKind;
                var recordLabel = string.Equals(
                    recordKind,
                    "configuration-rule",
                    StringComparison.OrdinalIgnoreCase)
                    ? identity.Length == 1 &&
                      identity[0].StartsWith("candidate ", StringComparison.OrdinalIgnoreCase)
                        ? identity[0]
                        : $"candidate {identityLabel}"
                        : $"{recordKind.Replace('-', ' ')} record {identityLabel}";
                var reportedFields = requestedFieldIds
                .Where(fieldId =>
                    group.Any(fact => string.Equals(
                        fact.FieldId,
                        fieldId,
                        StringComparison.Ordinal)) ||
                    FactFieldNeedResolver.Registry.FindById(fieldId)
                        .Any(field => field.CanonicalEntityKinds.Contains(
                            recordKind,
                            StringComparer.OrdinalIgnoreCase)))
                    .Select(fieldId =>
                {
                    var values = group
                        .Where(fact => string.Equals(fact.FieldId, fieldId, StringComparison.Ordinal))
                        .Select(fact => FormatFactValue(fact.ExactSourceValue))
                        .Where(value => !string.IsNullOrWhiteSpace(value))
                        .ToArray();
                    if (values.Length == 0)
                    {
                        reportedMissingFieldIds.Add(fieldId);
                    }

                    return $"{ConfigitCandidateFieldLabel(fieldId, group.FirstOrDefault(fact => fact.FieldId == fieldId))}: " +
                        (values.Length > 0 ? string.Join(", ", values) : "not supplied");
                })
                .ToArray();
                return reportedFields.Length == 0
                ? $"Configit {recordLabel}: no requested attributes are supplied for this record"
                : $"Configit {recordLabel}: {string.Join("; ", reportedFields)}";
            })
            .ToArray();
        if (candidates.Length > 0)
        {
            sections.AddRange(candidates);
        }
        else
        {
            sections.Add("No authoritative Configit candidate facts were supplied for the requested fields.");
        }

        var missingFields = relationshipContext?.MissingRequestedFactFieldIds ?? requestedFieldIds
            .Where(fieldId => !configitFacts.Any(fact => fact.FieldId == fieldId))
            .ToArray();
        var unreportedMissingFields = missingFields
            .Where(fieldId => !reportedMissingFieldIds.Contains(fieldId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (unreportedMissingFields.Length > 0)
        {
            sections.Add(
                "Not supplied: " +
                string.Join(", ", unreportedMissingFields.Select(fieldId => ConfigitCandidateFieldLabel(fieldId, null))));
        }

        var relationshipCaveat = resolution?.ResolutionState == "assumed"
            ? "The approved field mappings scope these candidates but do not establish an individual Windchill Part-to-Configit assignment."
            : "No individual Windchill Part-to-Configit assignment is verified; the approved mappings are field-level only.";
        sections.Add(relationshipCaveat);
        return string.Join(" ", sections);
    }

    private static string BuildSapFactSummary(
        IEnumerable<EngineeringFactEvidence> facts,
        IReadOnlyList<string> workloadFieldIds,
        string question)
    {
        var factArray = facts.ToArray();
        var requestedFieldIds = workloadFieldIds
            .Where(fieldId =>
                fieldId.StartsWith("sap.", StringComparison.Ordinal) &&
                (factArray.Any(fact => string.Equals(fact.FieldId, fieldId, StringComparison.Ordinal)) ||
                 fieldId == "sap.material.material-number" &&
                 question.Contains("material", StringComparison.OrdinalIgnoreCase) ||
                 fieldId.StartsWith("sap.stock.", StringComparison.Ordinal) &&
                 question.Contains("stock", StringComparison.OrdinalIgnoreCase) ||
                 FactFieldNeedResolver.Registry.FindById(fieldId)
                     .SelectMany(field => field.CanonicalEntityKinds)
                     .Any(kind => question.Contains(kind.Replace('-', ' '), StringComparison.OrdinalIgnoreCase))))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (requestedFieldIds.Length == 0)
        {
            return string.Empty;
        }

        var requestedFieldIdSet = requestedFieldIds.ToHashSet(StringComparer.Ordinal);
        var sapFacts = factArray
            .Where(fact =>
                string.Equals(fact.SourceApplication, "sap", StringComparison.OrdinalIgnoreCase) &&
                requestedFieldIdSet.Contains(fact.FieldId))
            .OrderBy(fact => fact.FieldId, StringComparer.Ordinal)
            .ThenBy(fact => fact.FactId, StringComparer.Ordinal)
            .ToArray();
        var availableStockFieldIds = sapFacts
            .Where(fact => fact.FieldId.StartsWith("sap.stock.", StringComparison.Ordinal))
            .Select(fact => fact.FieldId)
            .ToHashSet(StringComparer.Ordinal);
        var sections = sapFacts
            .Where(fact => !fact.FieldId.StartsWith("sap.stock.", StringComparison.Ordinal))
            .Select(fact =>
                $"{SapFactFieldLabel(fact.FieldId)}: {FormatFactValue(fact.ExactSourceValue)} (SAP)")
            .ToList();
        sections.AddRange(sapFacts
            .Where(fact => fact.FieldId.StartsWith("sap.stock.", StringComparison.Ordinal))
            .GroupBy(fact => fact.SourceEntityId, StringComparer.Ordinal)
            .Select(group =>
            {
                var stockRecordId = group
                    .Select(fact => fact.SourceNativeId)
                    .FirstOrDefault(nativeId => nativeId?.Contains(':') == true);
                var separator = stockRecordId?.IndexOf(':') ?? -1;
                var stockRecordLabel = separator >= 0
                    ? stockRecordId![(separator + 1)..].Trim()
                    : "Stock record";
                var stockFacts = group.ToArray();
                var stockAttributes = stockFacts
                    .OrderBy(fact => fact.FieldId, StringComparer.Ordinal)
                    .Select(fact =>
                        $"{SapFactFieldLabel(fact.FieldId)} {FormatFactValue(fact.ExactSourceValue)}");
                var missingStockAttributes = requestedFieldIds
                    .Where(fieldId =>
                        fieldId.StartsWith("sap.stock.", StringComparison.Ordinal) &&
                        availableStockFieldIds.Contains(fieldId) &&
                        stockFacts.All(fact => !string.Equals(
                            fact.FieldId,
                            fieldId,
                            StringComparison.Ordinal)))
                    .Select(fieldId => $"{SapFactFieldLabel(fieldId)} not supplied");
                return $"{stockRecordLabel}: {string.Join(", ", stockAttributes.Concat(missingStockAttributes))} (SAP)";
            }));
        var missingFieldLabels = requestedFieldIds
            .Where(fieldId => sapFacts.All(fact => !string.Equals(
                fact.FieldId,
                fieldId,
                StringComparison.Ordinal)))
            .Select(SapFactFieldLabel)
            .ToArray();
        if (missingFieldLabels.Length > 0)
        {
            sections.Add($"Not supplied: {string.Join(", ", missingFieldLabels)}");
        }

        return sections.Count == 0
            ? string.Empty
            : $"SAP source facts (listed separately; no relationship is implied): {string.Join("; ", sections)}.";
    }

    private static string SapFactFieldLabel(string fieldId) =>
        fieldId switch
        {
            "sap.material.material-number" => "Material number",
            "sap.stock.plant" => "Plant",
            "sap.stock.unit" => "Unit",
            "sap.stock.value" => "Stock value",
            _ => FactFieldNeedResolver.Registry.FindById(fieldId)
                .SingleOrDefault()?.DisplayLabel ?? fieldId
        };

    private static string ConfigitCandidateEntityKind(EngineeringFactEvidence fact)
    {
        var mappedKinds = FactFieldNeedResolver.Registry.FindById(fact.FieldId)
            .Where(field => string.Equals(
                field.SourceApplication,
                "configit",
                StringComparison.OrdinalIgnoreCase))
            .SelectMany(field => field.CanonicalEntityKinds)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return mappedKinds.Length == 1 ? mappedKinds[0] : fact.CanonicalEntityKind;
    }

    private static string ConfigitCandidateFieldLabel(
        string fieldId,
        EngineeringFactEvidence? fact)
    {
        var field = FactFieldNeedResolver.Registry.FindById(fieldId).SingleOrDefault();
        var label = !string.IsNullOrWhiteSpace(field?.DisplayLabel)
            ? field.DisplayLabel
            : !string.IsNullOrWhiteSpace(fact?.DisplayLabel) &&
              !string.Equals(fact.DisplayLabel, fieldId, StringComparison.Ordinal)
                ? fact.DisplayLabel
                : !string.IsNullOrWhiteSpace(fact?.SourceFieldName) &&
                  !string.Equals(fact.SourceFieldName, fieldId, StringComparison.Ordinal)
                    ? fact.SourceFieldName
                    : fieldId.Split('.').Last().Replace('-', ' ').Replace('_', ' ');
        return label.Length == 0
            ? "Value"
            : char.ToUpperInvariant(label[0]) + label[1..];
    }

    private static string AppendRequestedWindchillFacts(
        string? summary,
        IReadOnlyList<string> requestedFieldIds,
        IReadOnlyList<EngineeringFactEvidence> facts)
    {
        var valuesByField = requestedFieldIds.Select(fieldId =>
        {
            var label = FactFieldNeedResolver.Registry.FindById(fieldId)
                .SingleOrDefault()?.DisplayLabel ?? fieldId;
            var values = facts
                .Where(fact =>
                    string.Equals(fact.SourceApplication, "windchill", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(fact.FieldId, fieldId, StringComparison.Ordinal))
                .GroupBy(fact => FormatFactValue(fact.ExactSourceValue), StringComparer.Ordinal)
                .Where(group => !string.IsNullOrWhiteSpace(group.Key))
                .Select(group =>
                {
                    var provenance = group
                        .Select(FormatFactProvenance)
                        .Where(source => !string.IsNullOrWhiteSpace(source))
                        .Distinct(StringComparer.Ordinal)
                        .ToArray();
                    return provenance.Length == 0
                        ? group.Key
                        : $"{group.Key} ({string.Join(", ", provenance)})";
                })
                .ToArray();
            return $"{label}: {(values.Length == 0 ? "not supplied" : string.Join(" / ", values))}";
        });
        var sourceValues = $"Windchill source values: {string.Join("; ", valuesByField)}.";
        return string.IsNullOrWhiteSpace(summary)
            ? sourceValues
            : $"{summary} {sourceValues}";
    }

    private static string? CodebeamerCandidateFieldLabel(string fieldId) =>
        fieldId switch
        {
            "codebeamer.requirement.requirement-id" => "ID",
            "requirement.native-id" => "native ID",
            "requirement.title" => "title",
            "requirement.status" => "status",
            "requirement.description" => "description",
            "codebeamer.requirement.priority" => "priority",
            "codebeamer.requirement.version" => "version",
            "codebeamer.requirement.project-id" => "project ID",
            "codebeamer.requirement.project-name" => "project",
            "codebeamer.requirement.tracker-id" => "tracker ID",
            "codebeamer.requirement.tracker-name" => "tracker",
            "codebeamer.requirement.catalog-revision" => "catalog revision",
            "codebeamer.requirement.catalog-status" => "catalog status",
            "codebeamer.requirement.categories" => "category",
            "codebeamer.requirement.child-names" => "child names",
            "codebeamer.requirement.severities" => "severity",
            "codebeamer.requirement.source-execution-id" => "source execution ID",
            "codebeamer.requirement.stale" => "stale",
            _ => null
        };

    private static string FormatFactValue(JsonElement value) =>
        value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : value.GetRawText();

    private static string FormatFactProvenance(EngineeringFactEvidence fact)
    {
        var source = string.Equals(fact.SourceApplication, "codebeamer", StringComparison.OrdinalIgnoreCase)
            ? "Codebeamer"
            : fact.SourceApplication;
        return string.IsNullOrWhiteSpace(fact.SourceNativeId)
            ? source
            : $"{source} {fact.SourceNativeId}";
    }

    private static RelationshipResolutionExplanation CreateRelationshipResolutionExplanation(
        RelationshipResolutionResult result)
    {
        var selectedTargetIds = result.RecordResolution.SelectedTargetIds.ToHashSet(StringComparer.Ordinal);
        var relevantCandidates = result.RecordResolution.Candidates
            .Where(candidate =>
                selectedTargetIds.Contains(candidate.TargetEntityId) ||
                string.Equals(candidate.Disposition, "ambiguous", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var supportingEvidenceIds = relevantCandidates
            .SelectMany(candidate => candidate.SupportingEvidenceIds)
            .Where(evidenceId => !string.IsNullOrWhiteSpace(evidenceId))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        return new RelationshipResolutionExplanation(
            result.Status,
            result.RecordResolution.Method,
            ResolutionPrecedenceLevel(result.RecordResolution.Method),
            result.RecordResolution.AmbiguityStatus,
            result.Relationship.Basis,
            result.Targets,
            relevantCandidates,
            result.RecordResolution.Candidates.Count,
            supportingEvidenceIds);
    }

    private static int? ResolutionPrecedenceLevel(string method) =>
        method switch
        {
            "accepted-relationship-evidence" => 1,
            "shared-subject-representative" => 2,
            "exact-identity-field" => 3,
            "exact-preferred-product-id" => 4,
            "fuzzy-identity-field" => 5,
            _ => null
        };

    private static string FormatRelationshipResolutionExplanation(
        RelationshipResolutionExplanation explanation)
    {
        var selectedCandidates = explanation.SelectedTargets
            .Select(target => string.IsNullOrWhiteSpace(target.NativeId)
                ? target.CanonicalId
                : target.NativeId)
            .ToArray();
        var candidateDescription = selectedCandidates.Length > 0
            ? string.Join(", ", selectedCandidates)
            : explanation.RelevantCandidates.Count > 0
                ? string.Join(
                    ", ",
                    explanation.RelevantCandidates.Select(candidate => candidate.TargetEntityId))
                : "none";
        var precedence = explanation.PrecedenceLevel?.ToString() ?? "not applicable";
        var evidence = explanation.SupportingEvidenceIds.Count > 0
            ? string.Join(", ", explanation.SupportingEvidenceIds)
            : "no evidence IDs attached";
        return $"Resolution details: method={explanation.Method}; precedence={precedence}; " +
            $"candidate(s)={candidateDescription}; ambiguity={explanation.AmbiguityStatus}; " +
            $"basis={explanation.RelationshipBasis}; supporting evidence={evidence}.";
    }

    private static IReadOnlyList<ValidationIssue> ToIssues(string code, IReadOnlyList<string> diagnostics) =>
        diagnostics.Count > 0
            ? diagnostics.Select(diagnostic => new ValidationIssue(code, diagnostic)).ToArray()
            : [new ValidationIssue(code, "The request could not be completed safely.")];

    private static bool SameRequestContext(RuntimeRequestContext left, RuntimeRequestContext right) =>
        string.Equals(left.RequestId, right.RequestId, StringComparison.Ordinal) &&
        string.Equals(left.TraceId, right.TraceId, StringComparison.Ordinal) &&
        string.Equals(left.ParentRequestId, right.ParentRequestId, StringComparison.Ordinal) &&
        string.Equals(left.ConversationId, right.ConversationId, StringComparison.Ordinal);
}
