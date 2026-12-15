using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.FactEvidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Relationships;

namespace Lattice.AI.Runtime.ContextCompilation;

public sealed class WindchillCodebeamerRelationshipContextBuilder
{
    private static readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillCodebeamerRelationshipCatalog CanonicalCatalog =
        WindchillCodebeamerRelationshipCatalogProvider.GetRequired();
    private static readonly FactualFieldRegistry CanonicalFieldRegistry = FactualFieldRegistry.Load();

    private readonly Lattice.AI.Runtime.Contracts.Relationships.WindchillCodebeamerRelationshipCatalog _catalog;
    private readonly FactualFieldRegistry _fieldRegistry;

    public WindchillCodebeamerRelationshipContextBuilder()
        : this(CanonicalCatalog, CanonicalFieldRegistry)
    {
    }

    internal WindchillCodebeamerRelationshipContextBuilder(
        Lattice.AI.Runtime.Contracts.Relationships.WindchillCodebeamerRelationshipCatalog catalog,
        FactualFieldRegistry fieldRegistry)
    {
        _catalog = catalog;
        _fieldRegistry = fieldRegistry;
    }

    public bool HasSelectedRules(QuestionWorkloadPlan? workload) =>
        workload is not null && GetRequestedCodebeamerFields(workload).Count > 0;

    public WindchillCodebeamerRelationshipContextBlock? Build(
        QuestionWorkloadPlan? workload,
        ContextPackage context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (workload is null)
        {
            return null;
        }

        var requestedFields = GetRequestedCodebeamerFields(workload);
        if (requestedFields.Count == 0)
        {
            return null;
        }

        if (!IsBoundResolution(context.WindchillCodebeamerRelationshipResolution, context))
        {
            return null;
        }

        var resolution = context.WindchillCodebeamerRelationshipResolution!;
        var mappings = Array.Empty<WindchillCodebeamerRelationshipMappingEvidence>();
        var targetIds = resolution.ResolutionState == "assumed"
            ? resolution.TargetEntityIds.ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        var facts = context.EngineeringFacts
            .Where(fact =>
                fact.SourceApplication == "codebeamer" &&
                targetIds.Contains(fact.SourceEntityId) &&
                    requestedFields.Contains(fact.FieldId) &&
                    HasAuthoritativeFactProvenance(fact) &&
                    fact.InvestigationId == context.InvestigationId &&
                    fact.SnapshotRevision == resolution.SnapshotRevision &&
                    fact.AuthorizationDecisionId == context.AuthorizationDecisionId)
            .ToArray();
        var missingFields = requestedFields
            .Where(fieldId => targetIds.Count == 0 ||
                targetIds.Any(targetId => !facts.Any(fact =>
                    fact.SourceEntityId == targetId &&
                    fact.FieldId == fieldId &&
                    HasAuthoritativeFactProvenance(fact))))
            .ToArray();

        return new WindchillCodebeamerRelationshipContextBlock(
            _catalog.Version,
            resolution,
            Array.AsReadOnly(mappings),
            Array.AsReadOnly(facts),
            missingFields.Length == 0 ? "complete" : "partial",
            Array.AsReadOnly(requestedFields.ToArray()),
            Array.AsReadOnly(missingFields));
    }

    private IReadOnlyList<string> GetRequestedCodebeamerFields(QuestionWorkloadPlan workload)
    {
        var applications = workload.SourceApplications;
        var hasCandidateIdentityFields =
            workload.FieldIds.Contains("windchill.part.identity", StringComparer.Ordinal) &&
            workload.FieldIds.Contains("codebeamer.requirement.requirement-id", StringComparer.Ordinal) &&
            workload.FieldIds.Contains("requirement.title", StringComparer.Ordinal);
        if (!applications.Contains("windchill", StringComparer.OrdinalIgnoreCase) ||
            !applications.Contains("codebeamer", StringComparer.OrdinalIgnoreCase) ||
            !hasCandidateIdentityFields)
        {
            return [];
        }

        var targetFields = workload.FieldIds
            .Where(fieldId => _fieldRegistry.FindById(fieldId)
                .Any(field => field.SourceApplication == "codebeamer"))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return targetFields;
    }

    private bool IsBoundResolution(
        WindchillCodebeamerRelationshipResolutionEvidence? resolution,
        ContextPackage context) =>
        resolution is not null &&
        resolution.InvestigationId == context.InvestigationId &&
        resolution.SnapshotRevision is >= 0 &&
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

    private static bool HasAuthoritativeFactProvenance(EngineeringFactEvidence fact) =>
        fact.CitationEligible &&
        fact.SourceAuthority == EngineeringFactAuthority.SourceAuthoritative &&
        fact.Provenance is not null &&
        string.Equals(fact.Provenance.Source, fact.SourceApplication, StringComparison.Ordinal) &&
        fact.Provenance.Authority == EngineeringFactAuthority.SourceAuthoritative;

}
