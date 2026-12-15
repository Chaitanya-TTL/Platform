namespace Lattice.AI.Runtime.Contracts.Relationships;

public sealed record WindchillCodebeamerRelationshipRule(
    string RuleId,
    string CanonicalType,
    string SourceApplication,
    string TargetApplication,
    string Direction,
    IReadOnlyList<string> SourceFieldIds,
    IReadOnlyList<string> TargetFieldIds,
    string RelationshipBasis);

public sealed record WindchillCodebeamerRelationshipCatalog(
    string Version,
    IReadOnlyList<WindchillCodebeamerRelationshipRule> Rules);
