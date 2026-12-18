namespace Lattice.AI.Runtime.Contracts.Context;

public sealed record CrossApplicationRelationshipPath(
    string SourceApplication,
    string SourceEntityId,
    string TargetApplication,
    string TargetEntityId,
    string WindchillEntityId,
    IReadOnlyList<CrossApplicationRelationshipPathStep> Steps);

public sealed record CrossApplicationRelationshipPathStep(
    string RuleId,
    string Direction,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> CitationIds);
