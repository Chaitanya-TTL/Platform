namespace Lattice.AI.Runtime.Contracts.Generation;

public sealed record PromptSectionSize(long Utf8Bytes, int EstimatedTokens);

public sealed record PromptSizeBreakdown(
    PromptSectionSize SystemInstructions,
    PromptSectionSize FewShotExamples,
    PromptSectionSize ConversationHistory,
    PromptSectionSize RequestEnvelope,
    PromptSectionSize ContextMetadata,
    PromptSectionSize Graph,
    PromptSectionSize Facts,
    PromptSectionSize Evidence,
    PromptSectionSize Citations,
    PromptSectionSize Provenance,
    PromptSectionSize ApplicationDigests,
    PromptSectionSize Total);
