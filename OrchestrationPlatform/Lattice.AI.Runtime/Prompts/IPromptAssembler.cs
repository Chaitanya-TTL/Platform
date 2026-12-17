using Lattice.AI.Runtime.Contracts.Answers;
using Lattice.AI.Runtime.Contracts.Context;
using Lattice.AI.Runtime.Contracts.Generation;
using Lattice.AI.Runtime.Contracts.Requests;
using Lattice.AI.Runtime.ContextCompilation;

namespace Lattice.AI.Runtime.Prompts;

public interface IPromptAssembler
{
    int EstimateFixedPromptTokens(
        ImpactAnswerRequest request,
        PromptBundle prompt,
        string? tokenizerModelName = null,
        IReadOnlyList<FewShotPromptExample>? examples = null,
        bool includeRelationshipGuidance = false);

    ModelRequest Assemble(
        ImpactAnswerRequest request,
        ContextPackage context,
        PromptBundle prompt,
        ModelConfiguration configuration,
        string? requestBrief = null,
        IReadOnlyList<FewShotPromptExample>? examples = null);

    ModelRequest AssembleNarration(
        ImpactAnswerRequest request,
        ContextPackage context,
        PromptBundle prompt,
        ModelConfiguration configuration);

    ModelRequest AssembleMap(
        ImpactAnswerRequest request,
        ApplicationAnswerPack pack,
        PromptBundle prompt,
        ModelConfiguration configuration);

    ModelRequest AssembleMap(
        ImpactAnswerRequest request,
        CompactApplicationAnswerPack pack,
        PromptBundle prompt,
        ModelConfiguration configuration);

    ModelRequest AssembleReduce(
        ImpactAnswerRequest request,
        ContextPackage ledger,
        IReadOnlyList<AnswerCandidate> mapResults,
        RelationshipAnswerCoverage relationshipCoverage,
        PromptBundle prompt,
        ModelConfiguration configuration);
}
