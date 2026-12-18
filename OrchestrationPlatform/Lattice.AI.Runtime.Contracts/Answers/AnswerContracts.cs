using System.Text.Json;
using System.Text.Json.Serialization;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.Evidence;
using Lattice.AI.Runtime.Contracts.Requests;

namespace Lattice.AI.Runtime.Contracts.Answers;

public sealed record AnswerCandidate(
    string Summary,
    IReadOnlyList<AnswerImpact> Impacts,
    IReadOnlyList<string> Warnings)
{
    public IReadOnlyList<AnswerFactAssertion> Facts { get; init; } =
        Array.Empty<AnswerFactAssertion>();
    public IReadOnlyList<AnswerApplicationContextAssertion> ApplicationContexts { get; init; } =
        Array.Empty<AnswerApplicationContextAssertion>();
    public IReadOnlyList<AnswerSourceEvidenceAssertion> SourceEvidence { get; init; } =
        Array.Empty<AnswerSourceEvidenceAssertion>();
}

public sealed record AnswerImpact(
    string ClaimId,
    string Explanation,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> SourceIds);

public sealed record AnswerFactAssertion(
    string FactId,
    JsonElement ExactValue,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> SourceIds)
{
    public string ExactValueJson => ExactValue.GetRawText();
    public AnswerFactDisplayMetadata? DisplayMetadata { get; init; }
}

public sealed record AnswerFactDisplayMetadata(
    string DisplayLabel,
    string SourceApplication,
    string SourceFieldName,
    string? SourceNativeId,
    string? Unit,
    string? Currency,
    int? Precision);

public sealed record AnswerApplicationContextAssertion(
    string CandidateId,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> SourceIds);

public sealed record AnswerSourceEvidenceAssertion(
    string PassageId,
    string Explanation,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> SourceIds);

public sealed record AnswerApplicationSummary(
    string ApplicationKey,
    string Status,
    string? Summary,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> SourceIds,
    int OmittedCandidateCount);

public sealed record AnswerImpactChain(
    string Status,
    IReadOnlyList<AnswerImpactChainEdge> Edges);

public sealed record AnswerImpactChainEdge(
    string SourceApplication,
    string SourceRecordId,
    string TargetApplication,
    string? TargetRecordId,
    string? RelationshipType,
    string Basis,
    string Status,
    IReadOnlyList<string> EvidenceIds,
    IReadOnlyList<string> SourceIds);

public sealed record AnswerRelationshipGap(
    string SourceApplication,
    string TargetApplication,
    string Status,
    string ReasonCode);

public sealed record RelationshipResolutionExplanation(
    string Status,
    string Method,
    int? PrecedenceLevel,
    string AmbiguityStatus,
    string RelationshipBasis,
    IReadOnlyList<RelationshipEntityReference> SelectedTargets,
    IReadOnlyList<RelationshipResolutionCandidate> RelevantCandidates,
    int CandidateCount,
    IReadOnlyList<string> SupportingEvidenceIds);

public sealed record ValidationIssue(string Code, string Message, string? ClaimId = null);

public enum AnswerDisposition
{
    Answer,
    Clarify,
    Abstain,
    Deny,
    Failed
}

public sealed record ImpactAnswerResult(
    string InvestigationId,
    RuntimeRequestContext RequestContext,
    AnswerDisposition Disposition,
    string? Summary,
    IReadOnlyList<AnswerImpact> Impacts,
    IReadOnlyList<EvidenceSourceReference> Sources,
    IReadOnlyList<ValidationIssue> Issues,
    string? ContextPackageId)
{
    public string SemanticSupportStatus { get; init; } = "not-evaluated";
    public string Completeness { get; init; } = "complete";
    public string? ProviderResponseId { get; init; }
    public IReadOnlyList<string> IssueCodes { get; init; } = Array.Empty<string>();
    public ConversationState? ContinuationState { get; init; }
    public ConversationClarification? Clarification { get; init; }
    public IReadOnlyList<AnswerFactAssertion> Facts { get; init; } =
        Array.Empty<AnswerFactAssertion>();
    public IReadOnlyList<AnswerApplicationContextAssertion> ApplicationContexts { get; init; } =
        Array.Empty<AnswerApplicationContextAssertion>();
    public IReadOnlyList<AnswerSourceEvidenceAssertion> SourceEvidence { get; init; } =
        Array.Empty<AnswerSourceEvidenceAssertion>();
    public IReadOnlyList<AnswerApplicationSummary> ApplicationSummaries { get; init; } =
        Array.Empty<AnswerApplicationSummary>();
    public IReadOnlyList<AnswerImpactChain> ImpactChains { get; init; } =
        Array.Empty<AnswerImpactChain>();
    public IReadOnlyList<AnswerRelationshipGap> UnresolvedRelationshipGaps { get; init; } =
        Array.Empty<AnswerRelationshipGap>();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RelationshipResolutionExplanation? RelationshipResolutionDetails { get; init; }
}
