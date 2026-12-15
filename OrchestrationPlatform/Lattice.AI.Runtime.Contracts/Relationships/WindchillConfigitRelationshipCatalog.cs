namespace Lattice.AI.Runtime.Contracts.Relationships;

public sealed record WindchillConfigitRelationshipRule(
    string RuleId,
    string SourceApplication,
    string TargetApplication,
    string Direction,
    IReadOnlyList<string> SourceFieldIds,
    IReadOnlyList<string> TargetFieldIds,
    string RelationshipBasis);

public sealed record WindchillConfigitRelationshipCatalog(
    string Version,
    IReadOnlyList<WindchillConfigitRelationshipRule> Rules);
