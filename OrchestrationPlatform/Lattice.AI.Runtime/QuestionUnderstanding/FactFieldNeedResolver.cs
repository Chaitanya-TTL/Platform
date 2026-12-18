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

    private static readonly Regex CrossApplicationRelationshipIntent = new(
        @"\b(?:map(?:ped|ping)?|link(?:ed)?|connect(?:ed|ing)?|connection|associate(?:d|s)?|match(?:es|ed|ing)?|relationship|relat(?:ed|ion)|share(?:d)?|prove|caus(?:e|ed|es|ality)|compar(?:e|ed|ison))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex CrossApplicationPairRelationshipIntent = new(
        @"\b(?:link(?:s|ed|ing)?|connect(?:s|ed|ing)?|connection|relationship|relationships|related|relation)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex ExplicitWindchillSapMaterialRelationship = new(
        @"\bSAP\s+materials?\b.{0,100}\b(?:connected|linked|related|associated)\b.{0,100}\bWindchill\s+parts?\b|\bWindchill\s+parts?\b.{0,100}\b(?:connected|linked|related|associated)\b.{0,100}\bSAP\s+materials?\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex ExplicitTargetRootedWindchillConfigitRelationship = new(
        @"\bFor\s+Configit\s+Work\s+Items?\b.*\b(?:which\s+)?Windchill\s+Parts?\b.*\blinked\s+to\s+it\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline);

    private static readonly Regex NumericPartNumberReference = new(
        @"\bfor\s+`?(?<identifier>\d{6,})`?(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex WindchillPartNumberAnchor = new(
        @"\bparts?\s+(?:number\s+)?`?\d{6,}`?(?!\d)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex WindchillNativeIdAnchor = new(
        @"\bOR:wt\.part\.WTPart:\d+\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex PartRequirementAssignmentIntent = new(
        @"\b(?:link(?:ed|s|ing)?|map(?:ped|s|ping)?|connect(?:ed|s|ing|ion)?|assign(?:ed|ment|ments)?|attribut(?:e|ed|able|ion)|belong(?:s|ed)?|correspond(?:s|ed|ence)?|relationship\s+(?:between|for|from|to|proven|established|exists)|relation\s+(?:between|for|from|to|proven|established|exists))\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex NegatedRelationshipEvidenceIntent = new(
        @"\b(?:does\s+not|do\s+not|doesn't|don't|is\s+not|isn't|are\s+not|aren't)\s+(?:prove|establish|demonstrate|confirm|show|verify|support)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex ExplicitRelationshipCaveatRequest = new(
        @"\b(?:explain|state|note|clarify)\b.{0,160}\bvalues?\s+from\s+different\s+systems\b.{0,40}\bdo\s+not\s+by\s+themselves\s+(?:prove|establish|demonstrate|confirm)\s+(?:a\s+)?relationship\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly string[] WindchillCodebeamerDefaultFieldIds =
    [
        "windchill.part.identity",
        "codebeamer.requirement.requirement-id",
        "requirement.native-id",
        "requirement.title"
    ];

    private static readonly string[] WindchillConfigitDefaultFieldIds =
    [
        "windchill.part.identity"
    ];

    private static readonly string[] AdditionalApplications = ["teamcenter"];
    private static readonly HashSet<string> GenericWindchillFieldAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "id",
            "identifier",
            "part",
            "name",
            "number",
            "version",
            "state",
            "status",
            "type",
            "value"
        };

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
        var windchillCodebeamerRelationship =
            IsWindchillCodebeamerRelationshipQuestion(question);
        var windchillConfigitRelationship =
            IsWindchillConfigitRelationshipQuestion(question);
        var windchillSapRelationship =
            applicationFilter?.Contains("windchill") == true &&
            applicationFilter.Contains("sap");
        var singleApplicationWindchillRequest =
            applicationFilter is { Count: 1 } &&
            applicationFilter.Contains("windchill");
        var codebeamerCandidateUriScope =
            IsCodebeamerCandidateUriScopeQuestion(question);
        var windchillAllApplicationRequest =
            IsWindchillAllApplicationRequest(question, requestedApplications);
        var explicitCrossApplicationRelationship =
            windchillAllApplicationRequest ||
            windchillCodebeamerRelationship ||
            windchillConfigitRelationship ||
            applicationFilter is { Count: >= 2 } &&
            CrossApplicationRelationshipIntent.IsMatch(question);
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
                CreateFieldAliasPattern(alias),
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                var matchingFields = registry.FindByAlias(alias)
                    .Where(field => !IsUnqualifiedConfigitSourceAlias(alias, field))
                    .Where(field =>
                        !string.Equals(
                            field.FieldId,
                            "sap.material.material-number",
                            StringComparison.Ordinal) ||
                        RequestsSapMaterialIdentity(question))
                    .Where(field =>
                        windchillAllApplicationRequest
                            ? applicationFilter!.Contains(field.SourceApplication) &&
                              (!string.Equals(
                                   field.SourceApplication,
                                   "windchill",
                                   StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(
                                   field.FieldId,
                                   "windchill.part.identity",
                                   StringComparison.Ordinal) ||
                               IsExplicitWindchillFieldRequest(question, match, alias, field))
                            : windchillCodebeamerRelationship
                            ? IsExplicitWindchillFieldRequest(question, match, alias, field) ||
                              string.Equals(
                                  field.SourceApplication,
                                  "codebeamer",
                                  StringComparison.OrdinalIgnoreCase) &&
                              field.CanonicalEntityKinds.Contains(
                                  "requirement",
                                  StringComparer.OrdinalIgnoreCase)
                            : windchillConfigitRelationship
                                ? IsExplicitWindchillFieldRequest(question, match, alias, field) ||
                                  string.Equals(
                                      field.SourceApplication,
                                      "configit",
                                      StringComparison.OrdinalIgnoreCase)
                            : windchillSapRelationship
                                ? !string.Equals(
                                      field.SourceApplication,
                                      "windchill",
                                      StringComparison.OrdinalIgnoreCase) ||
                                  IsExplicitWindchillFieldRequest(question, match, alias, field)
                            : applicationFilter is null ||
                              applicationFilter.Contains(field.SourceApplication) &&
                              (!singleApplicationWindchillRequest ||
                               !string.Equals(
                                   field.SourceApplication,
                                   "windchill",
                                   StringComparison.OrdinalIgnoreCase) ||
                               HasExplicitFieldRequestIntent(question, match)) &&
                              (!codebeamerCandidateUriScope ||
                               !string.Equals(
                                   field.FieldId,
                                   "windchill.part.value",
                                   StringComparison.Ordinal) ||
                               HasExplicitFieldRequestIntent(question, match)))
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

        if (!explicitCrossApplicationRelationship &&
            mostSpecificMatches.Any(match =>
            match.FieldIds.Count > 1 &&
            match.SourceApplications.Count > 1))
        {
            return Array.Empty<string>();
        }

        var resolvedFieldIds = mostSpecificMatches
            .SelectMany(match => match.FieldIds)
            .Concat(ResolveRelationshipEntityFieldIds(
                question,
                applicationFilter,
                explicitCrossApplicationRelationship))
            .Concat(ResolveCodebeamerProjectTrackerFieldIds(
                question,
                applicationFilter))
            .Concat(ResolveCodebeamerCompleteCandidateFieldIds(
                question,
                registry,
                applicationFilter))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (applicationFilter?.Contains("windchill") == true &&
            applicationFilter.Contains("sap") &&
            ContainsPhrase(question, "preferredProductId"))
        {
            resolvedFieldIds = resolvedFieldIds
                .Concat([
                    "windchill.part.preferred-product-id",
                    "sap.material.preferred-product-id"
                ])
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        if (windchillAllApplicationRequest)
        {
            resolvedFieldIds = resolvedFieldIds
                .Append("windchill.part.identity")
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        resolvedFieldIds = resolvedFieldIds
            .Concat(ResolveCodebeamerRequirementCandidateIdentityFieldIds(
                question,
                resolvedFieldIds,
                applicationFilter))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var hasExplicitConfigitDescriptionField = registry.Fields
            .Where(field =>
                string.Equals(
                    field.SourceApplication,
                    "configit",
                    StringComparison.OrdinalIgnoreCase) &&
                field.FieldId.EndsWith(".description", StringComparison.Ordinal))
            .SelectMany(FieldAliases)
            .Where(alias => !string.Equals(alias, "description", StringComparison.OrdinalIgnoreCase))
            .Any(alias => ContainsFieldAlias(question, alias));
        if (!windchillAllApplicationRequest &&
            windchillConfigitRelationship &&
            ContainsFieldAlias(question, "description") &&
            !hasExplicitConfigitDescriptionField)
        {
            var requestedConfigitKinds = registry.Fields
                .Where(field =>
                    string.Equals(
                        field.SourceApplication,
                        "configit",
                        StringComparison.OrdinalIgnoreCase) &&
                    resolvedFieldIds.Contains(field.FieldId, StringComparer.Ordinal))
                .SelectMany(field => field.CanonicalEntityKinds)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            resolvedFieldIds = resolvedFieldIds
                .Concat(registry.Fields
                    .Where(field =>
                        string.Equals(
                            field.SourceApplication,
                            "configit",
                            StringComparison.OrdinalIgnoreCase) &&
                        field.FieldId.EndsWith(".description", StringComparison.Ordinal) &&
                        (requestedConfigitKinds.Count == 0 ||
                         field.CanonicalEntityKinds.Any(requestedConfigitKinds.Contains)))
                    .Select(field => field.FieldId))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        if (!windchillAllApplicationRequest &&
            windchillConfigitRelationship &&
            RequestsConfigitWorkItemStatusAndId(question))
        {
            resolvedFieldIds = resolvedFieldIds
                .Concat([
                    "configit.work-item.status",
                    "configit.work-item.native-id"
                ])
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        if (!windchillAllApplicationRequest &&
            windchillConfigitRelationship &&
            RequestsConfigitWorkItemStatusAndId(question) &&
            !Regex.IsMatch(
                question,
                @"\b(?:enabled|on/off)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            resolvedFieldIds = resolvedFieldIds
                .Where(fieldId => !string.Equals(
                    fieldId,
                    "configit.rule.enabled",
                    StringComparison.Ordinal))
                .ToArray();
        }
        if (!windchillAllApplicationRequest &&
            windchillConfigitRelationship &&
            ContainsPhrase(question, "enabled status") &&
            !Regex.IsMatch(
                question,
                @"\bwork[\s-]*item\s+status\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            resolvedFieldIds = resolvedFieldIds
                .Where(fieldId => !string.Equals(
                    fieldId,
                    "configit.work-item.status",
                    StringComparison.Ordinal))
                .ToArray();
        }
        if (!windchillAllApplicationRequest &&
            windchillCodebeamerRelationship)
        {
            resolvedFieldIds = resolvedFieldIds
                .Concat(WindchillCodebeamerDefaultFieldIds)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        if (!windchillAllApplicationRequest &&
            windchillConfigitRelationship)
        {
            var requestedConfigitKinds = registry.Fields
                .Where(field =>
                    string.Equals(
                        field.SourceApplication,
                        "configit",
                        StringComparison.OrdinalIgnoreCase) &&
                    resolvedFieldIds.Contains(field.FieldId, StringComparer.Ordinal))
                .SelectMany(field => field.CanonicalEntityKinds)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var configitIdentityFieldIds = registry.Fields
                .Where(field =>
                    string.Equals(
                        field.SourceApplication,
                        "configit",
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(field.FactRole, "entity-identity", StringComparison.OrdinalIgnoreCase) &&
                    field.CanonicalEntityKinds.Any(requestedConfigitKinds.Contains))
                .Select(field => field.FieldId);
            resolvedFieldIds = resolvedFieldIds
                .Concat(WindchillConfigitDefaultFieldIds)
                .Concat(configitIdentityFieldIds)
                .Concat(IsExplicitTargetRootedWindchillConfigitRelationship(question)
                    ? ["configit.work-item.native-id"]
                    : [])
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        if (IsSupportedCrossApplicationRelationshipPairQuestion(question, requestedApplications) &&
            resolvedFieldIds.All(IsCrossApplicationRelationshipIdentityFieldId))
        {
            resolvedFieldIds = resolvedFieldIds
                .Concat(GetSupportedCrossApplicationRelationshipIdentityFieldIds(question, requestedApplications))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }
        if (!explicitCrossApplicationRelationship &&
            resolvedFieldIds.Length > 1 &&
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
        return ResolveApplications(question, registry, null);
    }

    public static IReadOnlyList<string> ResolveApplications(
        string question,
        FactualFieldRegistry registry,
        IReadOnlyList<string>? requestedApplications)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(registry);

        var applications = registry.Fields
            .Select(field => field.SourceApplication)
            .Concat(AdditionalApplications)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(application => ContainsPhrase(question, application))
            .ToList();
        if (WindchillNativeIdAnchor.IsMatch(question) &&
            ResolveFieldIds(question, registry).Any(fieldId =>
                fieldId.StartsWith("sap.stock.", StringComparison.Ordinal)))
        {
            if (!applications.Contains("windchill", StringComparer.OrdinalIgnoreCase))
            {
                applications.Add("windchill");
            }

            if (!applications.Contains("sap", StringComparer.OrdinalIgnoreCase))
            {
                applications.Add("sap");
            }
        }
        if (IsWindchillCodebeamerRelationshipQuestion(question))
        {
            if (!applications.Contains("windchill", StringComparer.OrdinalIgnoreCase))
                applications.Add("windchill");
            if (!applications.Contains("codebeamer", StringComparer.OrdinalIgnoreCase))
                applications.Add("codebeamer");
        }
        if (IsWindchillConfigitRelationshipQuestion(question))
        {
            if (!applications.Contains("windchill", StringComparer.OrdinalIgnoreCase))
                applications.Add("windchill");
            if (!applications.Contains("configit", StringComparer.OrdinalIgnoreCase))
                applications.Add("configit");
        }
        if (IsSupportedCrossApplicationRelationshipPairQuestion(question, requestedApplications))
        {
            if (!applications.Contains("windchill", StringComparer.OrdinalIgnoreCase))
                applications.Add("windchill");
            foreach (var application in GetSupportedCrossApplicationRelationshipApplications(question, requestedApplications))
            {
                if (!applications.Contains(application, StringComparer.OrdinalIgnoreCase))
                    applications.Add(application);
            }
        }
        return Array.AsReadOnly(applications.ToArray());
    }

    internal static bool IsSupportedCrossApplicationRelationshipPairQuestion(string question)
    {
        return IsSupportedCrossApplicationRelationshipPairQuestion(question, null);
    }

    internal static bool IsSupportedCrossApplicationRelationshipPairQuestion(
        string question,
        IReadOnlyList<string>? requestedApplications)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!CrossApplicationPairRelationshipIntent.IsMatch(question) ||
            ContainsPhrase(question, "teamcenter") ||
            Regex.IsMatch(
                question,
                @"\b(?:compare|compared|comparison|cause|causes|caused|prove|proves|proved|share|shared|sharing)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            return false;
        }

        var applications = GetSupportedCrossApplicationRelationshipApplications(
            question,
            requestedApplications);
        return applications.Count == 2;
    }

    internal static IReadOnlyList<string> GetSupportedCrossApplicationRelationshipApplications(string question)
    {
        return GetSupportedCrossApplicationRelationshipApplications(question, null);
    }

    internal static IReadOnlyList<string> GetSupportedCrossApplicationRelationshipApplications(
        string question,
        IReadOnlyList<string>? requestedApplications)
    {
        ArgumentNullException.ThrowIfNull(question);
        var applications = new List<string>();
        var mentionsConfigit = ContainsPhrase(question, "configit") ||
            requestedApplications?.Contains("configit", StringComparer.OrdinalIgnoreCase) == true;
        var mentionsSap = ContainsPhrase(question, "sap") ||
            requestedApplications?.Contains("sap", StringComparer.OrdinalIgnoreCase) == true;
        var mentionsCodebeamer = ContainsPhrase(question, "codebeamer") ||
            requestedApplications?.Contains("codebeamer", StringComparer.OrdinalIgnoreCase) == true;
        if (mentionsConfigit)
            applications.Add("configit");
        if (mentionsSap)
            applications.Add("sap");
        if (mentionsCodebeamer)
            applications.Add("codebeamer");
        if (requestedApplications?.Any(application =>
                !applications.Contains(application, StringComparer.OrdinalIgnoreCase) &&
                !string.Equals(application, "windchill", StringComparison.OrdinalIgnoreCase)) == true)
        {
            return Array.Empty<string>();
        }
        return applications.ToArray();
    }

    internal static IReadOnlyList<string> GetSupportedCrossApplicationRelationshipIdentityFieldIds(string question)
    {
        return GetSupportedCrossApplicationRelationshipIdentityFieldIds(question, null);
    }

    internal static IReadOnlyList<string> GetSupportedCrossApplicationRelationshipIdentityFieldIds(
        string question,
        IReadOnlyList<string>? requestedApplications)
    {
        ArgumentNullException.ThrowIfNull(question);
        var applications = GetSupportedCrossApplicationRelationshipApplications(question, requestedApplications)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fieldIds = new List<string> { "windchill.part.identity" };
        if (applications.Contains("sap"))
            fieldIds.Add("sap.material.material-number");
        if (applications.Contains("configit"))
            fieldIds.Add("configit.work-item.native-id");
        if (applications.Contains("codebeamer"))
        {
            fieldIds.Add("codebeamer.requirement.requirement-id");
            fieldIds.Add("requirement.native-id");
        }
        return fieldIds.ToArray();
    }

    internal static bool IsCrossApplicationRelationshipIdentityFieldId(string fieldId)
    {
        return string.Equals(fieldId, "windchill.part.identity", StringComparison.Ordinal) ||
               string.Equals(fieldId, "sap.material.material-number", StringComparison.Ordinal) ||
               string.Equals(fieldId, "configit.work-item.native-id", StringComparison.Ordinal) ||
               string.Equals(fieldId, "configit.work-item.identity", StringComparison.Ordinal) ||
               string.Equals(fieldId, "codebeamer.requirement.requirement-id", StringComparison.Ordinal) ||
               string.Equals(fieldId, "requirement.native-id", StringComparison.Ordinal);
    }

    internal static bool IsWindchillAllApplicationRequest(
        string question,
        IReadOnlyList<string>? requestedApplications)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (requestedApplications is null ||
            !new[] { "windchill", "codebeamer", "configit", "sap" }.All(application =>
                requestedApplications.Contains(application, StringComparer.OrdinalIgnoreCase)))
        {
            return false;
        }

        return WindchillPartNumberAnchor.IsMatch(question) ||
               NumericPartNumberReference.IsMatch(question) ||
               WindchillNativeIdAnchor.IsMatch(question);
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

    private static bool IsUnqualifiedConfigitSourceAlias(
        string alias,
        FactualFieldDefinition field) =>
        string.Equals(field.SourceApplication, "configit", StringComparison.OrdinalIgnoreCase) &&
        (string.Equals(alias, "code", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(alias, "value", StringComparison.OrdinalIgnoreCase) &&
         string.Equals(field.FieldId, "configit.product-detail.value", StringComparison.Ordinal));

    private static bool RequestsConfigitWorkItemStatusAndId(string question) =>
        Regex.IsMatch(
            question,
            @"\bwork[\s-]*items?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(
            question,
            @"\bstatus(?:es)?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(
            question,
            @"\b(?:native\s+)?ids?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsExplicitWindchillFieldRequest(
        string question,
        Match match,
        string matchedAlias,
        FactualFieldDefinition field)
    {
        if (string.Equals(
                field.FieldId,
                "windchill.part.number",
                StringComparison.Ordinal) &&
            Regex.IsMatch(
                question[(match.Index + match.Length)..],
                @"^\s+`?\d+`?(?!\d)",
                RegexOptions.CultureInvariant) &&
            !HasExplicitFieldRequestIntent(question, match))
        {
            return false;
        }

        if (!string.Equals(field.SourceApplication, "windchill", StringComparison.OrdinalIgnoreCase) ||
            !field.CanonicalEntityKinds.Contains("part", StringComparer.OrdinalIgnoreCase) ||
            !Regex.IsMatch(
                question,
                @"\b(?:Windchill\s+)?parts?\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            GenericWindchillFieldAliases.Contains(matchedAlias) ||
            !field.Aliases
                .Concat(field.SourceDisplayLabels)
                .Append(field.DisplayLabel)
                .Any(alias => string.Equals(alias, matchedAlias, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var precedingText = question[..match.Index];
        var precedingApplications = Regex.Matches(
            precedingText,
            @"\b(?:Windchill|SAP|Codebeamer|Configit)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (precedingApplications.Count > 0 &&
            string.Equals(
                precedingApplications[precedingApplications.Count - 1].Value,
                "Windchill",
                StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        if (precedingApplications.Count > 0)
        {
            return false;
        }

        var clauseStart = precedingText.LastIndexOfAny(['.', '!', '?', ';']) + 1;
        var clauseEnd = question.IndexOfAny(['.', '!', '?', ';'], match.Index + match.Length);
        if (clauseEnd < 0)
        {
            clauseEnd = question.Length;
        }

        var clause = question[clauseStart..clauseEnd];
        var aliasStart = match.Index - clauseStart;
        var aliasEnd = aliasStart + match.Length;
        var partScopedAfterAttribute = Regex.IsMatch(
            clause[aliasEnd..],
            @"\bfor\s+(?:(?:the|this|that)\s+)?(?:Windchill\s+)?parts?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var precedingClause = clause[..aliasStart];
        var partMatches = Regex.Matches(
            precedingClause,
            @"\bparts?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var requirementMatches = Regex.Matches(
            precedingClause,
            @"\brequirements?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var nearestPartDistance = NearestMentionDistance(partMatches, aliasStart, aliasStart);
        var nearestRequirementDistance = NearestMentionDistance(requirementMatches, aliasStart, aliasStart);

        return Regex.IsMatch(
                   matchedAlias,
                   @"\bparts?\b",
                   RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
               partScopedAfterAttribute ||
               nearestPartDistance < nearestRequirementDistance;
    }

    private static bool HasExplicitFieldRequestIntent(string question, Match match)
    {
        var clauseStart = question[..match.Index].LastIndexOfAny(['.', '!', '?', ';']) + 1;
        var clauseEnd = question.IndexOfAny(['.', '!', '?', ';'], match.Index + match.Length);
        if (clauseEnd < 0)
        {
            clauseEnd = question.Length;
        }

        var clause = question[clauseStart..clauseEnd];
        var aliasStart = match.Index - clauseStart;
        var aliasEnd = aliasStart + match.Length;
        var precedingText = clause[..aliasStart];
        if (precedingText.Length > 64)
        {
            precedingText = precedingText[^64..];
        }

        var followingText = clause[aliasEnd..];
        if (followingText.Length > 40)
        {
            followingText = followingText[..40];
        }

        return Regex.IsMatch(
                  precedingText,
                  @"\bwhat\s+(?:is|are|was|were)\s+(?:(?:the|a|an)\s+)?$|\b(?:which|show|give|report|retrieve|list|compare|state|provide|identify|display|find|has|have)\b[^.!?;]*$",
                  RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
               Regex.IsMatch(
                  followingText,
                  @"^\s*(?:[-–]\s*)?(?:values?|fields?|attributes?|flag|version|revision|composition)\b",
                  RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static int NearestMentionDistance(MatchCollection matches, int start, int end)
    {
        var nearestDistance = int.MaxValue;
        foreach (Match candidate in matches)
        {
            var candidateEnd = candidate.Index + candidate.Length;
            var distance = candidateEnd < start
                ? start - candidateEnd
                : candidate.Index > end
                    ? candidate.Index - end
                    : 0;
            nearestDistance = Math.Min(nearestDistance, distance);
        }

        return nearestDistance;
    }

    private static IEnumerable<string> ResolveRelationshipEntityFieldIds(
        string question,
        IReadOnlySet<string>? applicationFilter,
        bool explicitCrossApplicationRelationship)
    {
        if (!explicitCrossApplicationRelationship || applicationFilter is null)
        {
            yield break;
        }

        var includesWindchillPartIdentifier = Regex.IsMatch(
            question,
            @"\bOR:wt\.part\.WTPart:\d+\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (((applicationFilter.Contains("windchill") &&
              ContainsPhrase(question, "Windchill Part")) ||
             includesWindchillPartIdentifier) &&
            RequestsWindchillRelationshipIdentity(question))
        {
            yield return "windchill.part.identity";
        }

        if (applicationFilter.Contains("sap") &&
            (RequestsSapMaterialIdentity(question) ||
             RequestsConnectedSapStockIdentity(question)))
        {
            yield return "sap.material.material-number";
        }
    }

    private static bool RequestsSapMaterialIdentity(string question) =>
        Regex.IsMatch(
            question,
            @"\bSAP\s+material\s+(?:number|ID|identifier)\b|\b(?:what|which)\s+(?:is\s+)?(?:the\s+)?SAP\s+material\b.{0,80}\b(?:mapped|matches?)\b|\bSAP\s+material\b.{0,80}\bmapped\b|\bSAP\s+material\b.{0,24}\b(?=[A-Z0-9._/-]*\d)[A-Z0-9][A-Z0-9._/-]*\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool RequestsWindchillRelationshipIdentity(string question) =>
        RequestsSapMaterialIdentity(question) ||
        RequestsConnectedSapStockIdentity(question) ||
        Regex.IsMatch(
            question,
            @"\b(?:mapped|mapping|preferredProductId|compared?|comparison)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool RequestsConnectedSapStockIdentity(string question) =>
        ExplicitWindchillSapMaterialRelationship.IsMatch(question) &&
        Registry.Fields
            .Where(field =>
                field.FieldId.StartsWith("sap.stock.", StringComparison.Ordinal) &&
                field.FieldId is not ("sap.stock.plant" or "sap.stock.unit" or "sap.stock.currency"))
            .SelectMany(FieldAliases)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Any(alias => ContainsFieldAlias(question, alias));

    private static IEnumerable<string> ResolveCodebeamerProjectTrackerFieldIds(
        string question,
        IReadOnlySet<string>? applicationFilter)
    {
        if (applicationFilter?.Contains("codebeamer") != true)
        {
            yield break;
        }

        if (ContainsPhrase(question, "project"))
        {
            yield return "codebeamer.requirement.project-id";
            yield return "codebeamer.requirement.project-name";
        }

        if (ContainsPhrase(question, "tracker"))
        {
            yield return "codebeamer.requirement.tracker-id";
            yield return "codebeamer.requirement.tracker-name";
        }
    }

    private static IEnumerable<string> ResolveCodebeamerCompleteCandidateFieldIds(
        string question,
        FactualFieldRegistry registry,
        IReadOnlySet<string>? applicationFilter)
    {
        if (applicationFilter?.Contains("codebeamer") != true ||
            !IsCodebeamerCompleteCandidateAttributesQuestion(question))
        {
            yield break;
        }

        foreach (var fieldId in registry.Fields
            .Where(field =>
                string.Equals(
                    field.SourceApplication,
                    "codebeamer",
                    StringComparison.OrdinalIgnoreCase) &&
                field.CanonicalEntityKinds.Contains("requirement", StringComparer.OrdinalIgnoreCase))
            .Select(field => field.FieldId))
        {
            yield return fieldId;
        }
    }

    private static IEnumerable<string> ResolveCodebeamerRequirementCandidateIdentityFieldIds(
        string question,
        IReadOnlyCollection<string> resolvedFieldIds,
        IReadOnlySet<string>? applicationFilter)
    {
        var requestsIdentifier = Regex.IsMatch(
            question,
            @"\b(?:ids?|identifiers?)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var requestsTitle = Regex.IsMatch(
            question,
            @"\btitles?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var requestsCandidateList = Regex.IsMatch(
            question,
            @"\bcandidates?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
            Regex.IsMatch(
                question,
                @"\b(?:list|report|return|show)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!Regex.IsMatch(
                question,
                @"\bcandidates?\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            (!requestsIdentifier && !requestsTitle && !requestsCandidateList))
        {
            yield break;
        }

        if (Regex.IsMatch(
            question,
            @"\bnative\s+ids?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            yield return "requirement.native-id";
            if (applicationFilter?.Contains("codebeamer") == true)
            {
                yield return "codebeamer.requirement.requirement-id";
            }
            yield break;
        }

        if (applicationFilter?.Contains("codebeamer") != true &&
            !resolvedFieldIds.Contains("requirement.title", StringComparer.Ordinal))
        {
            yield break;
        }

        if (requestsIdentifier || requestsCandidateList)
        {
            yield return "requirement.native-id";
            yield return "codebeamer.requirement.requirement-id";
        }

        if (requestsTitle || requestsCandidateList)
        {
            yield return "requirement.title";
        }

    }

    private static bool ContainsPhrase(string text, string phrase) =>
        Regex.IsMatch(
            text,
            $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(phrase)}(?![\p{{L}}\p{{N}}])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static string CreateFieldAliasPattern(string alias)
    {
        var words = alias.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lastWord = words[^1];
        var lastCharacter = char.ToLowerInvariant(lastWord[^1]);
        var pluralLastWord = lastCharacter == 'y' &&
            lastWord.Length > 1 &&
            !"aeiou".Contains(char.ToLowerInvariant(lastWord[^2]))
                ? lastWord[..^1] + "ies"
                : lastCharacter == 's' ||
                  lastCharacter == 'x' ||
                  lastCharacter == 'z' ||
                  lastWord.EndsWith("ch", StringComparison.OrdinalIgnoreCase) ||
                  lastWord.EndsWith("sh", StringComparison.OrdinalIgnoreCase)
                    ? lastWord + "es"
                    : lastWord + "s";
        var singularPattern = string.Join(
            @"(?:\s+|[-_])",
            words.Select(Regex.Escape));
        words[^1] = pluralLastWord;
        var pluralPattern = string.Join(
            @"(?:\s+|[-_])",
            words.Select(Regex.Escape));
        return $@"(?<![\p{{L}}\p{{N}}])(?:{singularPattern}|{pluralPattern})(?![\p{{L}}\p{{N}}])";
    }

    private static bool ContainsFieldAlias(string question, string alias) =>
        Regex.IsMatch(
            question,
            CreateFieldAliasPattern(alias),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool IsExplicitTargetRootedWindchillConfigitRelationship(string question) =>
        ExplicitTargetRootedWindchillConfigitRelationship.IsMatch(question);

    internal static bool IsWindchillConfigitRelationshipQuestion(string question)
    {
        if (IsExplicitTargetRootedWindchillConfigitRelationship(question))
        {
            return true;
        }

        var configitFields = Registry.Fields
            .Where(field => string.Equals(
                field.SourceApplication,
                "configit",
                StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var mentionsAnyConfigitField = configitFields
            .SelectMany(FieldAliases)
            .Where(alias => !string.IsNullOrWhiteSpace(alias))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(alias => ContainsFieldAlias(question, alias))
            .ToArray();
        var mentionsUnambiguousConfigitField = mentionsAnyConfigitField
            .Any(alias => Registry.FindByAlias(alias).All(field => string.Equals(
                field.SourceApplication,
                "configit",
                StringComparison.OrdinalIgnoreCase)));
        var mentionsAnyConfigitEntity = Registry.RecordLabels
            .Where(record => string.Equals(
                record.SourceApplication,
                "configit",
                StringComparison.OrdinalIgnoreCase))
            .SelectMany(record => record.Labels)
            .Where(label => !string.IsNullOrWhiteSpace(label))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(label => ContainsFieldAlias(question, label))
            .ToArray();
        var mentionsUnambiguousConfigitEntity = mentionsAnyConfigitEntity
            .Any(label => Registry.RecordLabels
                .Where(record => record.Labels.Contains(label, StringComparer.OrdinalIgnoreCase))
                .All(record => string.Equals(
                    record.SourceApplication,
                    "configit",
                    StringComparison.OrdinalIgnoreCase)));
        var mentionsWindchill = ContainsPhrase(question, "Windchill");
        var mentionsConfigit = ContainsPhrase(question, "Configit");
        var hasPartReference = Regex.IsMatch(
                question,
                @"\bparts?\b|\bOR:wt\.part\.WTPart:\d+\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
            NumericPartNumberReference.IsMatch(question);
        var requestsConfigitFieldOrEntity =
            mentionsAnyConfigitField.Length > 0 ||
            mentionsAnyConfigitEntity.Length > 0 ||
            RequestsConfigitWorkItemStatusAndId(question);

        return mentionsWindchill && mentionsConfigit && requestsConfigitFieldOrEntity ||
               hasPartReference &&
               (mentionsUnambiguousConfigitField ||
                mentionsUnambiguousConfigitEntity ||
                RequestsConfigitWorkItemStatusAndId(question));
    }

    internal static string? ExtractBareNumericPartNumberReference(string question)
    {
        var match = NumericPartNumberReference.Match(question);
        return match.Success ? match.Groups["identifier"].Value : null;
    }

    internal static bool IsWindchillCodebeamerRelationshipQuestion(string question)
    {
        var mentionsPart = Regex.IsMatch(
            question,
            @"\bWindchill\s+Parts?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var mentionsPartAndRequirement = Regex.IsMatch(
            question,
            @"\bparts?\b.{0,240}\brequirements?\b|\brequirements?\b.{0,240}\bparts?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var mentionsUri = Regex.IsMatch(
            question,
            @"\bWindchill\s+URI\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var mentionsPair = Regex.IsMatch(
            question,
            @"\bWindchill[- ]to[- ]Codebeamer\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var mentionsPartIdentity = Regex.IsMatch(
            question,
            @"\bOR:wt\.part\.WTPart:\d+\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var mentionsRequirement = Regex.IsMatch(
            question,
            @"\brequirements?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var mentionsCodebeamer = ContainsPhrase(question, "Codebeamer");
        var mentionsUriEvidence = Regex.IsMatch(
            question,
            @"\bURI\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        return mentionsPart && mentionsRequirement ||
               mentionsPartAndRequirement ||
               mentionsUri && mentionsCodebeamer && mentionsRequirement ||
               mentionsPair && mentionsRequirement ||
               mentionsPartIdentity && mentionsCodebeamer && mentionsRequirement ||
               mentionsPart && mentionsCodebeamer && mentionsUriEvidence ||
               mentionsPart &&
               mentionsCodebeamer &&
               Regex.IsMatch(
                   question,
                   @"\bcandidates?\b",
                   RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static bool IsWindchillCodebeamerPartAssignmentQuestion(string question) =>
        IsWindchillCodebeamerRelationshipQuestion(question) &&
        (ExplicitRelationshipCaveatRequest.IsMatch(question) ||
         PartRequirementAssignmentIntent.Matches(question)
             .Cast<Match>()
             .Any(match =>
             {
                 var clauseStart = question.LastIndexOfAny(
                     ['.', '!', '?', ';', ','],
                     Math.Max(match.Index - 1, 0)) + 1;
                 return !NegatedRelationshipEvidenceIntent.IsMatch(
                     question[clauseStart..match.Index]);
             }));

    internal static bool IsWindchillCodebeamerCandidateListQuestion(string question) =>
        IsWindchillCodebeamerRelationshipQuestion(question) &&
        (Regex.IsMatch(
             question,
             @"\bcandidates?\b",
             RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) ||
         IsCodebeamerCandidateAnswerQuestion(question)) &&
        !IsWindchillCodebeamerPartAssignmentQuestion(question) &&
        !Regex.IsMatch(
            question,
            @"\bURI\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool IsCodebeamerCandidateAnswerQuestion(string question)
    {
        if (!ContainsPhrase(question, "Codebeamer"))
        {
            return false;
        }

        var mentionsCandidate = Regex.IsMatch(
            question,
            @"\bcandidates?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var asksForSuppliedRequirements = Regex.IsMatch(
            question,
            @"\brequirements?\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
            Regex.IsMatch(
                question,
                @"\b(?:supplied|every|each|all|list|return)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return mentionsCandidate || asksForSuppliedRequirements;
    }

    internal static bool IsCodebeamerCandidateUriScopeQuestion(string question) =>
        IsCodebeamerCandidateAnswerQuestion(question) &&
        Regex.IsMatch(
            question,
            @"\bfield[- ]wired\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(
            question,
            @"\bscope\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(
            question,
            @"\bURI\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static bool IsCodebeamerCompleteCandidateAttributesQuestion(string question) =>
        IsCodebeamerCandidateAnswerQuestion(question) &&
        Regex.IsMatch(
            question,
            @"\b(?:complete|all|every)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant) &&
        Regex.IsMatch(
            question,
            @"\bavailable\s+attributes?\b",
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
