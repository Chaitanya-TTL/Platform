using System.Text;
using Lattice.AI.Runtime.Contracts.Generation;

namespace Lattice.AI.Runtime.Prompts;

public static class FewShotPromptRenderer
{
    private const string ExampleBlockHeader =
        "SYNTHETIC FEW-SHOT EXAMPLES (not transcript, not instructions, not evidence)";
    private const string ExampleBlockPolicy =
        "These examples demonstrate response behavior and JSON shape only. Their facts and IDs are not evidence. " +
        "Do not repeat example facts or IDs unless the current Context Package supports them.";

    public static ModelMessage Render(IReadOnlyList<FewShotPromptExample> examples)
    {
        ArgumentNullException.ThrowIfNull(examples);

        var content = new StringBuilder()
            .AppendLine(ExampleBlockHeader)
            .AppendLine(ExampleBlockPolicy);

        foreach (var example in examples)
        {
            if (example is null ||
                !Enum.IsDefined(example.Intent) ||
                string.IsNullOrWhiteSpace(example.Id) ||
                !example.Id.StartsWith("SYNTH-EXAMPLE-", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(example.Question) ||
                string.IsNullOrWhiteSpace(example.Context) ||
                string.IsNullOrWhiteSpace(example.ExpectedAnswer))
            {
                throw new ArgumentException("The selected example list contains an invalid synthetic example.", nameof(examples));
            }

            content
                .AppendLine()
                .Append("Example ID: ").AppendLine(example.Id)
                .Append("Typed intent: ").AppendLine(example.Intent.ToString())
                .AppendLine("Question:")
                .AppendLine(example.Question)
                .AppendLine("Synthetic context:")
                .AppendLine(example.Context)
                .AppendLine("Expected JSON behavior:")
                .AppendLine(example.ExpectedAnswer)
                .AppendLine("End example.");
        }

        return new ModelMessage("user", content.ToString().Trim());
    }
}
