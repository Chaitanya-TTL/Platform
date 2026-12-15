namespace Lattice.AI.Runtime.Contracts.Requests;

public enum QuestionWorkloadCategory
{
    ExactStructuredFact,
    ApplicationInventory,
    SourcePassage,
    SubjectImpact,
    ExhaustiveInvestigation,
    FollowUpOrClarification,
    RelationshipExplanation,
    NoRequestedFact
}

public sealed record QuestionWorkloadPlan(
    IReadOnlyList<QuestionWorkloadCategory> Categories,
    IReadOnlyList<string> FieldIds,
    IReadOnlyList<string> SourceApplications,
    IReadOnlyList<string> Concepts,
    IReadOnlyList<string> TemporalFields,
    bool ExplicitOnePerApplication)
{
    public bool IsExplicitCrossApplicationTopic { get; init; }

    public bool RequiresRelationshipTraversal { get; init; }

    public bool IsExactStructuredFactOnly =>
        Categories.Count == 1 &&
        Categories[0] == QuestionWorkloadCategory.ExactStructuredFact &&
        FieldIds.Any(fieldId => !string.IsNullOrWhiteSpace(fieldId));
}
