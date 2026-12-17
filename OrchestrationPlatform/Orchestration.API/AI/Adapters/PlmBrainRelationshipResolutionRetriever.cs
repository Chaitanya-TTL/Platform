using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Evidence;
using Lattice.AI.Runtime.Relationships;

namespace Orchestration.API.AI.Adapters;

public sealed class PlmBrainRelationshipResolutionRetriever(IPlmBrainClient client)
    : IRelationshipResolutionRetriever
{
    public async Task<RelationshipResolutionResult> ResolveAsync(
        RelationshipResolutionQuery query,
        CancellationToken cancellationToken)
    {
        PlmBrainRelationshipResolutionResponse response;
        try
        {
            response = await client.ResolveRelationshipAsync(
                query.InvestigationId,
                query.Plan,
                query.SourceVersion,
                query.OntologyVersion,
                query.Authorization,
                query.RequestContext,
                cancellationToken);
        }
        catch (PlmBrainServiceException exception)
        {
            throw new RelationshipResolutionUnavailableException(
                "The protected relationship-resolution service rejected the request.",
                exception.ReasonCode);
        }

        var result = response.Result;
        PlmBrainFactEvidenceRetriever.ValidateBinding(
            response.ContractVersion,
            result.Binding.InvestigationId,
            result.Binding.SourceVersion,
            result.Binding.OntologyVersion,
            result.Binding.AuthorizationDecisionId,
            result.Binding.RequestId,
            result.Binding.TraceId,
            query.InvestigationId,
            query.SourceVersion,
            query.OntologyVersion,
            query.Authorization,
            query.RequestContext);

        if (result.Binding.SnapshotRevision < 0 ||
            result.Source is null ||
            result.Relationship is null ||
            result.RecordResolution is null ||
            result.Targets is null ||
            !string.Equals(result.Source.Application, query.Plan.SourceApplication, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.Source.CanonicalKind, query.Plan.SourceEntityType, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(result.Source.CanonicalId, query.Plan.SourceEntityId, StringComparison.Ordinal) ||
            !string.Equals(result.Relationship.CatalogRuleId, query.Plan.RuleId, StringComparison.Ordinal) ||
            result.Targets.Any(target =>
                target is null ||
                !string.Equals(target.Application, query.Plan.TargetApplication, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(target.CanonicalKind, query.Plan.TargetEntityType, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(target.CanonicalId)) ||
            result.Targets.Select(target => target.CanonicalId).Distinct(StringComparer.Ordinal).Count() != result.Targets.Count ||
            result.RecordResolution.SelectedTargetIds is null ||
            !result.RecordResolution.SelectedTargetIds.ToHashSet(StringComparer.Ordinal)
                .SetEquals(result.Targets.Select(target => target.CanonicalId)) ||
            result.Status != result.RecordResolution.Status ||
            result.Status switch
            {
                "resolved" => result.Targets.Count == 0 ||
                              result.RecordResolution.AmbiguityStatus != "not-ambiguous",
                "ambiguous" => result.Targets.Count != 0 ||
                               result.RecordResolution.AmbiguityStatus != "ambiguous",
                "not-found" => result.Targets.Count != 0 ||
                               result.RecordResolution.AmbiguityStatus != "not-ambiguous",
                _ => true
            })
        {
            throw new InvalidOperationException(
                "PLM Brain returned an invalid or out-of-scope relationship-resolution result.");
        }

        return result;
    }
}
