using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Generation;
using Lattice.AI.Runtime.Prompts;

namespace Lattice.AI.Runtime.Evaluation.PromptExperiments;

public sealed class PromptExperimentRenderer
{
    public ModelRequest RenderFewShot(
        ModelRequest zeroShotRequest,
        IReadOnlyList<FewShotPromptExample> examples)
    {
        ArgumentNullException.ThrowIfNull(zeroShotRequest);
        ArgumentNullException.ThrowIfNull(examples);
        ArgumentNullException.ThrowIfNull(zeroShotRequest.Messages);

        if (examples.Count == 0)
        {
            return zeroShotRequest;
        }

        if (zeroShotRequest.Messages.Count < 2 ||
            !string.Equals(zeroShotRequest.Messages[0].Role, "system", StringComparison.Ordinal) ||
            !string.Equals(zeroShotRequest.Messages[^1].Role, "user", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "The zero-shot request must begin with the system policy and end with the current user message.",
                nameof(zeroShotRequest));
        }

        var exampleMessage = FewShotPromptRenderer.Render(examples);
        var messages = new List<ModelMessage>(zeroShotRequest.Messages.Count + 1)
        {
            zeroShotRequest.Messages[0],
            exampleMessage
        };
        messages.AddRange(zeroShotRequest.Messages.Skip(1));
        var readOnlyMessages = Array.AsReadOnly(messages.ToArray());

        return zeroShotRequest with
        {
            Messages = readOnlyMessages,
            EstimatedInputTokens = ModelInputTokenBudget.EstimateInputTokens(readOnlyMessages)
        };
    }
}
