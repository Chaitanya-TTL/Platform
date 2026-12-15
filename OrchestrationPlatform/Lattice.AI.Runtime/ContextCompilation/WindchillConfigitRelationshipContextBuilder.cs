using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class WindchillConfigitRelationshipContextBuilder
{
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
        workload is not null && GetRequestedConfigitFields(workload).Count > 0;

    public WindchillConfigitRelationshipContextBlock? Build(
        QuestionWorkloadPlan? workload,
        ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (workload is null)
        {
            return null;
        }

        var requestedFields = GetRequestedConfigitFields(workload);
        if (requestedFields.Count == 0 ||
            !IsBoundResolution(context.WindchillConfigitRelationshipResolution, context))
        {
            return null;
        }

        var resolution = context.WindchillConfigitRelationshipResolution!;
        var candidateFieldIds = GetCandidateConfigitFieldIds(workload);
        var targetIds = resolution.ResolutionState == "assumed"
            ? resolution.TargetEntityIds.ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        var facts = context.EngineeringFacts
            .Where(fact =>
                fact.SourceApplication == "configit" &&
                targetIds.Contains(fact.SourceEntityId) &&
                candidateFieldIds.Contains(fact.FieldId) &&
                HasAuthoritativeConfigitFact(fact) &&
                fact.InvestigationId == context.InvestigationId &&
                fact.SnapshotRevision == resolution.SnapshotRevision &&
                fact.AuthorizationDecisionId == context.AuthorizationDecisionId)
            .ToArray();
        var missingFields = requestedFields
            .Where(fieldId => !facts.Any(fact =>
                fact.FieldId == fieldId &&
                HasAuthoritativeConfigitFact(fact)))
            .ToArray();

        return new WindchillConfigitRelationshipContextBlock(
            _catalog.Version,
            resolution,
            Array.AsReadOnly(facts),
            missingFields.Length == 0 ? "complete" : "partial",
            Array.AsReadOnly(requestedFields.ToArray()),
            Array.AsReadOnly(missingFields));
    }

    private IReadOnlyList<string> GetRequestedConfigitFields(QuestionWorkloadPlan workload)
    {
        if (!workload.SourceApplications.Contains("windchill", StringComparer.OrdinalIgnoreCase) ||
            !workload.SourceApplications.Contains("configit", StringComparer.OrdinalIgnoreCase) ||
            !workload.FieldIds.Contains("windchill.part.identity", StringComparer.Ordinal))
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
            "assumed" => resolution.TargetEntityIds.Count > 0,
            "unresolved" or "not-applicable" => resolution.TargetEntityIds.Count == 0,
            _ => false
        });

    private static bool HasAuthoritativeConfigitFact(EngineeringFactEvidence fact) =>
        fact.CitationEligible &&
        fact.EvidenceIds.Count > 0 &&
        fact.CitationIds.Count > 0 &&
        fact.SourceAuthority == EngineeringFactAuthority.SourceAuthoritative &&
        fact.Provenance is not null &&
        string.Equals(fact.Provenance.Source, "configit", StringComparison.Ordinal) &&
        fact.Provenance.Authority == EngineeringFactAuthority.SourceAuthoritative;
}
