using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Relationships;

namespace Lattice.AI.Runtime.Contracts.Context;

public sealed record WindchillSapRelationshipMappingEvidence(
    string MappingId,
    string RuleId,
    string SourceApplication,
    string SourceEntityId,
    string TargetApplication,
    string TargetEntityId,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> CitationIds,
    EngineeringFactProvenance Provenance);

public sealed record WindchillSapRelationshipRuleContext(
    WindchillSapRelationshipRule Rule,
    string ResolutionStatus,
    IReadOnlyList<WindchillSapRelationshipMappingEvidence> Mappings,
    IReadOnlyList<EngineeringFactEvidence> Facts);

public sealed record WindchillSapRelationshipContextBlock(
    string CatalogVersion,
    IReadOnlyList<WindchillSapRelationshipRuleContext> Rules)
{
    public IReadOnlyList<WindchillSapRelationshipTraversalEvidence> RelationshipTraversals { get; init; } =
        Array.Empty<WindchillSapRelationshipTraversalEvidence>();
    public IReadOnlyList<RelationshipResultEnvelope> RelationshipResults { get; init; } =
        Array.Empty<RelationshipResultEnvelope>();
    public RelationshipResolutionResult? RelationshipResolution { get; init; }
}
