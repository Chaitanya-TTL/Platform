using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.Contracts.Scope;

public enum ScopePlanningDisposition
{
    Ready,
    Clarify,
    Unsupported,
    Denied
}

public sealed record ScopePlanningResult(
    ScopePlanningDisposition Disposition,
    ImpactScope? Scope,
    IReadOnlyList<string> Diagnostics,
    SourceEvidencePlan? SourceEvidencePlan = null,
    FactEvidencePlan? FactEvidencePlan = null,
    ApplicationContextPlan? ApplicationContextPlan = null)
{
    public QuestionWorkloadPlan? WorkloadPlan { get; init; }
}
