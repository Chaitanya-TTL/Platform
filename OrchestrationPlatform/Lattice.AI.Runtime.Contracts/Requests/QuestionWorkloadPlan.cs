namespace Lattice.AI.Runtime.Contracts.Requests;

public enum QuestionWorkloadCategory
{
    ExactStructuredFact,
    ApplicationInventory,
    SourcePassage,
    SubjectImpact,
    ExhaustiveInvestigation,
    FollowUpOrClarification
}

public sealed record QuestionWorkloadPlan(
    IReadOnlyList<QuestionWorkloadCategory> Categories,
    IReadOnlyList<string> FieldIds,
    IReadOnlyList<string> SourceApplications,
    IReadOnlyList<string> Concepts,
    IReadOnlyList<string> TemporalFields,
    bool ExplicitOnePerApplication);
