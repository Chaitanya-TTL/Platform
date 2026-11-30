using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Contracts.Conversation;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.Generation;
using Lattice.AI.Runtime.Prompts;

namespace Lattice.AI.Runtime.Evaluation.PromptExperiments;

public sealed class FewShotPromptEvaluationRunner
{
    private const string ReportSchemaVersion = "few-shot-prompt-evaluation-report/v1";
    private const string EvaluationScope =
        "Offline estimated input-token comparison of baseline prompt v2 with candidate prompt v3 and selected few-shot set v2. Model quality, semantic support, human usefulness, latency, and cost are not evaluated.";
    private static readonly ModelConfiguration OfflineModelConfiguration = new(
        "few-shot-offline",
        "offline",
        "synthetic",
        "offline",
        512,
        4096);

    public Task<FewShotPromptEvaluationReport> RunAsync(
        string datasetPath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(datasetPath);
        cancellationToken.ThrowIfCancellationRequested();

        var dataset = new FewShotPromptEvaluationDatasetReader().Read(datasetPath);
        var catalog = new SourceControlledPromptCatalog();
        var baselinePrompt = catalog.GetRequired("engineering-impact", "v2");
        var candidatePrompt = catalog.GetRequired("engineering-impact", "v3");
        var exampleSet = new FewShotPromptCatalog().GetRequired("engineering-impact-few-shot", "v2");
        if (!string.Equals(exampleSet.BasePromptId, candidatePrompt.Id, StringComparison.Ordinal) ||
            !string.Equals(exampleSet.BasePromptVersion, candidatePrompt.Version, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The few-shot example set is not pinned to the candidate prompt.");
        }

        var assembler = new PromptAssembler();
        var renderer = new PromptExperimentRenderer();
        var caseReports = new List<FewShotPromptEvaluationCaseReport>(dataset.Cases.Count);
        long baselineTokenTotal = 0;
        long fewShotTokenTotal = 0;

        foreach (var evaluationCase in dataset.Cases)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var selectedExamples = FewShotPromptSelector.Select(
                exampleSet,
                evaluationCase.Intent == FewShotPromptIntent.InvestigationSummary
                    ? ImpactQuestionType.InvestigationQuestion
                    : ImpactQuestionType.EngineeringImpact,
                evaluationCase.Intent == FewShotPromptIntent.FollowUpExplanation
                    ? ConversationTurnType.FollowUpExplanation
                    : ConversationTurnType.NewImpactQuestion,
                evaluationCase.Context);
            if (!evaluationCase.ModelCallExpected)
            {
                if (selectedExamples.Count > 0)
                {
                    throw new InvalidDataException(
                        $"Control case '{evaluationCase.CaseId}' unexpectedly selected generation examples.");
                }

                caseReports.Add(new FewShotPromptEvaluationCaseReport(
                    evaluationCase.CaseId,
                    evaluationCase.Intent,
                    evaluationCase.ScenarioTags,
                    false,
                    evaluationCase.ExpectedDisposition,
                    true,
                    Array.Empty<string>(),
                    null,
                    null,
                    null));
                continue;
            }

            var baselineRequest = assembler.Assemble(
                evaluationCase.Request,
                evaluationCase.Context,
                baselinePrompt,
                OfflineModelConfiguration);
            var candidateRequest = assembler.Assemble(
                evaluationCase.Request,
                evaluationCase.Context,
                candidatePrompt,
                OfflineModelConfiguration);
            var fewShotRequest = renderer.RenderFewShot(candidateRequest, selectedExamples);
            var currentUserMessage = fewShotRequest.Messages[^1];
            var exampleCount = selectedExamples.Count > 0 ? 1 : 0;
            var exampleMessageValid = selectedExamples.Count == 0 ||
                (string.Equals(fewShotRequest.Messages[1].Role, "user", StringComparison.Ordinal) &&
                 fewShotRequest.Messages[1].Content.Contains("SYNTHETIC FEW-SHOT EXAMPLES", StringComparison.Ordinal) &&
                 fewShotRequest.Messages[1].Content.Contains("not transcript", StringComparison.OrdinalIgnoreCase));
            var transcriptMessagesPreserved = candidateRequest.Messages.Skip(1)
                .SequenceEqual(fewShotRequest.Messages.Skip(1 + exampleCount));
            var tokenEstimateMatches = selectedExamples.Count == 0
                ? fewShotRequest.EstimatedInputTokens == candidateRequest.EstimatedInputTokens
                : fewShotRequest.EstimatedInputTokens > candidateRequest.EstimatedInputTokens;
            var structureValid =
                string.Equals(baselineRequest.Messages[0].Role, "system", StringComparison.Ordinal) &&
                string.Equals(candidateRequest.PromptBundleVersion, "v3", StringComparison.Ordinal) &&
                string.Equals(fewShotRequest.Messages[0].Role, "system", StringComparison.Ordinal) &&
                exampleMessageValid &&
                string.Equals(currentUserMessage.Role, "user", StringComparison.Ordinal) &&
                string.Equals(currentUserMessage.Content, candidateRequest.Messages[^1].Content, StringComparison.Ordinal) &&
                transcriptMessagesPreserved &&
                tokenEstimateMatches;

            baselineTokenTotal += baselineRequest.EstimatedInputTokens;
            fewShotTokenTotal += fewShotRequest.EstimatedInputTokens;
            caseReports.Add(new FewShotPromptEvaluationCaseReport(
                evaluationCase.CaseId,
                evaluationCase.Intent,
                evaluationCase.ScenarioTags,
                true,
                evaluationCase.ExpectedDisposition,
                structureValid,
                Array.AsReadOnly(selectedExamples.Select(example => example.Id).ToArray()),
                baselineRequest.EstimatedInputTokens,
                fewShotRequest.EstimatedInputTokens,
                fewShotRequest.EstimatedInputTokens - baselineRequest.EstimatedInputTokens));
        }

        var coveredTags = dataset.Cases.SelectMany(evaluationCase => evaluationCase.ScenarioTags)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var reportCases = Array.AsReadOnly(caseReports.ToArray());
        var report = new FewShotPromptEvaluationReport(
            ReportSchemaVersion,
            dataset.Id,
            dataset.Version,
            EvaluationScope,
            reportCases.All(evaluationCase => evaluationCase.StructuralChecksPassed),
            dataset.Cases.Count,
            dataset.Cases.Count(evaluationCase => evaluationCase.ModelCallExpected),
            dataset.Cases.Count(evaluationCase => !evaluationCase.ModelCallExpected),
            0,
            baselineTokenTotal,
            fewShotTokenTotal,
            fewShotTokenTotal - baselineTokenTotal,
            dataset.RequiredScenarioTags,
            Array.AsReadOnly(coveredTags),
            false,
            false,
            false,
            false,
            false,
            reportCases);

        return Task.FromResult(report);
    }
}
