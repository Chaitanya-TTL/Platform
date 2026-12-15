using Lattice.AI.Runtime.Contracts.Authorization;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Contracts.Scope;

namespace Lattice.AI.Runtime.Relationships;

public sealed record RelationshipResolutionQuery(
    string InvestigationId,
    FactEvidenceRelationshipTraversalPlan Plan,
    string? SourceVersion,
    string? OntologyVersion,
    AuthorizationContext Authorization,
    RuntimeRequestContext RequestContext);

public interface IRelationshipResolutionRetriever
{
    Task<RelationshipResolutionResult> ResolveAsync(
        RelationshipResolutionQuery query,
        CancellationToken cancellationToken);
}

public sealed class RelationshipResolutionUnavailableException(
    string message,
    string reasonCode = "RELATIONSHIP_RESOLUTION_UNAVAILABLE") : InvalidOperationException(message)
{
    public string ReasonCode { get; } = reasonCode;
}
