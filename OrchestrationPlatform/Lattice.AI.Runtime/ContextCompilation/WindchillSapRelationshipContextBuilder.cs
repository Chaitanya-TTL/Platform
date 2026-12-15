using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class WindchillSapRelationshipContextBuilder
{
    private static readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog CanonicalCatalog =
        WindchillSapRelationshipCatalogProvider.GetRequired();

    private readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog _catalog;

    public WindchillSapRelationshipContextBuilder()
        : this(CanonicalCatalog)
    {
    }

    internal WindchillSapRelationshipContextBuilder(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipCatalog catalog)
    {
        _catalog = catalog;
    }

    public bool HasSelectedRules(QuestionWorkloadPlan? workload) =>
        workload is not null && GetSelectedRules(workload).Any();

    public WindchillSapRelationshipContextBlock? Build(
        QuestionWorkloadPlan? workload,
        ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (workload is null)
        {
            return null;
        }

        var packageEvidenceIds = GetPackageEvidenceIds(context);
        var packageCitationIds = GetPackageCitationIds(context);
        var rules = GetSelectedRules(workload)
            .Select(rule =>
                BuildRuleContext(
                    rule,
                    context,
                    packageEvidenceIds,
                    packageCitationIds,
                    context.RelationshipResolution))
            .ToArray();

        return rules.Length == 0
            ? null
            : new WindchillSapRelationshipContextBlock(
                _catalog.Version,
                Array.AsReadOnly(rules));
    }

    private IEnumerable<Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule> GetSelectedRules(
        QuestionWorkloadPlan workload) =>
        _catalog.Rules.Where(rule =>
            ContainsApplication(workload.SourceApplications, rule.SourceApplication) &&
            ContainsApplication(workload.SourceApplications, rule.TargetApplication) &&
            workload.FieldIds.Any(fieldId =>
                rule.FactualFieldIds.Contains(fieldId, StringComparer.Ordinal)));

    private static WindchillSapRelationshipRuleContext BuildRuleContext(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule rule,
        ContextPackage context,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds,
        WindchillSapRelationshipResolutionEvidence? resolution)
    {
        var fieldIds = rule.FactualFieldIds.ToHashSet(StringComparer.Ordinal);
        var facts = context.EngineeringFacts
            .Where(fact =>
                fieldIds.Contains(fact.FieldId) &&
                (string.Equals(fact.SourceApplication, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(fact.SourceApplication, rule.TargetApplication, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        var mappings = rule.JoinEligible
            ? context.RelationshipMappings
                .Where(mapping => IsValidMapping(
                    mapping,
                    rule,
                    packageEvidenceIds,
                    packageCitationIds))
                .ToArray()
            : Array.Empty<WindchillSapRelationshipMappingEvidence>();
        var status = GetResolutionStatus(rule, mappings, resolution);

        return new WindchillSapRelationshipRuleContext(
            rule,
            status,
            Array.AsReadOnly(mappings),
            Array.AsReadOnly(facts))
        {
            CandidateEntityIds = resolution?.CandidateEntityIds ?? Array.Empty<string>(),
            FuzzyCandidates = resolution?.FuzzyCandidates ?? Array.Empty<WindchillSapFuzzyCandidateEvidence>()
        };
    }

    private static string GetResolutionStatus(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule rule,
        IReadOnlyList<WindchillSapRelationshipMappingEvidence> mappings,
        WindchillSapRelationshipResolutionEvidence? resolution)
    {
        if (!rule.JoinEligible)
        {
            return rule.TaxonomyMappingRequired == true ||
                   string.Equals(rule.EvidenceStatus, "mapping-required", StringComparison.Ordinal)
                ? "mapping-required"
                : "context-only";
        }

        if (mappings.Count == 0)
        {
            return string.Equals(
                resolution?.ResolutionState,
                "ambiguous",
                StringComparison.Ordinal)
                ? "ambiguous"
                : "unresolved";
        }

        if (string.Equals(resolution?.ResolutionState, "ambiguous", StringComparison.Ordinal))
        {
            return "ambiguous";
        }

        var hasConflictingMappingId = mappings
            .GroupBy(mapping => mapping.MappingId, StringComparer.Ordinal)
            .Any(group => group
                .Select(mapping => (
                    mapping.SourceApplication,
                    mapping.SourceEntityId,
                    mapping.TargetApplication,
                    mapping.TargetEntityId))
                .Distinct()
                .Skip(1)
                .Any());
        return hasConflictingMappingId ? "ambiguous" : "resolved";
    }

    private static bool IsValidMapping(
        WindchillSapRelationshipMappingEvidence mapping,
        Lattice.AI.Runtime.Contracts.Relationships.WindchillSapRelationshipRule rule,
        IReadOnlySet<string> packageEvidenceIds,
        IReadOnlySet<string> packageCitationIds)
    {
        if (string.IsNullOrWhiteSpace(mapping.MappingId) ||
            string.IsNullOrWhiteSpace(mapping.SourceEntityId) ||
            string.IsNullOrWhiteSpace(mapping.TargetEntityId) ||
            mapping.Provenance is null ||
            !string.Equals(mapping.RuleId, rule.RuleId, StringComparison.Ordinal) ||
            !string.Equals(mapping.SourceApplication, rule.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(mapping.TargetApplication, rule.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
            mapping.EvidenceIds is null ||
            mapping.CitationIds is null ||
            mapping.EvidenceIds.Count == 0 ||
            mapping.CitationIds.Count == 0 ||
            mapping.EvidenceIds.Any(string.IsNullOrWhiteSpace) ||
            mapping.CitationIds.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        return mapping.EvidenceIds.All(packageEvidenceIds.Contains) &&
               mapping.CitationIds.All(packageCitationIds.Contains);
    }

    private static HashSet<string> GetPackageEvidenceIds(ContextPackage context) =>
        context.Sources
            .Select(source => source.EvidenceId)
            .Concat(context.Claims.SelectMany(claim => claim.EvidenceIds))
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.EvidenceIds))
            .Concat(context.SourceEvidencePassages.SelectMany(passage => passage.EvidenceIds))
            .Concat(context.ApplicationParticipation.SelectMany(participation => participation.EvidenceIds))
            .ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> GetPackageCitationIds(ContextPackage context) =>
        context.Sources
            .Select(source => source.CitationId)
            .Where(citationId => citationId is not null)
            .Select(citationId => citationId!)
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.CitationIds))
            .Concat(context.SourceEvidencePassages.SelectMany(passage => passage.CitationIds))
            .Concat(context.ApplicationParticipation.SelectMany(participation => participation.CitationIds))
            .ToHashSet(StringComparer.Ordinal);

    private static bool ContainsApplication(
        IReadOnlyList<string> applications,
        string application) =>
        applications.Contains(application, StringComparer.OrdinalIgnoreCase);
}
