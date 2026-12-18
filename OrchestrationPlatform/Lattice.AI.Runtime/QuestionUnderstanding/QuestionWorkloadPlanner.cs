using System.Text.RegularExpressions;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.QuestionUnderstanding;

public static class QuestionWorkloadPlanner
{
    private static readonly Regex ApplicationInventoryIntent = new(
        @"\b(?:(?:which|what)\s+(?:source\s+)?(?:applications?|systems?)|application\s+inventory|applications?\s+(?:participated|were\s+involved|contributed))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SourcePassageIntent = new(
        @"\b(?:source\s+(?:evidence|documents?)|documents?|passages?)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SubjectImpactIntent = new(
        @"\b(?:impact(?:ed|s)?|affect(?:ed|s)?|downstream|dependenc(?:y|ies)|what\s+happens\s+if)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExhaustiveIntent = new(
        @"\b(?:summari[sz]e|summary|overview)\b.*\b(?:everything|all|investigation|captured|available)\b|\b(?:everything|all)\b.*\binvestigation\b|\b(?:all|every)\s+(?:available\s+)?(?:sap\s+)?facts?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex OnePerApplicationIntent = new(
        @"\b(?:one|a\s+single|1)\s+(?:(?:concrete\s+)?(?:fact|record|item|example))?(?:\s+and\s+citation)?\s+(?:per\s+(?:source\s+)?(?:application|system)|for\s+each\b)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ConceptAfterRelation = new(
        @"\b(?:about|regarding|concerning)\s+(?<concept>[^?!.]+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExplicitCrossApplicationTopic = new(
        @"(?:\bhow\s+is\s+|\bwhat\s+is\s+|\b)(?<topic>.+?)\s+(?:is\s+)?represented\s+across\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex RelationshipExplanationIntent = new(
        @"\b(?:relationship|relationships|connected|connection|links?|linked|related|represents?|represented|maps?|mapped|corresponds?|corresponding|resolv(?:e|ed|ing|er)|select(?:ed|ion)?|precedence|method)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex WindchillChangeIntent = new(
        @"\b(?:change\s+notices?|change\s+activit(?:y|ies)|engineering\s+changes?|change\s+notice\s+introduced\s+this\s+revision)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapMaterialMovementIntent = new(
        @"\b(?:material\s+movements?|inventory\s+(?:activit(?:y|ies)|movements?)|movement\s+history|movement\s+records?)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapAccountingIntent = new(
        @"\b(?:accounting\s+(?:activit(?:y|ies)|records?|documents?|lines?|impacts?)|financial\s+(?:activit(?:y|ies)|records?|impacts?))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapHistoryIntent = new(
        @"\b(?:historical\s+inventory\s+activity|inventory\s+reconciliation|valuation\s+history|historical\s+impacts?)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly string[] SapHistoryFieldIds =
    [
        "sap.history.accounting-line-count",
        "sap.history.reconstruction-method",
        "sap.history.movement-count",
        "sap.history.net-inventory-value-delta",
        "sap.history.net-quantity-delta",
        "sap.history.quantity-reconciliation",
        "sap.history.quantity-reconstruction",
        "sap.history.value-reconciliation",
        "sap.history.value-reconstruction"
    ];

    public static QuestionWorkloadPlan Plan(
        string question,
        QuestionInterpretation interpretation,
        FactualFieldRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(interpretation);
        ArgumentNullException.ThrowIfNull(registry);

        var followUpOrClarification = interpretation.ClarificationReasons.Count > 0;
        var subjectImpact = interpretation.Type == ImpactQuestionType.EngineeringImpact;
        return BuildPlan(
            question,
            interpretation.RequestedFactFieldIds,
            interpretation.RequestedSourceApplications,
            registry,
            followUpOrClarification,
            subjectImpact,
            interpretation.CandidateEntityId is not null ||
                interpretation.ResolveSubjectRepresentative);
    }

    public static QuestionWorkloadPlan Plan(
        string question,
        ConversationTurnInterpretation interpretation,
        FactualFieldRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(interpretation);
        ArgumentNullException.ThrowIfNull(registry);

        var isFollowUp = interpretation.Type is not (
            ConversationTurnType.NewImpactQuestion or ConversationTurnType.Unsupported);
        var requestedApplications = (interpretation.FilterDelta.RequestedSourceApplications ?? [])
            .Concat(interpretation.FilterDelta.RequestedTargetApplications ?? [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return BuildPlan(
            question,
            interpretation.RequestedFactFieldIds,
            requestedApplications,
            registry,
            isFollowUp || interpretation.ClarificationRequired,
            SubjectImpactIntent.IsMatch(question),
            interpretation.ExplicitIdentifiers.Count == 1 ||
                interpretation.ReferenceCandidateIds.Count == 1);
    }

    private static QuestionWorkloadPlan BuildPlan(
        string question,
        IReadOnlyList<string> requestedFieldIds,
        IReadOnlyList<string> requestedApplications,
        FactualFieldRegistry registry,
        bool followUpOrClarification,
        bool subjectImpact,
        bool hasSubject)
    {
        var applicationInventory = ApplicationInventoryIntent.IsMatch(question);
        var sourcePassage = SourcePassageIntent.IsMatch(question);
        var exhaustive = ExhaustiveIntent.IsMatch(question);
        var isBroadEvidenceQuestion = applicationInventory || sourcePassage || exhaustive;
        var changeIntent = WindchillChangeIntent.IsMatch(question);
        var materialMovementIntent = SapMaterialMovementIntent.IsMatch(question);
        var accountingIntent = SapAccountingIntent.IsMatch(question);
        var historyIntent = SapHistoryIntent.IsMatch(question);
        var retainRelationshipFields =
            FactFieldNeedResolver.IsWindchillCodebeamerRelationshipQuestion(question);
        var supportedCrossApplicationPair =
            FactFieldNeedResolver.IsSupportedCrossApplicationRelationshipPairQuestion(
                question,
                requestedApplications);
        FactualFieldDefinition[] fields = isBroadEvidenceQuestion && !retainRelationshipFields
            ? []
            : (historyIntent ? SapHistoryFieldIds : requestedFieldIds)
                .SelectMany(registry.FindById)
                .GroupBy(field => field.FieldId, StringComparer.Ordinal)
                .Where(group => group.Count() == 1)
                .Select(group => group.Single())
                .ToArray();
        var crossApplicationPairRelationship =
            supportedCrossApplicationPair &&
            !isBroadEvidenceQuestion &&
            !subjectImpact &&
            !followUpOrClarification &&
            fields.All(field => FactFieldNeedResolver.IsCrossApplicationRelationshipIdentityFieldId(field.FieldId));
        var relationshipExplanation =
            crossApplicationPairRelationship ||
            (hasSubject &&
             !isBroadEvidenceQuestion &&
             !subjectImpact &&
             !followUpOrClarification &&
             fields.Length == 0 &&
             requestedApplications.Distinct(StringComparer.OrdinalIgnoreCase).Count() >= 2 &&
             RelationshipExplanationIntent.IsMatch(question));
        var sourcePassageConcepts = SourcePassageIntent.IsMatch(question);
        var capturedTopic = string.Empty;
        var explicitCrossApplicationTopic = !sourcePassageConcepts &&
            !exhaustive &&
            requestedApplications.Count >= 2 &&
            TryExtractExplicitCrossApplicationTopic(question, out capturedTopic);
        var noRequestedFact =
            !isBroadEvidenceQuestion &&
            !subjectImpact &&
            !changeIntent &&
            !historyIntent &&
            !followUpOrClarification &&
            fields.Length == 0 &&
            requestedApplications.Count > 0 &&
            !relationshipExplanation &&
            !explicitCrossApplicationTopic;
        var categories = new List<QuestionWorkloadCategory>();
        if (!crossApplicationPairRelationship &&
            (fields.Length > 0 || changeIntent || materialMovementIntent || accountingIntent || historyIntent))
        {
            categories.Add(QuestionWorkloadCategory.ExactStructuredFact);
        }
        if (applicationInventory)
        {
            categories.Add(QuestionWorkloadCategory.ApplicationInventory);
        }
        if (sourcePassage)
        {
            categories.Add(QuestionWorkloadCategory.SourcePassage);
        }
        if (!accountingIntent &&
            !historyIntent &&
            (subjectImpact || SubjectImpactIntent.IsMatch(question)))
        {
            categories.Add(QuestionWorkloadCategory.SubjectImpact);
        }
        if (exhaustive)
        {
            categories.Add(QuestionWorkloadCategory.ExhaustiveInvestigation);
        }
        if (followUpOrClarification)
        {
            categories.Add(QuestionWorkloadCategory.FollowUpOrClarification);
        }
        if (relationshipExplanation)
        {
            categories.Add(QuestionWorkloadCategory.RelationshipExplanation);
        }
        if (noRequestedFact)
        {
            categories.Add(QuestionWorkloadCategory.NoRequestedFact);
        }

        var sourceApplications = requestedApplications
            .Concat(fields.Select(field => field.SourceApplication))
            .Concat(crossApplicationPairRelationship
                ? new[] { "windchill" }.Concat(
                    FactFieldNeedResolver.GetSupportedCrossApplicationRelationshipApplications(
                        question,
                        requestedApplications))
                : Array.Empty<string>())
            .Where(application => !string.IsNullOrWhiteSpace(application))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var concepts = sourcePassageConcepts
            ? ExtractConcepts(question)
            : explicitCrossApplicationTopic && !string.IsNullOrWhiteSpace(capturedTopic)
                ? [capturedTopic]
                : Array.Empty<string>();
        var temporalFields = fields
            .SelectMany(field => field.TemporalFields)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var planFieldIds = changeIntent || accountingIntent
            ? requestedFieldIds.Distinct(StringComparer.Ordinal).ToArray()
            : fields.Select(field => field.FieldId).ToArray();

        return new QuestionWorkloadPlan(
            Array.AsReadOnly(categories.Distinct().ToArray()),
            Array.AsReadOnly(planFieldIds),
            Array.AsReadOnly(sourceApplications),
            Array.AsReadOnly(concepts),
            Array.AsReadOnly(temporalFields),
            OnePerApplicationIntent.IsMatch(question) && requestedApplications.Count > 0)
        {
            IsExplicitCrossApplicationTopic = explicitCrossApplicationTopic,
            RequiresRelationshipTraversal = relationshipExplanation
        };
    }

    private static string[] ExtractConcepts(string question)
    {
        var match = ConceptAfterRelation.Match(question);
        var concept = match.Success
            ? match.Groups["concept"].Value.Trim()
            : question.Trim().TrimEnd('?', '.', '!');
        return string.IsNullOrWhiteSpace(concept) ? [] : [concept];
    }

    private static bool TryExtractExplicitCrossApplicationTopic(
        string question,
        out string topic)
    {
        var match = ExplicitCrossApplicationTopic.Match(question);
        topic = match.Success
            ? match.Groups["topic"].Value.Trim()
            : string.Empty;
        return !string.IsNullOrWhiteSpace(topic);
    }
}
