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

    private static readonly Regex ImpactIntent = new(
        @"\b(?:impacts?|impacted|affected|downstream|depends?|dependents?|engineering\s+items)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ConditionalChangeIntent = new(
        @"\bwhat\s+happens\s+if\b.*\bchanges?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    public QuestionInterpretation Interpret(
        ImpactAnswerRequest request,
        RuntimeRequestContext requestContext)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(requestContext);

        var question = request.Question ?? string.Empty;
        var matches = ExplicitIdentifier.Matches(question)
            .Select(match => match.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var explicitIdentifiers = matches
            .Concat(ExplicitWindchillPartNumber.Matches(question)
                .Select(match => match.Groups["identifier"].Value))
            .ToList();
        if (FactFieldNeedResolver.IsWindchillConfigitRelationshipQuestion(question) &&
            FactFieldNeedResolver.ExtractBareNumericPartNumberReference(question) is { } partNumber)
        {
            explicitIdentifiers.Add(partNumber);
        }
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

        var requestedSourceApplications = FactFieldNeedResolver.ResolveApplications(question);
        var interpretation = new QuestionInterpretation(
            hasImpactIntent ? ImpactQuestionType.EngineeringImpact : ImpactQuestionType.InvestigationQuestion,
            question,
            null,
            matches.Length == 1 ? matches[0] : null,
            null,
            clarificationReasons)
        {
            ExplicitIdentifiers = Array.AsReadOnly(distinctExplicitIdentifiers),
            RequestedFactFieldIds = FactFieldNeedResolver.ResolveFieldIds(
                question,
                requestedSourceApplications),
            RequestedSourceApplications = requestedSourceApplications,
            ApplicationContextRequested = FactFieldNeedResolver.RequestsApplicationContext(question)
        };
        return interpretation with
        {
            WorkloadPlan = QuestionWorkloadPlanner.Plan(
                question,
                interpretation,
                FactFieldNeedResolver.Registry)
        };
    }
}
