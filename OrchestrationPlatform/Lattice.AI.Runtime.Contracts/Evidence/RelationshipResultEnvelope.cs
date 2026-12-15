using System.Text.Json.Serialization;

namespace Lattice.AI.Runtime.Contracts.Evidence;

public sealed record RelationshipEntityReference(
    string Application,
    string CanonicalKind,
    string CanonicalId,
    string? NativeId = null);

public sealed record RelationshipIdentityFieldPair(
    string SourceProperty,
    string TargetProperty);

public sealed record RelationshipResolutionCandidate(
    string TargetEntityId,
    double? Score,
    RelationshipIdentityFieldPair? MatchedFieldPair,
    IReadOnlyList<string> SupportingEvidenceIds,
    string Disposition,
    string? RejectionReason = null);

public sealed record RelationshipStructuralEdgeReference(
    string EdgeId,
    string SourceEntityId,
    string TargetEntityId,
    string RelationshipKind,
    IReadOnlyList<string> EvidenceIds);

public sealed record RelationshipRetrievedFactReference(
    string FactId,
    string OwnerEntityId,
    string FieldId,
    string MaterialEntityId,
    string? StockMetricEntityId = null);

public sealed record RelationshipResultCompleteness(
    string Status,
    int MatchedTargetCount,
    int ReturnedTargetCount,
    int MatchedFactCount,
    int ReturnedFactCount,
    bool ContinuationAvailable,
    string? Reason = null);

public sealed record RelationshipResultMetadata(
    string CanonicalType,
    string Direction,
    string CatalogRuleId,
    string CatalogVersion,
    string Basis,
    IReadOnlyList<string> PolicyEvidenceIds);

public sealed record RelationshipRecordResolution(
    string Method,
    IReadOnlyList<string> SelectedTargetIds,
    IReadOnlyList<RelationshipIdentityFieldPair> MatchFields,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? Score,
    IReadOnlyList<RelationshipResolutionCandidate> Candidates,
    string AmbiguityStatus,
    string PolicyVersion)
{
    public string Status { get; init; } =
        SelectedTargetIds.Count > 0
            ? "resolved"
            : AmbiguityStatus == "ambiguous"
                ? "ambiguous"
                : "not-found";
}

public sealed record RelationshipResolutionMetadata(
    string CanonicalType,
    string Direction,
    string CatalogRuleId,
    string CatalogVersion,
    string Basis);

public sealed record RelationshipResolutionBinding(
    string InvestigationId,
    int SnapshotRevision,
    string SourceVersion,
    string OntologyVersion,
    string AuthorizationDecisionId,
    string RequestId,
    string TraceId);

public sealed record RelationshipResolutionResult(
    string ContractVersion,
    string Status,
    RelationshipEntityReference Source,
    RelationshipResolutionMetadata Relationship,
    IReadOnlyList<RelationshipEntityReference> Targets,
    RelationshipRecordResolution RecordResolution,
    RelationshipResolutionBinding Binding);

public sealed record RelationshipTraversal(
    string PathTemplateId,
    IReadOnlyList<RelationshipStructuralEdgeReference> StructuralEdgeReferences,
    IReadOnlyList<string> StockMetricChildIds,
    string InvestigationId,
    int SnapshotRevision,
    string AuthorizationDecisionId);

public sealed record RelationshipResultEnvelope(
    RelationshipEntityReference Source,
    RelationshipResultMetadata Relationship,
    IReadOnlyList<RelationshipEntityReference> Targets,
    RelationshipRecordResolution RecordResolution,
    RelationshipTraversal Traversal,
    IReadOnlyList<RelationshipRetrievedFactReference> RetrievedFactIds,
    RelationshipResultCompleteness Completeness,
    double EnvelopeConstructionDurationMs);
