using Lattice.AI.Runtime.Contracts.Requests;
using System.Text.Json.Serialization;

namespace Lattice.AI.Runtime.Contracts.Generation;

public sealed record ModelConfiguration(
    string Id,
    string Provider,
    string ModelName,
    string DeploymentName,
    int MaxOutputTokens,
    int MaxInputTokens)
{
    public string? TokenizerModelName { get; init; }
    public int BroadAnswerMaxPromptTokens { get; init; } = 20_000;
    public int WindchillSapNarrationMaxPromptTokens { get; init; } = 40_000;
    public int MaxConcurrentAnswerStages { get; init; } = 2;
    public bool EnableRequestBrief { get; init; } = true;
}

public sealed record ModelMessage(string Role, string Content);

public sealed record ModelRequest(
    RuntimeRequestContext RequestContext,
    string PromptBundleId,
    string PromptBundleVersion,
    string ContextPackageId,
    string ModelConfigurationId,
    IReadOnlyList<ModelMessage> Messages,
    string OutputSchemaVersion)
{
    public int EstimatedInputTokens { get; init; }
    public PromptSizeBreakdown? PromptSizeBreakdown { get; init; }
    [JsonIgnore]
    public string? PreviousResponseId { get; init; }
}

public sealed record ModelResponse(
    RuntimeRequestContext RequestContext,
    string Content,
    string Provider,
    string Model,
    string? ModelVersion,
    int? InputTokens,
    int? OutputTokens,
    TimeSpan Duration)
{
    [JsonIgnore]
    public string? ProviderResponseId { get; init; }
}
