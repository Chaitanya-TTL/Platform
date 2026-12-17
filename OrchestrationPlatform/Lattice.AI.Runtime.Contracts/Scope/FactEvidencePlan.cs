using System.Text.Json.Serialization;

namespace Lattice.AI.Runtime.Contracts.Scope;

public sealed record FactEvidencePlan(
    bool Requested,
    IReadOnlyList<string> LinkedEntityIds,
    IReadOnlyList<string> SourceApplications,
    IReadOnlyList<string> FieldIds,
    IReadOnlyList<string> ExactIdentifiers,
    string ReasonCode)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FactEvidenceRelationshipTraversalPlan? RelationshipTraversal { get; init; }
}

public sealed record FactEvidenceRelationshipTraversalPlan(
    string RuleId,
    string SourceApplication,
    string SourceEntityType,
    string SourceEntityId,
    string TargetApplication,
    string TargetEntityType,
    IReadOnlyList<string> RequestedFieldIds)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? ResolvedTargetEntityIds { get; init; }
}
