using System.Text.RegularExpressions;
using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.QuestionUnderstanding;

/// <summary>Interprets engineering questions within an active investigation.</summary>
public sealed class QuestionInterpreter : IQuestionInterpreter
{
    private static readonly Regex ExplicitIdentifier = new(
        @"(?<![A-Z0-9_-])(?:(?:REQ|R)-\d+|OR:wt\.part\.WTPart:\d+)(?![A-Z0-9_-])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExplicitWindchillPartNumber = new(
        @"\b(?:windchill\s+)?part(?:\s+number)?\s*(?:#\s*)?`?(?<identifier>\d+)`?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExplicitWindchillPartIdentifier = new(
        @"\b(?:windchill\s+)?part(?:\s+(?:id|number|no\.?))?\s*[:#=]?\s*(?<identifier>OR:wt\.part\.WTPart:[A-Z0-9._:-]+(?<![.:_-])|(?=[A-Z0-9._/-]*\d)[A-Z0-9][A-Z0-9._/-]*(?<![./_-]))",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExplicitBareWindchillPartIdentifier = new(
        @"(?<![A-Z0-9._:-])(?<identifier>OR:wt\.part\.WTPart:[A-Z0-9._:-]+(?<![.:_-])|WTPart:\d+)(?![A-Z0-9._:-])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExplicitTypedEntityIdentifier = new(
        @"\b(?:(?<application>windchill|sap|configit|codebeamer)\s+)?(?<entityType>part|material|requirement|work\s+item)\b(?:\s+(?:id|number|no\.?))?\s*[:#=]?\s*(?<identifier>OR:wt\.part\.WTPart:[A-Z0-9._:-]+(?<![.:_-])|(?:REQ|R)-\d+|(?=[A-Z0-9._/-]*\d)[A-Z0-9][A-Z0-9._/-]*(?<![./_-]))",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ImpactIntent = new(
        @"\b(?:impacts?|impacted|affected|downstream|depends?|dependents?|engineering\s+items)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ConditionalChangeIntent = new(
        @"\bwhat\s+happens\s+if\b.*\bchanges?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex WindchillSapRelationshipLookup = new(
        @"\b(?:which|what)\s+(?:sap\s+)?materials?\b.*\b(?:connected|linked|related|associated|mapped)\b.*\bwindchill\b.*\bparts?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex WindchillChangeIntent = new(
        @"\b(?:change\s+notices?|change\s+activit(?:y|ies)|engineering\s+changes?|change\s+notice\s+introduced\s+this\s+revision)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapMaterialMovementIntent = new(
        @"\b(?:material\s+movements?|inventory\s+(?:activit(?:y|ies)|movements?)|movement\s+history|movement\s+records?)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapHistoricalInventoryActivityIntent = new(
        @"\bhistorical\s+inventory\s+activit(?:y|ies)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapAccountingIntent = new(
        @"\b(?:accounting\s+(?:activit(?:y|ies)|records?|documents?|lines?|impacts?)|financial\s+(?:activit(?:y|ies)|records?|impacts?))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex SapEntityInventoryIntent = new(
        @"\b(?:other\s+sap\s+entities?|all\s+(?:sap\s+)?entity\s+types?|records?\s+(?:that\s+)?(?:reference|reference\s+sap)|sap\s+entity\s+types?\s+(?:exist|connected))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly string[] SapMaterialMovementFieldIds =
    [
        "sap.material-movement.material-document",
        "sap.material-movement.movement-type",
        "sap.material-movement.posting-date",
        "sap.material-movement.quantity-delta",
        "sap.material-movement.inventory-value-delta",
        "sap.material-movement.unit",
        "sap.material-movement.currency"
    ];

    private static readonly string[] SapAccountingFieldIds =
    [
        "sap.accounting-document.number",
        "sap.accounting-document.document-type",
        "sap.accounting-document.fiscal-year",
        "sap.accounting-document.ledger",
        "sap.accounting-document.posting-date",
        "sap.accounting-document.related-material-movement",
        "sap.accounting-line.number",
        "sap.accounting-line.business-area",
        "sap.accounting-line.currency",
        "sap.accounting-line.debit-credit-indicator",
        "sap.accounting-line.gl-account",
        "sap.accounting-line.profit-center",
        "sap.accounting-line.quantity",
        "sap.accounting-line.signed-amount",
        "sap.accounting-line.unit",
        "sap.accounting-line.production-order-reference"
    ];

    private static readonly string[] SapInventoryActivityFieldIds =
    [
        "sap.stock.blocked",
        "sap.stock.inventory-value",
        "sap.stock.physical",
        "sap.stock.quality-inspection",
        "sap.stock.restricted-use",
        "sap.stock.returns",
        "sap.stock.in-transfer",
        "sap.stock.unrestricted",
        "sap.stock.valuated-quantity",
        "sap.stock.plant",
        "sap.stock.value",
        "sap.stock.unit",
        "sap.stock.currency"
    ];

    public QuestionInterpretation Interpret(
        ImpactAnswerRequest request,
        RuntimeRequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(requestContext);

        var question = request.Question ?? string.Empty;
        var explicitPartNumbers = ExplicitWindchillPartNumber.Matches(question)
            .Select(match => match.Groups["identifier"].Value)
            .ToArray();
        var configitPartNumberSelectors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (FactFieldNeedResolver.IsWindchillConfigitRelationshipQuestion(question))
        {
            configitPartNumberSelectors.UnionWith(explicitPartNumbers);
            if (FactFieldNeedResolver.ExtractBareNumericPartNumberReference(question) is { } selector)
            {
                configitPartNumberSelectors.Add(selector);
            }
        }
        var matches = ExplicitIdentifier.Matches(question)
            .Select(match => match.Value)
            .Concat(ExplicitWindchillPartIdentifier.Matches(question)
                .Select(match => match.Groups["identifier"].Value))
            .Concat(ExplicitBareWindchillPartIdentifier.Matches(question)
                .Select(match => NormalizeBareWindchillPartIdentifier(match.Groups["identifier"].Value)))
            .Where(identifier => !configitPartNumberSelectors.Contains(identifier))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var explicitIdentifiers = matches.Concat(explicitPartNumbers).ToList();
        explicitIdentifiers.AddRange(configitPartNumberSelectors);
        var distinctExplicitIdentifiers = explicitIdentifiers
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var clarificationReasons = new List<string>();
        if (string.IsNullOrWhiteSpace(request.InvestigationId))
        {
            clarificationReasons.Add("An active investigation is required.");
        }

        var hasImpactIntent = ImpactIntent.IsMatch(question) || ConditionalChangeIntent.IsMatch(question);
        if (hasImpactIntent && matches.Length > 1)
        {
            clarificationReasons.Add("The question contains multiple possible subject identifiers.");
        }

        var requestedSourceApplications = FactFieldNeedResolver.ResolveApplications(question).ToList();
        var resolveSubjectRepresentative = matches.Length == 0 &&
            (WindchillSapRelationshipLookup.IsMatch(question) ||
             WindchillChangeIntent.IsMatch(question));
        if (resolveSubjectRepresentative)
        {
            requestedSourceApplications = requestedSourceApplications
                .Concat(["windchill", "sap"])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        var typedIdentifier = matches.Length == 1
            ? ExplicitTypedEntityIdentifier.Matches(question)
                .Cast<Match>()
                .FirstOrDefault(match => string.Equals(
                    match.Groups["identifier"].Value,
                    matches[0],
                    StringComparison.OrdinalIgnoreCase))
            : null;
        var hasBareWindchillPartIdentifier =
            matches.Length == 1 && ExplicitBareWindchillPartIdentifier.IsMatch(question);
        void AddRequestedApplication(string application)
        {
            if (!requestedSourceApplications.Contains(application, StringComparer.OrdinalIgnoreCase))
            {
                requestedSourceApplications.Add(application);
            }
        }

        var asksForCausality =
            Regex.IsMatch(
                question,
                @"\b(?:prove|proves|caused|cause|causality)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var asksForMaterialMovementDetails =
            SapMaterialMovementIntent.IsMatch(SapHistoricalInventoryActivityIntent.Replace(question, string.Empty)) &&
            !asksForCausality;
        var asksForInventoryActivity = Regex.IsMatch(
            question,
            @"\binventory\s+activit(?:y|ies)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var asksForSapAccounting = SapAccountingIntent.IsMatch(question);
        var asksForSapEntityInventory = SapEntityInventoryIntent.IsMatch(question);
        if (asksForMaterialMovementDetails ||
            asksForInventoryActivity ||
            asksForSapAccounting ||
            asksForSapEntityInventory)
        {
            AddRequestedApplication("sap");
        }

        var requestedFactFieldIds = FactFieldNeedResolver.ResolveFieldIds(
            question,
            requestedSourceApplications).ToList();
        void AddRequestedFields(IEnumerable<string> fieldIds)
        {
            foreach (var fieldId in fieldIds)
            {
                if (!requestedFactFieldIds.Contains(fieldId, StringComparer.Ordinal))
                {
                    requestedFactFieldIds.Add(fieldId);
                }
            }
        }
        if (WindchillChangeIntent.IsMatch(question))
        {
            AddRequestedApplication("windchill");
            AddRequestedFields(asksForCausality
                ? ["windchill.change-notice.number"]
                : [
                    "windchill.change-notice.affected-parts",
                    "windchill.change-notice.description",
                    "windchill.change-notice.number",
                    "windchill.change-notice.status",
                    "windchill.change-task.number"
                ]);
        }
        if (asksForMaterialMovementDetails)
        {
            AddRequestedFields(SapMaterialMovementFieldIds);
        }
        if (asksForInventoryActivity)
        {
            AddRequestedFields(SapInventoryActivityFieldIds);
        }
        if (asksForSapAccounting)
        {
            AddRequestedFields(SapAccountingFieldIds);
        }
        if (asksForSapEntityInventory)
        {
            AddRequestedFields(FactFieldNeedResolver.Registry.Fields
                .Where(field => string.Equals(
                    field.SourceApplication,
                    "sap",
                    StringComparison.OrdinalIgnoreCase))
                .Select(field => field.FieldId)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray());
        }
        if (requestedFactFieldIds.Count == 0 &&
            typedIdentifier is not null &&
            string.Equals(
                typedIdentifier.Groups["application"].Value,
                "windchill",
                StringComparison.OrdinalIgnoreCase) &&
            string.Equals(
                typedIdentifier.Groups["entityType"].Value,
                "part",
                StringComparison.OrdinalIgnoreCase))
        {
            requestedFactFieldIds = FactFieldNeedResolver.ResolveFieldIds(
                question,
                requestedSourceApplications).ToList();
        }
        var interpretation = new QuestionInterpretation(
            hasImpactIntent ? ImpactQuestionType.EngineeringImpact : ImpactQuestionType.InvestigationQuestion,
            question,
            resolveSubjectRepresentative
                ? "Part"
                : typedIdentifier?.Groups["entityType"].Value ??
                    (hasBareWindchillPartIdentifier ? "Part" : null),
            matches.Length == 1 ? matches[0] : null,
            null,
            clarificationReasons)
        {
            ExplicitIdentifiers = Array.AsReadOnly(distinctExplicitIdentifiers),
            CandidateApplication = typedIdentifier?.Groups["application"].Success == true
                ? typedIdentifier.Groups["application"].Value.ToLowerInvariant()
                : resolveSubjectRepresentative || hasBareWindchillPartIdentifier
                    ? "windchill"
                    : null,
            RequestedFactFieldIds = requestedFactFieldIds,
            RequestedSourceApplications = requestedSourceApplications,
            ApplicationContextRequested = FactFieldNeedResolver.RequestsApplicationContext(question),
            ResolveSubjectRepresentative = resolveSubjectRepresentative
        };
        return interpretation with
        {
            WorkloadPlan = QuestionWorkloadPlanner.Plan(
                question,
                interpretation,
                FactFieldNeedResolver.Registry)
        };
    }

    private static string NormalizeBareWindchillPartIdentifier(string identifier)
    {
        const string canonicalPrefix = "OR:wt.part.WTPart:";
        const string shorthandPrefix = "WTPart:";
        if (identifier.StartsWith(shorthandPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return canonicalPrefix + identifier.Substring(shorthandPrefix.Length);
        }

        return identifier.StartsWith(canonicalPrefix, StringComparison.OrdinalIgnoreCase)
            ? canonicalPrefix + identifier.Substring(canonicalPrefix.Length)
            : identifier;
    }
}
