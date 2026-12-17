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
    EngineeringFactProvenance Provenance)
{
    public string? ResolutionMethod { get; init; }
    public double? FuzzyScore { get; init; }
    public string? SourceFieldPath { get; init; }
    public string? TargetFieldPath { get; init; }
    public string? SourceValue { get; init; }
    public string? TargetValue { get; init; }
    public IReadOnlyList<string> SourceEvidenceIds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> TargetEvidenceIds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SourceCitationIds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> TargetCitationIds { get; init; } = Array.Empty<string>();
    public string? CatalogVersion { get; init; }
    public string? ResolverVersion { get; init; }
    public string? InvestigationId { get; init; }
    public int? SnapshotRevision { get; init; }
    public string? SourceVersion { get; init; }
    public string? OntologyVersion { get; init; }
    public string? AuthorizationDecisionId { get; init; }
    public string? RequestId { get; init; }
    public string? TraceId { get; init; }
}

public sealed record WindchillSapFuzzyCandidateEvidence(
    string SourceEntityId,
    string TargetEntityId,
    string SourceFieldPath,
    string TargetFieldPath,
    string SourceValue,
    string TargetValue,
    double Score,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> CitationIds,
    string CatalogVersion,
    string ResolverVersion);

public sealed record WindchillSapRelationshipResolutionEvidence(
    string ResolutionState,
    IReadOnlyList<string> CandidateEntityIds,
    IReadOnlyList<WindchillSapFuzzyCandidateEvidence> FuzzyCandidates,
    string CatalogVersion,
    string ResolverVersion);

public sealed record WindchillSapRelationshipRuleContext(
    WindchillSapRelationshipRule Rule,
    string ResolutionStatus,
    IReadOnlyList<WindchillSapRelationshipMappingEvidence> Mappings,
    IReadOnlyList<EngineeringFactEvidence> Facts)
{
    public IReadOnlyList<string> CandidateEntityIds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<WindchillSapFuzzyCandidateEvidence> FuzzyCandidates { get; init; } =
        Array.Empty<WindchillSapFuzzyCandidateEvidence>();
}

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
