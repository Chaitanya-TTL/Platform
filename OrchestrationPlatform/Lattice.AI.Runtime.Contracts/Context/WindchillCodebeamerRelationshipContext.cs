using Lattice.AI.Runtime.Contracts.Evidence;

namespace Lattice.AI.Runtime.Contracts.Context;

public sealed record WindchillCodebeamerRelationshipMappingEvidence(
    string MappingId,
    string RuleId,
    string CanonicalType,
    string SourceApplication,
    string SourceEntityId,
    string TargetApplication,
    string TargetEntityId,
    string ResolutionMethod,
    string SourceFieldPath,
    string TargetFieldPath,
    string SourceValue,
    string TargetValue,
    IReadOnlyList<string> SourceEvidenceIds,
    IReadOnlyList<string> TargetEvidenceIds,
    IReadOnlyList<string> SourceCitationIds,
    IReadOnlyList<string> TargetCitationIds,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> CitationIds,
    string CatalogVersion,
    string ResolverVersion)
{
    public string? InvestigationId { get; init; }
    public int? SnapshotRevision { get; init; }
    public string? SourceVersion { get; init; }
    public string? OntologyVersion { get; init; }
    public string? AuthorizationDecisionId { get; init; }
    public string? RequestId { get; init; }
    public string? TraceId { get; init; }
}

public sealed record WindchillCodebeamerRelationshipResolutionEvidence(
    string ResolutionState,
    IReadOnlyList<string> TargetEntityIds,
    IReadOnlyList<string> CandidateEntityIds,
    string CatalogVersion,
    string ResolverVersion)
{
    public string? InvestigationId { get; init; }
    public int? SnapshotRevision { get; init; }
    public string? AuthorizationDecisionId { get; init; }
    public string? RequestId { get; init; }
    public string? TraceId { get; init; }
}

public sealed record WindchillCodebeamerRelationshipContextBlock(
    string CatalogVersion,
    WindchillCodebeamerRelationshipResolutionEvidence Resolution,
    IReadOnlyList<WindchillCodebeamerRelationshipMappingEvidence> Mappings,
    IReadOnlyList<EngineeringFactEvidence> Facts,
    string FactCoverage,
    IReadOnlyList<string> RequestedFactFieldIds,
    IReadOnlyList<string> MissingRequestedFactFieldIds);
