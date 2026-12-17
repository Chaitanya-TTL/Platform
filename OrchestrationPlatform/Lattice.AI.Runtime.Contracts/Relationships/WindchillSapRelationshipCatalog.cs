namespace Lattice.AI.Runtime.Contracts.Relationships;

public sealed record WindchillSapRelationshipProvenance(
    string Title,
    string Revision);

public sealed record WindchillSapIdentityFieldPair(
    string SourceProperty,
    string TargetProperty);

public sealed record WindchillSapRecordResolutionConfiguration(
    IReadOnlyList<WindchillSapIdentityFieldPair> ExactIdentityFieldPairs,
    string PreferredProductIdProperty,
    IReadOnlyList<WindchillSapIdentityFieldPair> FuzzyIdentityFieldPairs,
    double MinimumFuzzyScore,
    double AmbiguityScoreDelta,
    IReadOnlyList<string> TargetCanonicalKinds);

public sealed record WindchillSapRelationshipRule(
    string RuleId,
    string RelationshipKind,
    string SourceApplication,
    string TargetApplication,
    IReadOnlyList<string> SourceKinds,
    IReadOnlyList<string> TargetKinds,
    IReadOnlyList<string> FactualFieldIds,
    string Direction,
    IReadOnlyList<string> Path,
    string Cardinality,
    string EvidenceStatus,
    string AllowedUse,
    IReadOnlyList<string> Limitations,
    bool JoinEligible,
    string JoinStrategy,
    bool? TaxonomyMappingRequired,
    WindchillSapRelationshipProvenance Provenance,
    string? RelationshipBasis = null,
    IReadOnlyList<string>? ResolutionOrder = null,
    WindchillSapRecordResolutionConfiguration? Resolution = null);

public sealed record WindchillSapRelationshipCatalog(
    string Version,
    IReadOnlyList<WindchillSapRelationshipRule> Rules);
