using System.Text.RegularExpressions;
using Lattice.AI.Runtime.Contracts.FactEvidence;

namespace Lattice.AI.Runtime.QuestionUnderstanding;

internal static class FactFieldNeedResolver
{
    private sealed record AliasMatch(
        int Start,
        int Length,
        IReadOnlySet<string> FieldIds,
        IReadOnlySet<string> SourceApplications);

    private static readonly Regex CrossApplicationIntent = new(
        @"\b(?:cross[- ]application|across\s+(?:applications|systems)|product\s*360|other\s+systems|source\s+systems|(?:which|what)\s+(?:source\s+)?(?:applications?|systems?)|(?:summari[sz]e|overview)\b.*\b(?:investigation|captured|everything))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly string[] AdditionalApplications = ["teamcenter"];

    public static FactualFieldRegistry Registry { get; } = FactualFieldRegistry.Load();

    public static IReadOnlyList<string> ResolveFieldIds(
        string question,
        IReadOnlyList<string>? requestedApplications = null) =>
        ResolveFieldIds(question, Registry, requestedApplications);

    public static IReadOnlyList<string> ResolveFieldIds(
        string question,
        FactualFieldRegistry registry,
        IReadOnlyList<string>? requestedApplications = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(registry);

        var applicationFilter = requestedApplications is { Count: > 0 }
            ? new HashSet<string>(requestedApplications, StringComparer.OrdinalIgnoreCase)
            : null;
        var aliases = registry.Fields
            .SelectMany(FieldAliases)
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        var matchesByRange = new Dictionary<
            (int Start, int Length),
            (HashSet<string> FieldIds, HashSet<string> SourceApplications)>();

        foreach (var alias in aliases)
        {
            foreach (Match match in Regex.Matches(
                question,
                $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(alias)}(?![\p{{L}}\p{{N}}])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                var matchingFields = registry.FindByAlias(alias)
                    .Where(field =>
                        applicationFilter is null ||
                        applicationFilter.Contains(field.SourceApplication))
                    .ToArray();
                if (matchingFields.Length == 0) continue;
                if (matchingFields.Any(field => field.FieldId == "sap.stock.plant") &&
                    IsPlantDimensionFilter(question, match))
                {
                    continue;
                }

                var range = (match.Index, match.Length);
                if (!matchesByRange.TryGetValue(range, out var fieldIds))
                {
                    fieldIds = (
                        new HashSet<string>(StringComparer.Ordinal),
                        new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    matchesByRange.Add(range, fieldIds);
                }
                fieldIds.FieldIds.UnionWith(matchingFields.Select(field => field.FieldId));
                fieldIds.SourceApplications.UnionWith(
                    matchingFields.Select(field => field.SourceApplication));
            }
        }

        var matches = matchesByRange
            .Select(entry => new AliasMatch(
                entry.Key.Start,
                entry.Key.Length,
                entry.Value.FieldIds,
                entry.Value.SourceApplications))
            .ToArray();
        var unambiguousFieldContexts = matches
            .Where(match => match.FieldIds.Count == 1)
            .SelectMany(match => match.FieldIds)
            .SelectMany(registry.FindById)
            .ToArray();
        var contextResolvedMatches = matches
            .Select(match =>
            {
                if (match.FieldIds.Count <= 1 || unambiguousFieldContexts.Length == 0)
                {
                    return match;
                }

                var matchingFields = match.FieldIds
                    .SelectMany(registry.FindById)
                    .ToArray();
                var contextualFields = matchingFields
                    .Where(field => unambiguousFieldContexts.Any(context =>
                        string.Equals(
                            context.SourceApplication,
                            field.SourceApplication,
                            StringComparison.OrdinalIgnoreCase) &&
                        context.CanonicalEntityKinds.Any(contextKind =>
                            field.CanonicalEntityKinds.Contains(
                                contextKind,
                                StringComparer.OrdinalIgnoreCase))))
                    .ToArray();
                if (contextualFields.Length == 0 ||
                    contextualFields.Length == matchingFields.Length)
                {
                    return match;
                }

                return match with
                {
                    FieldIds = contextualFields
                        .Select(field => field.FieldId)
                        .ToHashSet(StringComparer.Ordinal),
                    SourceApplications = contextualFields
                        .Select(field => field.SourceApplication)
                        .ToHashSet(StringComparer.OrdinalIgnoreCase)
                };
            })
            .ToArray();
        var mostSpecificMatches = contextResolvedMatches
            .Where(match => !matches.Any(other =>
                other.Length > match.Length &&
                other.Start <= match.Start &&
                other.Start + other.Length >= match.Start + match.Length &&
                (other.FieldIds.Count == 1 || other.SourceApplications.Count == 1)))
            .ToArray();

        if (mostSpecificMatches.Any(match =>
            match.FieldIds.Count > 1 &&
            match.SourceApplications.Count > 1))
        {
            return Array.Empty<string>();
        }

        var resolvedFieldIds = mostSpecificMatches
            .SelectMany(match => match.FieldIds)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (resolvedFieldIds.Length > 1 &&
            mostSpecificMatches.Length > 1 &&
            !Regex.IsMatch(
                question,
                @"(?:,|\band\b)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return Array.Empty<string>();
        }

        return Array.AsReadOnly(resolvedFieldIds);
    }

    public static IReadOnlyList<string> ResolveApplications(string question) =>
        ResolveApplications(question, Registry);

    public static IReadOnlyList<string> ResolveApplications(
        string question,
        FactualFieldRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(registry);

        var applications = registry.Fields
            .Select(field => field.SourceApplication)
            .Concat(AdditionalApplications)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(application => ContainsPhrase(question, application))
            .ToArray();
        return Array.AsReadOnly(applications);
    }

    public static bool RequestsApplicationContext(string question) =>
        RequestsApplicationContext(question, Registry);

    public static bool RequestsApplicationContext(
        string question,
        FactualFieldRegistry registry) =>
        ResolveApplications(question, registry).Count > 0 ||
        CrossApplicationIntent.IsMatch(question);

    private static IEnumerable<string> FieldAliases(FactualFieldDefinition field) =>
        field.Aliases
            .Concat(field.SourceDisplayLabels)
            .Append(field.DisplayLabel);

    private static bool ContainsPhrase(string text, string phrase) =>
        Regex.IsMatch(
            text,
            $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(phrase)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsPlantDimensionFilter(string question, Match plantMatch) =>
        string.Equals(plantMatch.Value, "plant", StringComparison.OrdinalIgnoreCase) &&
        Regex.IsMatch(
            question[..plantMatch.Index],
            @"\bat\s+$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(
            question[(plantMatch.Index + plantMatch.Length)..],
            @"^\s+\S+",
            RegexOptions.CultureInvariant);
}
