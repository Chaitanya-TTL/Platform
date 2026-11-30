using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.Contracts.Scope;

public sealed record SourceEvidencePlan(
    bool Requested,
    IReadOnlyList<string> LinkedEntityIds,
    IReadOnlyList<string> SourceApplications,
    IReadOnlyList<string> ExactIdentifiers,
    string ReasonCode)
{
    public string? OriginalQuestion { get; init; }
    public QuestionWorkloadPlan? QuestionWorkloadPlan { get; init; }
}
