using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class WindchillConfigitRelationshipContextBuilder
{
    private const string CanonicalRelationshipType = "ENGINEERING_PART_CONFIGURED_BY_WORK_ITEM";

    private static readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillConfigitRelationshipCatalog CanonicalCatalog =
        WindchillConfigitRelationshipCatalogProvider.GetRequired();
    private static readonly FactualFieldRegistry CanonicalFieldRegistry = FactualFieldRegistry.Load();

    private readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillConfigitRelationshipCatalog _catalog;
    private readonly FactualFieldRegistry _fieldRegistry;

    public WindchillConfigitRelationshipContextBuilder()
        : this(CanonicalCatalog, CanonicalFieldRegistry)
    {
    }

    internal WindchillConfigitRelationshipContextBuilder(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillConfigitRelationshipCatalog catalog,
        FactualFieldRegistry fieldRegistry)
    {
        _catalog = catalog;
        _fieldRegistry = fieldRegistry;
    }

    public bool HasSelectedRules(QuestionWorkloadPlan? workload) =>
        workload is not null &&
        IsSelectedPair(workload) &&
        (GetRequestedConfigitFields(workload).Count > 0 ||
         GetRequestedWindchillFields(workload).Count > 0);

    public WindchillConfigitRelationshipContextBlock? Build(
        QuestionWorkloadPlan? workload,
        ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (workload is null)
        {
            return null;
        }

        if (!IsSelectedPair(workload))
        {
            return null;
        }

        var requestedConfigitFields = GetRequestedConfigitFields(workload);
        var candidateWindchillFields = GetRequestedWindchillFields(workload);
        if (requestedConfigitFields.Count == 0 && candidateWindchillFields.Count == 0 ||
            !IsBoundResolution(context.WindchillConfigitRelationshipResolution, context))
        {
            return null;
        }

        var resolution = context.WindchillConfigitRelationshipResolution!;
        var requestedWindchillFields = resolution.ResolutionState == "assumed"
            ? Array.Empty<string>()
            : candidateWindchillFields;
        var requestedFields = requestedConfigitFields
            .Concat(requestedWindchillFields)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var verifiedMappings = resolution.ResolutionState is "resolved" or "ambiguous"
            ? GetVerifiedMappings(context, resolution)
            : Array.Empty<WindchillConfigitRelationshipMappingEvidence>();
        if (resolution.ResolutionState is "resolved" or "ambiguous" &&
            !HasCompleteMappingSet(
                verifiedMappings,
                resolution,
                context.WindchillConfigitRelationshipMappings.Count))
        {
            return null;
        }

        var candidateFieldIds = GetCandidateConfigitFieldIds(workload);
        var targetIds = resolution.ResolutionState == "assumed"
            ? resolution.TargetEntityIds.ToHashSet(StringComparer.Ordinal)
            : verifiedMappings.Select(mapping => mapping.TargetEntityId).ToHashSet(StringComparer.Ordinal);
        var sourceIds = verifiedMappings
            .Select(mapping => mapping.SourceEntityId)
            .ToHashSet(StringComparer.Ordinal);
        var facts = context.EngineeringFacts
            .Where(fact =>
                fact.InvestigationId == context.InvestigationId &&
                fact.SnapshotRevision == resolution.SnapshotRevision &&
                fact.AuthorizationDecisionId == context.AuthorizationDecisionId &&
                ((string.Equals(fact.SourceApplication, "configit", StringComparison.OrdinalIgnoreCase) &&
                  targetIds.Contains(fact.SourceEntityId) &&
                  candidateFieldIds.Contains(fact.FieldId) &&
                  HasAuthoritativeFact(fact, "configit")) ||
                 (string.Equals(fact.SourceApplication, "windchill", StringComparison.OrdinalIgnoreCase) &&
                  sourceIds.Contains(fact.SourceEntityId) &&
                  requestedWindchillFields.Contains(fact.FieldId, StringComparer.Ordinal) &&
                  HasAuthoritativeFact(fact, "windchill"))))
            .ToArray();
        var missingFields = resolution.ResolutionState == "assumed"
            ? requestedConfigitFields
                .Where(fieldId => !facts.Any(fact =>
                    fact.FieldId == fieldId &&
                    HasAuthoritativeFact(fact, "configit")))
                .ToArray()
            : requestedFields
                .Where(fieldId =>
                {
                    var isWindchillField = requestedWindchillFields.Contains(fieldId, StringComparer.Ordinal);
                    var entityIds = isWindchillField ? sourceIds : targetIds;
                    return entityIds.Count == 0 ||
                           entityIds.Any(entityId => !facts.Any(fact =>
                               fact.SourceEntityId == entityId &&
                               fact.FieldId == fieldId));
                })
                .ToArray();

        return new WindchillConfigitRelationshipContextBlock(
            _catalog.Version,
            resolution,
            Array.AsReadOnly(facts),
            missingFields.Length == 0 ? "complete" : "partial",
            Array.AsReadOnly(requestedFields.ToArray()),
            Array.AsReadOnly(missingFields))
        {
            Mappings = Array.AsReadOnly(verifiedMappings.ToArray())
        };
    }

    private IReadOnlyList<string> GetRequestedConfigitFields(QuestionWorkloadPlan workload)
    {
        if (!workload.SourceApplications.Contains("windchill", StringComparer.OrdinalIgnoreCase) ||
            !workload.SourceApplications.Contains("configit", StringComparer.OrdinalIgnoreCase))
        {
            return [];
        }

        return workload.FieldIds
            .Where(fieldId => _fieldRegistry.FindById(fieldId)
                .Any(field =>
                    string.Equals(field.SourceApplication, "configit", StringComparison.OrdinalIgnoreCase) &&
                    (!string.Equals(field.FactRole, "entity-identity", StringComparison.OrdinalIgnoreCase) ||
                     field.FieldId.EndsWith(".native-id", StringComparison.Ordinal))))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private IReadOnlyList<string> GetRequestedWindchillFields(QuestionWorkloadPlan workload)
    {
        if (!IsSelectedPair(workload))
        {
            return [];
        }

        return workload.FieldIds
            .Where(fieldId =>
                fieldId != "windchill.part.identity" &&
                _catalog.Rules.Any(rule => rule.SourceFieldIds.Contains(fieldId, StringComparer.Ordinal)) &&
                _fieldRegistry.FindById(fieldId)
                    .Any(field => string.Equals(
                        field.SourceApplication,
                        "windchill",
                        StringComparison.OrdinalIgnoreCase)))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private bool IsSelectedPair(QuestionWorkloadPlan workload)
    {
        if (!workload.SourceApplications.Contains("windchill", StringComparer.OrdinalIgnoreCase) ||
            !workload.SourceApplications.Contains("configit", StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var hasWindchillIdentity = workload.FieldIds.Contains("windchill.part.identity", StringComparer.Ordinal);
        var hasConfigitIdentity = workload.FieldIds.Any(fieldId =>
            _catalog.Rules.Any(rule => rule.TargetFieldIds.Contains(fieldId, StringComparer.Ordinal)) &&
            _fieldRegistry.FindById(fieldId).Any(field =>
                string.Equals(field.SourceApplication, "configit", StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(field.FactRole, "entity-identity", StringComparison.OrdinalIgnoreCase) ||
                 field.FieldId.EndsWith(".native-id", StringComparison.Ordinal))));
        var hasWindchillFactField = workload.FieldIds.Any(fieldId =>
            fieldId != "windchill.part.identity" &&
            _catalog.Rules.Any(rule => rule.SourceFieldIds.Contains(fieldId, StringComparer.Ordinal)) &&
            _fieldRegistry.FindById(fieldId).Any(field =>
                string.Equals(field.SourceApplication, "windchill", StringComparison.OrdinalIgnoreCase)));
        var hasConfigitFactField = workload.FieldIds.Any(fieldId =>
            _fieldRegistry.FindById(fieldId).Any(field =>
                string.Equals(field.SourceApplication, "configit", StringComparison.OrdinalIgnoreCase)));
        return (hasWindchillIdentity && hasConfigitFactField) ||
               (hasConfigitIdentity && hasWindchillFactField);
    }

    private HashSet<string> GetCandidateConfigitFieldIds(QuestionWorkloadPlan workload) =>
        workload.FieldIds
            .Where(fieldId => _fieldRegistry.FindById(fieldId)
                .Any(field => string.Equals(
                    field.SourceApplication,
                    "configit",
                    StringComparison.OrdinalIgnoreCase)))
            .ToHashSet(StringComparer.Ordinal);

    private bool IsBoundResolution(
        WindchillConfigitRelationshipResolutionEvidence? resolution,
        ContextPackage context) =>
        resolution is not null &&
        resolution.InvestigationId == context.InvestigationId &&
        resolution.SnapshotRevision is >= 0 &&
        resolution.SnapshotRevision == context.FactEvidenceSnapshotRevision &&
        resolution.AuthorizationDecisionId == context.AuthorizationDecisionId &&
        resolution.RequestId == context.RequestContext.RequestId &&
        resolution.TraceId == context.RequestContext.TraceId &&
        resolution.CatalogVersion == _catalog.Version &&
        !string.IsNullOrWhiteSpace(resolution.CatalogVersion) &&
        !string.IsNullOrWhiteSpace(resolution.ResolverVersion) &&
        resolution.TargetEntityIds is not null &&
        resolution.CandidateEntityIds is not null &&
        resolution.TargetEntityIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
        resolution.CandidateEntityIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
        resolution.TargetEntityIds.All(resolution.CandidateEntityIds.Contains) &&
        (resolution.ResolutionState switch
        {
            "assumed" or "resolved" or "ambiguous" => resolution.TargetEntityIds.Count > 0,
            "unresolved" or "not-applicable" => resolution.TargetEntityIds.Count == 0,
            _ => false
        });

    private IReadOnlyList<WindchillConfigitRelationshipMappingEvidence> GetVerifiedMappings(
        ContextPackage context,
        WindchillConfigitRelationshipResolutionEvidence resolution)
    {
        var rule = _catalog.Rules.Single();
        var evidenceIds = context.Sources.Select(source => source.EvidenceId)
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.EvidenceIds))
            .ToHashSet(StringComparer.Ordinal);
        var citationIds = context.Sources
            .Where(source => !string.IsNullOrWhiteSpace(source.CitationId))
            .Select(source => source.CitationId!)
            .Concat(context.EngineeringFacts.SelectMany(fact => fact.CitationIds))
            .ToHashSet(StringComparer.Ordinal);

        return context.WindchillConfigitRelationshipMappings
            .Where(mapping =>
                mapping is not null &&
                resolution.TargetEntityIds.Contains(mapping.TargetEntityId, StringComparer.Ordinal) &&
                !string.IsNullOrWhiteSpace(mapping.MappingId) &&
                mapping.RuleId == rule.RuleId &&
                mapping.CanonicalType == CanonicalRelationshipType &&
                string.Equals(mapping.SourceApplication, "windchill", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(mapping.TargetApplication, "configit", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(mapping.SourceEntityId) &&
                !string.IsNullOrWhiteSpace(mapping.TargetEntityId) &&
                !string.IsNullOrWhiteSpace(mapping.ResolutionMethod) &&
                !string.IsNullOrWhiteSpace(mapping.SourceFieldPath) &&
                !string.IsNullOrWhiteSpace(mapping.TargetFieldPath) &&
                rule.SourceFieldIds.Contains(mapping.SourceFieldPath, StringComparer.Ordinal) &&
                rule.TargetFieldIds.Contains(mapping.TargetFieldPath, StringComparer.Ordinal) &&
                !string.IsNullOrWhiteSpace(mapping.SourceValue) &&
                !string.IsNullOrWhiteSpace(mapping.TargetValue) &&
                mapping.SourceEvidenceIds is { Count: > 0 } &&
                mapping.TargetEvidenceIds is { Count: > 0 } &&
                mapping.SourceCitationIds is { Count: > 0 } &&
                mapping.TargetCitationIds is { Count: > 0 } &&
                mapping.EvidenceIds is { Count: > 0 } &&
                mapping.CitationIds is { Count: > 0 } &&
                mapping.SourceEvidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.TargetEvidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.SourceCitationIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.TargetCitationIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.EvidenceIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.CitationIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                mapping.SourceEvidenceIds.All(mapping.EvidenceIds.Contains) &&
                mapping.TargetEvidenceIds.All(mapping.EvidenceIds.Contains) &&
                mapping.SourceCitationIds.All(mapping.CitationIds.Contains) &&
                mapping.TargetCitationIds.All(mapping.CitationIds.Contains) &&
                mapping.EvidenceIds.All(evidenceIds.Contains) &&
                mapping.CitationIds.All(citationIds.Contains) &&
                mapping.CatalogVersion == _catalog.Version &&
                mapping.ResolverVersion == resolution.ResolverVersion &&
                mapping.InvestigationId == context.InvestigationId &&
                mapping.SnapshotRevision == resolution.SnapshotRevision &&
                !string.IsNullOrWhiteSpace(mapping.SourceVersion) &&
                !string.IsNullOrWhiteSpace(mapping.OntologyVersion) &&
                mapping.AuthorizationDecisionId == context.AuthorizationDecisionId &&
                mapping.RequestId == context.RequestContext.RequestId &&
                mapping.TraceId == context.RequestContext.TraceId)
            .ToArray();
    }

    private static bool HasCompleteMappingSet(
        IReadOnlyList<WindchillConfigitRelationshipMappingEvidence> mappings,
        WindchillConfigitRelationshipResolutionEvidence resolution,
        int suppliedMappingCount) =>
        mappings.Count > 0 &&
        mappings.Count == suppliedMappingCount &&
        resolution.TargetEntityIds.All(targetId =>
            mappings.Any(mapping => string.Equals(mapping.TargetEntityId, targetId, StringComparison.Ordinal)));

    private static bool HasAuthoritativeFact(EngineeringFactEvidence fact, string application) =>
        fact.CitationEligible &&
        fact.EvidenceIds.Count > 0 &&
        fact.CitationIds.Count > 0 &&
        fact.SourceAuthority == EngineeringFactAuthority.SourceAuthoritative &&
        fact.Provenance is not null &&
        string.Equals(fact.SourceApplication, application, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(fact.Provenance.Source, application, StringComparison.OrdinalIgnoreCase) &&
        fact.Provenance.Authority == EngineeringFactAuthority.SourceAuthoritative;
}
