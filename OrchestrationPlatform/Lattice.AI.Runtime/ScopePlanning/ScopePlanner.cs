using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.ScopePlanning;

public sealed class ScopePlanner : IScopePlanner
{
    private static readonly FactualFieldRegistry FieldRegistry = FactualFieldRegistry.Load();
    private const int MaximumImpactHops = 3;
    private static readonly IReadOnlySet<ConversationTurnType> ReusableImpactTurns =
        new HashSet<ConversationTurnType>
        {
            ConversationTurnType.FollowUpExpansion,
            ConversationTurnType.FollowUpExplanation,
            ConversationTurnType.ClarificationResponse
        };
    private static readonly IReadOnlyList<string> ReadyDiagnostics = Array.AsReadOnly(
        new[]
        {
            "The Phase 1 impact scope is bounded to a maximum of 3 relationship hops.",
            "Empty relationship-type and source-system filters add no additional narrowing; the planner does not infer either filter.",
            "Empty filters do not authorize access across investigations or sources: the service remains bound to the active investigation, resolved canonical subject, authorization decision, and provenance checks."
        });
    private static readonly IReadOnlyList<string> InvestigationDiagnostics = Array.AsReadOnly(
        new[]
        {
            "The request is scoped to the authorized active investigation and retains its complete returned graph evidence."
        });

    public ScopePlanningResult Plan(
        ConversationTurnInterpretation turn,
        ConversationState? priorState,
        ResolvedEntity subject,
        AuthorizationContext authorization,
        RuntimeRequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(authorization);
        ArgumentNullException.ThrowIfNull(requestContext);

        if (turn.IsAmbiguous ||
            turn.ClarificationRequired ||
            turn.ReferenceCandidateIds.Count != 1)
        {
            return new ScopePlanningResult(
                ScopePlanningDisposition.Clarify,
                null,
                turn.ReasonCodes.Count > 0
                    ? turn.ReasonCodes
                    : ["The follow-up does not identify one validated engineering reference."]);
        }

        if (turn.FilterDelta.RequestedRelationshipTerms is { Count: > 0 } ||
            turn.FilterDelta.MaxHops is not null ||
            turn.FilterDelta.AsOf is not null)
        {
            return new ScopePlanningResult(
                ScopePlanningDisposition.Unsupported,
                null,
                ["Requested relationship-filter semantics are not supported by the current PLM evidence contract."]);
        }

        var sourceApplications = (turn.FilterDelta.RequestedSourceApplications ?? [])
            .Concat(turn.FilterDelta.RequestedTargetApplications ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (sourceApplications.Any(string.IsNullOrWhiteSpace))
        {
            return new ScopePlanningResult(
                ScopePlanningDisposition.Unsupported,
                null,
                ["The requested source-application filter contains an empty value."]);
        }

        var hasSourceApplicationFilter = sourceApplications.Length > 0;
        if (!ReusableImpactTurns.Contains(turn.Type) &&
            !(turn.Type == ConversationTurnType.FollowUpFilter && hasSourceApplicationFilter))
        {
            return new ScopePlanningResult(
                ScopePlanningDisposition.Unsupported,
                null,
                ["This follow-up output dimension is not supported by the current impact evidence contract."]);
        }

        var subjectWasValidated = priorState is not null &&
            (priorState.CurrentValidatedEntityRefs.Any(reference =>
                 string.Equals(reference.CanonicalId, subject.CanonicalId, StringComparison.Ordinal)) ||
             turn.Type == ConversationTurnType.ClarificationResponse &&
             priorState.UnresolvedReference?.CandidateCanonicalIds.Contains(
                 subject.CanonicalId,
                 StringComparer.Ordinal) == true) ||
            turn.ExplicitIdentifiers.Count == 1 &&
            turn.ReferenceCandidateIds.Count == 1;
        if (!subjectWasValidated)
        {
            return new ScopePlanningResult(
                ScopePlanningDisposition.Clarify,
                null,
                ["The resolved follow-up subject is not present in the immediately preceding structured conversation state."]);
        }

        return CreateReadyPlan(
            subject,
            ReadyDiagnostics,
            turn.WorkloadPlan?.SourceApplications ?? sourceApplications,
            turn.ExplicitIdentifiers,
            hasSourceApplicationFilter ? "source-application-context" : "impact-source-evidence",
            turn.WorkloadPlan?.FieldIds ?? turn.RequestedFactFieldIds,
            turn.ApplicationContextRequested ||
                turn.WorkloadPlan?.Categories.Contains(
                    QuestionWorkloadCategory.ApplicationInventory) == true ||
                hasSourceApplicationFilter,
                requestFactEvidence: false,
                originalQuestion: turn.OriginalQuestion,
                workloadPlan: turn.WorkloadPlan);
    }

    public ScopePlanningResult Plan(
        QuestionInterpretation interpretation,
        ResolvedEntity? subject,
        AuthorizationScope authorization,
        RuntimeRequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(interpretation);
        ArgumentNullException.ThrowIfNull(authorization);
        ArgumentNullException.ThrowIfNull(requestContext);

        if (interpretation.Type is not (ImpactQuestionType.EngineeringImpact or ImpactQuestionType.InvestigationQuestion) ||
            interpretation.ClarificationReasons.Count > 0)
        {
            return new ScopePlanningResult(
                ScopePlanningDisposition.Clarify,
                null,
                interpretation.ClarificationReasons);
        }

        var workload = interpretation.WorkloadPlan;
        var workloadCategories = workload?.Categories ?? [];
        var broadImpactWithExactFact =
            workloadCategories.Contains(QuestionWorkloadCategory.SubjectImpact) &&
            workloadCategories.Contains(QuestionWorkloadCategory.ExactStructuredFact);
        var exactFactOnly = workload?.IsExactStructuredFactOnly == true &&
            workload.FieldIds.Any(fieldId => FieldRegistry.FindById(fieldId).Count == 1);
        var exactIdentifiers = interpretation.ExplicitIdentifiers
            .Append(interpretation.CandidateEntityId ?? string.Empty)
            .Where(identifier => !string.IsNullOrWhiteSpace(identifier))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var relationshipOnly =
            workload is
                { Categories.Count: 1, FieldIds.Count: 0, SourceApplications.Count: 2 } &&
            workloadCategories.Contains(QuestionWorkloadCategory.RelationshipExplanation) &&
            workload.SourceApplications.Contains("Windchill", StringComparer.OrdinalIgnoreCase) &&
            workload.SourceApplications.Contains("SAP", StringComparer.OrdinalIgnoreCase);
        return CreateReadyPlan(
            subject,
            subject is null ? InvestigationDiagnostics : ReadyDiagnostics,
            workload?.SourceApplications ?? interpretation.RequestedSourceApplications,
            exactIdentifiers,
            "impact-source-evidence",
            broadImpactWithExactFact
                ? []
                : workload?.FieldIds ?? interpretation.RequestedFactFieldIds,
            !relationshipOnly &&
                (interpretation.ApplicationContextRequested ||
                 workloadCategories.Contains(QuestionWorkloadCategory.ApplicationInventory)),
            requestFactEvidence: interpretation.Type == ImpactQuestionType.InvestigationQuestion &&
                !workloadCategories.Contains(QuestionWorkloadCategory.NoRequestedFact) ||
                workloadCategories.Contains(QuestionWorkloadCategory.SourcePassage) ||
                workloadCategories.Contains(QuestionWorkloadCategory.ApplicationInventory) ||
                workloadCategories.Contains(QuestionWorkloadCategory.ExhaustiveInvestigation) ||
                workloadCategories.Contains(QuestionWorkloadCategory.RelationshipExplanation) ||
                broadImpactWithExactFact,
            requestSourceEvidence: !exactFactOnly && !relationshipOnly,
            originalQuestion: interpretation.OriginalQuestion,
            workloadPlan: workload,
            requestedFactSourceApplications: broadImpactWithExactFact
                ? Array.Empty<string>()
                : null);
    }

    private static ScopePlanningResult CreateReadyPlan(
        ResolvedEntity? subject,
        IReadOnlyList<string> diagnostics,
        IReadOnlyList<string>? requestedSourceApplications,
        IReadOnlyList<string>? exactIdentifiers,
        string reasonCode,
        IReadOnlyList<string>? requestedFactFieldIds = null,
        bool requestApplicationContext = false,
        bool requestFactEvidence = false,
        bool requestSourceEvidence = true,
        string? originalQuestion = null,
        QuestionWorkloadPlan? workloadPlan = null,
        IReadOnlyList<string>? requestedFactSourceApplications = null)
    {
        var sourceApplications = requestedSourceApplications is null
            ? []
            : requestedSourceApplications
                .Select(application => application.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        var exactIds = exactIdentifiers is null
            ? []
            : exactIdentifiers
                .Where(identifier => !string.IsNullOrWhiteSpace(identifier))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        var factSourceApplications = requestedFactSourceApplications is not null
            ? requestedFactSourceApplications
                .Select(application => application.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray()
            : sourceApplications.Length > 0
                ? sourceApplications
                : FieldIdsSourceApplications(requestedFactFieldIds);
        var linkedEntityIds = subject is null
            ? Array.Empty<string>()
            : new[] { subject.CanonicalId };
        var sourceEvidencePlan = !requestSourceEvidence
            ? null
            : new SourceEvidencePlan(
                true,
                Array.AsReadOnly(linkedEntityIds),
                Array.AsReadOnly(sourceApplications),
                Array.AsReadOnly(exactIds),
                reasonCode)
            {
                OriginalQuestion = originalQuestion,
                QuestionWorkloadPlan = workloadPlan
            };
        var fieldIds = requestedFactFieldIds is null
            ? []
            : requestedFactFieldIds
                .Where(fieldId => !string.IsNullOrWhiteSpace(fieldId))
                .Distinct(StringComparer.Ordinal)
                .Where(fieldId => FieldRegistry.FindById(fieldId).Count == 1)
                .ToArray();
        var factEvidencePlan = fieldIds.Length == 0 && !requestFactEvidence
            ? null
            : new FactEvidencePlan(
                true,
                Array.AsReadOnly(linkedEntityIds),
                Array.AsReadOnly(factSourceApplications),
                Array.AsReadOnly(fieldIds),
                Array.AsReadOnly(exactIds),
                "resolvable-structured-field-need");
        var applicationContextPlan = requestApplicationContext
            ? new ApplicationContextPlan(
                true,
                Array.AsReadOnly(linkedEntityIds),
                Array.AsReadOnly(sourceApplications),
                "explicit-source-application-or-cross-application-intent")
            : null;

        return new ScopePlanningResult(
            ScopePlanningDisposition.Ready,
            new ImpactScope(
                new HashSet<string>(StringComparer.Ordinal),
                subject is null ? null : MaximumImpactHops,
                new HashSet<string>(StringComparer.Ordinal),
                null),
            diagnostics,
            sourceEvidencePlan,
            factEvidencePlan,
            requestApplicationContext || subject is null && requestSourceEvidence
                ? applicationContextPlan ?? new ApplicationContextPlan(
                true,
                Array.AsReadOnly(linkedEntityIds),
                Array.AsReadOnly(sourceApplications),
                "investigation-wide-application-coverage")
                : applicationContextPlan)
        {
            WorkloadPlan = workloadPlan
        };
    }

    private static string[] FieldIdsSourceApplications(IReadOnlyList<string>? fieldIds)
    {
        if (fieldIds is null) return [];
        return fieldIds
            .SelectMany(fieldId => FieldRegistry.FindById(fieldId))
            .Select(field => field.SourceApplication)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
